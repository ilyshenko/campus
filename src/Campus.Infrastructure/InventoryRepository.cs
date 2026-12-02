using System.Globalization;
using Campus.Domain;
using Microsoft.EntityFrameworkCore;

namespace Campus.Infrastructure;

// Контекст создаётся для каждой операции: Blazor circuit не держит долгоживущий DbContext.
public sealed class InventoryRepository(IDbContextFactory<CampusDbContext> factory) : IInventoryRepository
{
    private static readonly HashSet<string> Entities = ["people", "rooms", "resources", "software"];
    public async Task<InventorySnapshot> GetSnapshotAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var people = await db.People.AsNoTracking().OrderBy(p => p.FullName).ToListAsync();
        var rooms = await db.Classrooms.AsNoTracking().OrderBy(r => r.Building).ThenBy(r => r.Number).ToListAsync();
        var resources = await db.Resources.AsNoTracking().OrderBy(r => r.Name).ThenBy(r => r.InventoryNumber).ToListAsync();
        var software = await db.Software.AsNoTracking().Include(s => s.Equipments).OrderBy(s => s.Name).ToListAsync();
        var events = await db.Events.AsNoTracking().OrderByDescending(e => e.Id).Take(50).ToListAsync();
        return new(
            people.Select(p => new PersonView(p.Id, p.FullName, p.Position, p.Phone)).ToList(),
            rooms.Select(r => new RoomView(r.Id, r.Number, r.Building, r.RoomType, r.Capacity, r.Area, r.ResponsiblePersonId)).ToList(),
            resources.Select(r => new ResourceView(r.Id, r.Name, r.InventoryNumber, r is Equipment ? "equipment" : "furniture", r.Condition,
                r.CommissioningDate.ToString("yyyy-MM-dd"), r.ClassroomId,
                (r as Equipment)?.Model ?? "", (r as Equipment)?.SerialNumber ?? "",
                (r as Furniture)?.Material ?? "", (r as Furniture)?.Dimensions ?? "")).ToList(),
            software.Select(s => new SoftwareView(s.Id, s.Name, s.Version, s.LicenseType,
                s.ExpirationDate?.ToString("yyyy-MM-dd") ?? "", s.Equipments.Select(e => e.Id).ToList())).ToList(),
            events.Select(e => new EventView(e.Id, e.Entity, e.Name, e.Action, DateTime.SpecifyKind(e.Created, DateTimeKind.Utc))).ToList());
    }

    public async Task<Guid> SaveAsync(string entity, RecordInput input)
    {
        CheckEntity(entity);
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        Guid id = input.Id ?? Guid.NewGuid();
        if (id == Guid.Empty) throw new DomainException("Недопустимый идентификатор");
        bool creating = input.Id is null;
        string title;
        switch (entity)
        {
            case "people":
                var p = creating ? new ResponsiblePerson { Id = id } : await db.People.FindAsync(id) ?? throw Missing();
                p.FullName = Required(input.Name, "ФИО");
                p.Position = Required(input.Position, "Должность");
                p.Phone = Required(input.Phone, "Телефон", 60);
                if (creating) db.People.Add(p);
                title = p.FullName;
                break;
            case "rooms":
                var r = creating ? new Classroom { Id = id } : await db.Classrooms.FindAsync(id) ?? throw Missing();
                r.Number = Required(input.Number, "Номер аудитории", 30);
                r.Building = Required(input.Building, "Корпус", 100);
                if (await db.Classrooms.AnyAsync(a => a.Id != id && a.Number == r.Number && a.Building == r.Building))
                    throw new DomainException("Аудитория с этим номером уже есть в выбранном корпусе");
                if (input.Type is not ("lecture" or "computer" or "lab" or "seminar"))
                    throw new DomainException("Выберите назначение аудитории");
                if (input.Capacity is < 1 or > 1000 || !double.IsFinite(input.Area) || input.Area is < 1 or > 10000)
                    throw new DomainException("Вместимость: 1–1000 мест. Площадь: 1–10000 м².");
                if (!await db.People.AnyAsync(a => a.Id == input.PersonId)) throw new DomainException("Выберите существующее ответственное лицо");
                r.RoomType = input.Type; r.Capacity = input.Capacity; r.Area = input.Area; r.ResponsiblePersonId = input.PersonId;
                if (creating) db.Classrooms.Add(r);
                title = "Аудитория " + r.Number;
                break;
            case "resources":
                if (input.Category is not ("equipment" or "furniture")) throw new DomainException("Неизвестная категория ресурса");
                MaterialResource resource = creating
                    ? input.Category == "equipment" ? new Equipment { Id = id } : new Furniture { Id = id }
                    : await db.Resources.FindAsync(id) ?? throw Missing();
                if ((resource is Equipment) != (input.Category == "equipment"))
                    throw new DomainException("Категорию существующего ресурса менять нельзя. Создайте новую запись.");
                resource.Name = Required(input.Name, "Наименование");
                resource.InventoryNumber = Required(input.Inventory, "Инвентарный номер", 80);
                if (await db.Resources.AnyAsync(a => a.Id != id && a.InventoryNumber == resource.InventoryNumber))
                    throw new DomainException("Этот инвентарный номер уже используется");
                if (!await db.Classrooms.AnyAsync(a => a.Id == input.RoomId)) throw new DomainException("Выберите существующую аудиторию");
                resource.MoveToClassroom(input.RoomId);
                resource.ChangeCondition(input.Condition);
                resource.CommissioningDate = ParseDate(input.Commissioned, "Дата ввода");
                if (resource is Equipment e) { e.Model = Required(input.Model, "Модель / марка"); e.SerialNumber = Text(input.Serial, "Серийный номер", 120); }
                if (resource is Furniture f) { f.Material = Required(input.Material, "Материал"); f.Dimensions = Required(input.Dimensions, "Габариты", 120); }
                if (creating) db.Resources.Add(resource);
                title = resource.Name;
                break;
            default:
                var sw = creating ? new Software { Id = id } : await db.Software.Include(s => s.Equipments).SingleOrDefaultAsync(s => s.Id == id) ?? throw Missing();
                sw.Name = Required(input.Name, "Наименование ПО");
                sw.Version = Required(input.Version, "Версия", 80);
                if (input.License is not ("academic" or "free" or "commercial")) throw new DomainException("Выберите тип лицензии");
                sw.LicenseType = input.License;
                sw.ExpirationDate = string.IsNullOrWhiteSpace(input.Expires) ? null : ParseDate(input.Expires, "Окончание лицензии");
                if (input.EquipmentIds is null || input.EquipmentIds.Count > 2000) throw new DomainException("Некорректный список установок");
                var equipmentIds = input.EquipmentIds.Distinct().ToList();
                if (equipmentIds.Count != input.EquipmentIds.Count) throw new DomainException("Оборудование не должно повторяться");
                var equipment = await db.Equipment.Where(e => equipmentIds.Contains(e.Id)).ToListAsync();
                if (equipment.Count != equipmentIds.Count) throw new DomainException("ПО можно установить только на существующее оборудование");
                sw.Equipments.Clear(); sw.Equipments.AddRange(equipment);
                if (creating) db.Software.Add(sw);
                title = sw.Name;
                break;
        }
        db.Events.Add(new AuditEvent { Entity = entity, Name = title, Action = creating ? "created" : "updated" });
        try { await db.SaveChangesAsync(); await transaction.CommitAsync(); }
        catch (DbUpdateException) { throw new DomainException("Не удалось сохранить запись: проверьте уникальность номера и связанные объекты"); }
        return id;
    }

    public async Task DeleteAsync(string entity, Guid id)
    {
        CheckEntity(entity);
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        string title;
        switch (entity)
        {
            case "people":
                if (await db.Classrooms.AnyAsync(r => r.ResponsiblePersonId == id)) throw new DomainException("Сначала назначьте другого ответственного для закреплённых аудиторий");
                var p = await db.People.FindAsync(id) ?? throw Missing(); title = p.FullName; db.People.Remove(p); break;
            case "rooms":
                if (await db.Resources.AnyAsync(r => r.ClassroomId == id)) throw new DomainException("Сначала переместите ресурсы из этой аудитории");
                var room = await db.Classrooms.FindAsync(id) ?? throw Missing(); title = "Аудитория " + room.Number; db.Classrooms.Remove(room); break;
            case "resources":
                var resource = await db.Resources.FindAsync(id) ?? throw Missing(); title = resource.Name; db.Resources.Remove(resource); break;
            default:
                var software = await db.Software.FindAsync(id) ?? throw Missing(); title = software.Name; db.Software.Remove(software); break;
        }
        db.Events.Add(new AuditEvent { Entity = entity, Name = title, Action = "deleted" });
        try { await db.SaveChangesAsync(); await transaction.CommitAsync(); }
        catch (DbUpdateException) { throw new DomainException("Запись используется другими объектами. Сначала измените связи."); }
    }

    private static void CheckEntity(string entity) { if (!Entities.Contains(entity)) throw new DomainException("Неизвестный раздел"); }
    private static DomainException Missing() => new("Запись не найдена. Обновите страницу.");
    private static string Text(string? text, string field, int max = 250)
    {
        var s = (text ?? "").Trim();
        if (s.Length > max || s.Any(char.IsControl)) throw new DomainException($"Поле «{field}» слишком длинное или содержит недопустимые символы");
        return s;
    }
    private static string Required(string? text, string field, int max = 250)
    {
        var value = Text(text, field, max);
        if (value.Length == 0) throw new DomainException($"Заполните поле «{field}»");
        return value;
    }
    private static DateOnly ParseDate(string? value, string field)
    {
        if (!DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) || date.Year is < 1900 or > 2200)
            throw new DomainException($"Поле «{field}»: укажите существующую дату с 1900 по 2200 год");
        return date;
    }
}
