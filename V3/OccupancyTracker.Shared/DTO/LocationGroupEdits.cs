namespace OccupancyTracker.DTO;

public sealed class CreateLocationGroup
{
    public string Name { get; set; } = string.Empty;
    public Guid? ParentId { get; set; }
}

public sealed class AssignLocationGroup
{
    [System.Text.Json.Serialization.JsonRequired]
    public Guid? LocationGroupId { get; set; }
}
