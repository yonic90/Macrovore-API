namespace NutritionApi.Data.Entities;

public class GroceryList
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Name { get; set; } = "";
    public Guid? CreatedFromPlanId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public User User { get; set; } = null!;
    public ICollection<GroceryItem> Items { get; set; } = new List<GroceryItem>();
}

public class GroceryItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ListId { get; set; }
    public Guid? ProductId { get; set; }
    public string Name { get; set; } = "";
    public double? Grams { get; set; }
    public bool Checked { get; set; }

    public GroceryList List { get; set; } = null!;
    public Product? Product { get; set; }
}
