namespace NutritionApi.Data.Entities;

public class AuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? UserId { get; set; }
    public string Action { get; set; } = "";
    public string? Entity { get; set; }
    public string? EntityId { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;

    public User? User { get; set; }
}
