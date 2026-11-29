namespace NutritionApi.Data.Entities;

public class DiaryEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public DateTime EatenAt { get; set; }
    public MealType MealType { get; set; } = MealType.Snack;
    public string? Note { get; set; }
    /// <summary>Client-generated id for sync + idempotency (unique per user).</summary>
    public string ClientId { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? DeletedAt { get; set; }

    public User User { get; set; } = null!;
    public ICollection<DiaryItem> Items { get; set; } = new List<DiaryItem>();
}
