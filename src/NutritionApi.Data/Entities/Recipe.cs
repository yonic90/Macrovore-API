namespace NutritionApi.Data.Entities;

public class Recipe
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Name { get; set; } = "";
    public double Servings { get; set; } = 1;
    public string? Instructions { get; set; }
    public string? ImageUrl { get; set; }
    /// <summary>Total nutrients of the whole recipe, jsonb.</summary>
    public string? Total { get; set; }
    /// <summary>Nutrients per serving, jsonb.</summary>
    public string? PerServing { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public User User { get; set; } = null!;
    public ICollection<RecipeItem> Items { get; set; } = new List<RecipeItem>();
}
