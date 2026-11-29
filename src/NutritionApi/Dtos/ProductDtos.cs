using NutritionApi.Data.Entities;

namespace NutritionApi.Dtos;

public record NutrientsDto(double Per, string Unit, double Kcal, double ProteinG, double CarbsG, double FatG, double FiberG, double SugarG, double SaturatedFatG, double SaltG)
{
    public static NutrientsDto From(Nutrients n) => new(n.Per, n.Unit, n.Kcal, n.ProteinG, n.CarbsG, n.FatG, n.FiberG, n.SugarG, n.SaturatedFatG, n.SaltG);
}

public record ProductDto(Guid Id, string? Barcode, string Name, string? Brand, string? ImageUrl, NutrientsDto? Nutrients, string Source, bool Verified, DateTime CreatedAt, string? MatchedFrom = null)
{
    public static ProductDto From(Product p, string? matchedFrom = null) => new(
        p.Id, p.Barcode, p.Name, p.Brand, p.ImageUrl,
        p.Nutrients is null ? null : NutrientsDto.From(p.Nutrients),
        p.Source.ToString(), p.Verified, p.CreatedAt, matchedFrom);
}

public record CreateProductRequest(string? Barcode, string Name, string? Brand, string? ImageUrl, NutrientsDto Nutrients);
public record UpdateProductRequest(string? Name, string? Brand, string? ImageUrl, NutrientsDto? Nutrients, bool? Verified);
public record PresignRequest(string ContentType, long SizeBytes);
public record PresignResponse(string Url, string S3Key, DateTime ExpiresAt, Dictionary<string, string> Headers);
public record ScanBarcodeRequest(string Code);
public record SearchProductsResponse(List<ProductDto> Items);
