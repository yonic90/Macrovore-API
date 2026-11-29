namespace NutritionApi.Data.Entities;

public class Product
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string? Barcode { get; set; }
    public string Name { get; set; } = "";
    public string? Brand { get; set; }
    public string? ImageUrl { get; set; }
    public Nutrients? Nutrients { get; set; }
    public ProductSource Source { get; set; } = ProductSource.User;
    public bool Verified { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<ProductPhoto> Photos { get; set; } = new List<ProductPhoto>();
}
