using Campus.Domain;
using Microsoft.EntityFrameworkCore;

namespace Campus.Infrastructure;

public static class DemoData
{
    public static async Task InitializeAsync(IDbContextFactory<CampusDbContext> factory, bool demo)
    {
        await using var db = await factory.CreateDbContextAsync();
        // EnsureCreated возвращает true только при создании схемы: пустая база повторно не засеивается.
        if (!await db.Database.EnsureCreatedAsync() || !demo) return;
        var p1 = new ResponsiblePerson { FullName = "Анна Смирнова", Position = "Заведующая лабораторией", Phone = "+7 (900) 123-45-67" };
        var p2 = new ResponsiblePerson { FullName = "Михаил Волков", Position = "Инженер кафедры", Phone = "+7 (900) 234-56-78" };
        var p3 = new ResponsiblePerson { FullName = "Елена Морозова", Position = "Специалист учебного отдела", Phone = "+7 (900) 345-67-89" };
        var rooms = new[] {
            new Classroom { Number = "301", Building = "Главный корпус", RoomType = "computer", Capacity = 24, Area = 62.5, ResponsiblePerson = p1 },
            new Classroom { Number = "302", Building = "Главный корпус", RoomType = "lecture", Capacity = 80, Area = 98, ResponsiblePerson = p3 },
            new Classroom { Number = "405", Building = "Главный корпус", RoomType = "lab", Capacity = 20, Area = 72, ResponsiblePerson = p2 },
            new Classroom { Number = "201", Building = "Корпус Б", RoomType = "seminar", Capacity = 30, Area = 45, ResponsiblePerson = p3 },
            new Classroom { Number = "204", Building = "Корпус Б", RoomType = "computer", Capacity = 16, Area = 54, ResponsiblePerson = p1 },
            new Classroom { Number = "110", Building = "Корпус Б", RoomType = "lab", Capacity = 18, Area = 66, ResponsiblePerson = p2 }
        };
        db.Classrooms.AddRange(rooms);
        int counter = 0;
        Equipment Add(string name, string model, int room, string condition = "working")
        {
            var e = new Equipment { Name = name, Model = model, InventoryNumber = "МТО-" + (1001 + counter), SerialNumber = "SN-2024-" + ++counter, CommissioningDate = new(2024, 9, 1), Classroom = rooms[room] };
            e.ChangeCondition(condition); db.Equipment.Add(e); return e;
        }
        var computers = new[] { Add("Компьютер преподавателя", "Lenovo ThinkCentre M70", 0), Add("Компьютер студента №1", "Lenovo ThinkCentre M70", 0), Add("Компьютер студента №2", "Lenovo ThinkCentre M70", 0), Add("Рабочая станция", "HP ProDesk 400", 4) };
        Add("Мультимедийный проектор", "Epson EB-X49", 1);
        Add("Интерактивная панель", "Smart Board MX265", 0);
        Add("Осциллограф", "Rigol DS1054Z", 2, "repair");
        Add("3D-принтер", "Creality Ender 3", 5);
        Add("Мультимедийный проектор", "BenQ MX550", 3, "repair");
        Add("Лабораторный стенд", "Электроника ЛС-2", 2);
        Add("Монитор", "Samsung S24C", 4, "retired");
        for (int i = 0; i < rooms.Length; i++) db.Resources.Add(new Furniture { Name = "Стол преподавателя", InventoryNumber = "МЕБ-" + (2001 + i), Material = "ЛДСП, металл", Dimensions = "140 × 70 × 75 см", CommissioningDate = new(2023, 8, 25), Classroom = rooms[i] });
        var today = DateOnly.FromDateTime(DateTime.Today);
        db.Software.AddRange(
            new Software { Name = "LibreOffice", Version = "24.8", LicenseType = "free", Equipments = [.. computers] },
            new Software { Name = "Windows 11 Education", Version = "24H2", LicenseType = "academic", ExpirationDate = today.AddMonths(9), Equipments = [.. computers.Take(3)] },
            new Software { Name = "КОМПАС-3D", Version = "23", LicenseType = "academic", ExpirationDate = today.AddDays(18), Equipments = [computers[3]] },
            new Software { Name = "MATLAB", Version = "R2024b", LicenseType = "commercial", ExpirationDate = today.AddDays(-2), Equipments = [computers[0]] }
        );
        db.Events.Add(new AuditEvent { Entity = "system", Name = "Демонстрационные данные", Action = "imported" });
        await db.SaveChangesAsync();
    }
}
