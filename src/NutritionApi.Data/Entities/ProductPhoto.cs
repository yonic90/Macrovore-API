namespace NutritionApi.Data.Entities;

public class ProductPhoto
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? ProductId { get; set; }
    public Guid UserId { get; set; }
    public string S3Key { get; set; } = "";
    public OcrStatus OcrStatus { get; set; } = OcrStatus.Pending;
    public string? OcrResult { get; set; } // jsonb
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Product? Product { get; set; }
}
