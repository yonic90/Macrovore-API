namespace NutritionApi.Data.Entities;

public class RecipeItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RecipeId { get; set; }
    public Guid? ProductId { get; set; }
    public string? CustomName { get; set; }
    public double Grams { get; set; }

    public Recipe Recipe { get; set; } = null!;
    public Product? Product { get; set; }
}
