namespace NutritionApi.Data.Entities;

public class WeightEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public DateTime MeasuredAt { get; set; }
    public double Kg { get; set; }
    public WeightSource Source { get; set; } = WeightSource.Manual;
    public string? ClientId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public User User { get; set; } = null!;
}
