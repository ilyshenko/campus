namespace Campus.Domain;

public sealed record PersonView(Guid Id, string Name, string Position, string Phone);
public sealed record RoomView(Guid Id, string Number, string Building, string Type, int Capacity, double Area, Guid PersonId);
public sealed record ResourceView(Guid Id, string Name, string Inventory, string Category, string Condition,
    string Commissioned, Guid RoomId, string Model, string Serial, string Material, string Dimensions);
public sealed record SoftwareView(Guid Id, string Name, string Version, string License, string Expires, List<Guid> EquipmentIds);
public sealed record EventView(long Id, string Entity, string Name, string Action, DateTime Created);
public sealed record InventorySnapshot(List<PersonView> People, List<RoomView> Rooms,
    List<ResourceView> Resources, List<SoftwareView> Software, List<EventView> Events)
{
    public static InventorySnapshot Empty => new([], [], [], [], []);
}

// Контракт редактирования используется API-контроллером и формами Blazor.
public sealed class RecordInput
{
    public Guid? Id { get; set; }
    public string Name { get; set; } = "";
    public string Position { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Number { get; set; } = "";
    public string Building { get; set; } = "";
    public string Type { get; set; } = "lecture";
    public int Capacity { get; set; } = 1;
    public double Area { get; set; } = 1;
    public Guid PersonId { get; set; }
    public string Inventory { get; set; } = "";
    public string Category { get; set; } = "equipment";
    public string Condition { get; set; } = "working";
    public string Commissioned { get; set; } = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd");
    public Guid RoomId { get; set; }
    public string Model { get; set; } = "";
    public string Serial { get; set; } = "";
    public string Material { get; set; } = "";
    public string Dimensions { get; set; } = "";
    public string Version { get; set; } = "";
    public string License { get; set; } = "academic";
    public string Expires { get; set; } = "";
    public List<Guid> EquipmentIds { get; set; } = [];
}

public interface IInventoryRepository
{
    Task<InventorySnapshot> GetSnapshotAsync();
    Task<Guid> SaveAsync(string entity, RecordInput input);
    Task DeleteAsync(string entity, Guid id);
}

public interface ISessionRegistry
{
    string Create();
    bool IsValid(string? id);
    void Revoke(string? id);
}
