using System.ComponentModel.DataAnnotations;

namespace Campus.Domain;

public sealed class ResponsiblePerson
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [MaxLength(250)] public string FullName { get; set; } = "";
    [MaxLength(250)] public string Position { get; set; } = "";
    [MaxLength(60)] public string Phone { get; set; } = "";
    public List<Classroom> Classrooms { get; set; } = [];
}

public sealed class Classroom
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public string Building { get; set; } = "";
    public string RoomType { get; set; } = "lecture";
    public int Capacity { get; set; }
    public double Area { get; set; }
    public Guid ResponsiblePersonId { get; set; }
    public ResponsiblePerson ResponsiblePerson { get; set; } = null!;
    public List<MaterialResource> Resources { get; set; } = [];
}

public abstract class MaterialResource
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string InventoryNumber { get; set; } = "";
    public string Condition { get; private set; } = "working";
    public DateOnly CommissioningDate { get; set; }
    public Guid ClassroomId { get; private set; }
    public Classroom Classroom { get; set; } = null!;
    public void ChangeCondition(string condition)
    {
        if (condition is not ("working" or "repair" or "retired"))
            throw new DomainException("Неизвестное состояние ресурса");
        Condition = condition;
    }
    public void MoveToClassroom(Guid classroomId)
    {
        if (classroomId == Guid.Empty) throw new DomainException("Выберите аудиторию");
        ClassroomId = classroomId;
    }
}

public sealed class Equipment : MaterialResource
{
    public string Model { get; set; } = "";
    public string SerialNumber { get; set; } = "";
    public List<Software> InstalledSoftware { get; set; } = [];
}

public sealed class Furniture : MaterialResource
{
    public string Material { get; set; } = "";
    public string Dimensions { get; set; } = "";
}

public sealed class Software
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string LicenseType { get; set; } = "academic";
    public DateOnly? ExpirationDate { get; set; }
    public List<Equipment> Equipments { get; set; } = [];
    public bool CheckLicenseValidity(DateOnly today) => ExpirationDate is null || ExpirationDate >= today;
}

public sealed class AuditEvent
{
    public long Id { get; set; }
    public string Entity { get; set; } = "";
    public string Name { get; set; } = "";
    public string Action { get; set; } = "";
    public DateTime Created { get; set; } = DateTime.UtcNow;
}

public sealed class DomainException(string message) : Exception(message);
