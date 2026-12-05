using System.ComponentModel.DataAnnotations;

namespace OccupancyTracker.Models;

public sealed class LocationGroup
{
    [Key]
    public Guid LocationGroupId { get; set; }
    public long OrganizationId { get; set; }
    [Required, StringLength(256)]
    public string Name { get; set; } = string.Empty;
    public Guid? ParentId { get; set; }
}
