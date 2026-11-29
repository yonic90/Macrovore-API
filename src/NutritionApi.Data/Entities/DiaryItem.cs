namespace NutritionApi.Data.Entities;

/// <summary>Macro snapshot captured at log time (does not change if the product is edited later).</summary>
public class DiaryItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EntryId { get; set; }
    public Guid? ProductId { get; set; }
    public Guid? RecipeId { get; set; }
    public string? CustomName { get; set; }
    public double Grams { get; set; }
    public double Kcal { get; set; }
    public double ProteinG { get; set; }
    public double CarbsG { get; set; }
    public double FatG { get; set; }
    public double FiberG { get; set; }
    public double SugarG { get; set; }
    public double SaltG { get; set; }

    public DiaryEntry Entry { get; set; } = null!;
    public Product? Product { get; set; }
    public Recipe? Recipe { get; set; }
}
