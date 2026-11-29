using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NutritionApi.Configuration;
using NutritionApi.Data;
using NutritionApi.Data.Entities;

namespace NutritionApi.Services;

public record ProductLookupResult(Product Product, string MatchedFrom); // local | cache | openfoodfacts | usda

public interface IFoodLookupService
{
    /// <summary>Chain: 1) local Product table, 2) Open Food Facts v3, 3) USDA FDC. External hits are cached as Product rows tagged with Source.</summary>
    Task<ProductLookupResult?> FindByBarcodeAsync(string barcode, Guid? userId, CancellationToken ct = default);
    Task<List<ProductLookupResult>> SearchAsync(string query, Guid? userId, int limit, CancellationToken ct = default);
}

public class FoodLookupService : IFoodLookupService
{
    private readonly AppDbContext _db;
    private readonly OpenFoodFactsClient _off;
    private readonly UsdaFdcClient _fdc;
    private readonly ICacheService _cache;
    private readonly ILogger<FoodLookupService> _logger;

    public FoodLookupService(AppDbContext db, OpenFoodFactsClient off, UsdaFdcClient fdc, ICacheService cache, ILogger<FoodLookupService> logger)
    {
        _db = db; _off = off; _fdc = fdc; _cache = cache; _logger = logger;
    }

    public async Task<ProductLookupResult?> FindByBarcodeAsync(string barcode, Guid? userId, CancellationToken ct = default)
    {
        // 1) local
        var local = await _db.Products.FirstOrDefaultAsync(p => p.Barcode == barcode, ct);
        if (local != null) return new ProductLookupResult(local, "local");

        // 2) cache of previous external lookups (negative results cached too)
        var cacheKey = $"barcode:{barcode}";
        var cachedId = await _cache.GetStringAsync(cacheKey);
        if (cachedId == "404") return null;
        if (cachedId != null && Guid.TryParse(cachedId, out var cid))
        {
            var p = await _db.Products.FirstOrDefaultAsync(x => x.Id == cid, ct);
            if (p != null) return new ProductLookupResult(p, "cache");
        }

        // 3) Open Food Facts
        try
        {
            var off = await _off.GetByBarcodeAsync(barcode, ct);
            if (off?.Nutriments != null)
            {
                var product = OpenFoodFactsClient.ToProduct(off);
                product.Barcode = barcode;
                product.CreatedBy = userId;
                _db.Products.Add(product);
                await _db.SaveChangesAsync(ct);
                await _cache.SetStringAsync(cacheKey, product.Id.ToString(), TimeSpan.FromDays(30));
                return new ProductLookupResult(product, "openfoodfacts");
            }
        }
        catch (Exception ex) { _logger.LogWarning(ex, "OFF lookup failed for {Barcode}", barcode); }

        // 4) USDA FDC
        try
        {
            var fdc = await _fdc.GetByBarcodeAsync(barcode, ct);
            if (fdc != null)
            {
                var product = new Product
                {
                    Barcode = barcode,
                    Name = fdc.Description ?? $"FDC {barcode}",
                    Brand = fdc.BrandOwner,
                    Nutrients = UsdaFdcClient.ToNutrients(fdc),
                    Source = ProductSource.UsdaFdc,
                    CreatedBy = userId,
                };
                _db.Products.Add(product);
                await _db.SaveChangesAsync(ct);
                await _cache.SetStringAsync(cacheKey, product.Id.ToString(), TimeSpan.FromDays(30));
                return new ProductLookupResult(product, "usda");
            }
        }
        catch (Exception ex) { _logger.LogWarning(ex, "FDC lookup failed for {Barcode}", barcode); }

        await _cache.SetStringAsync(cacheKey, "404", TimeSpan.FromHours(6));
        return null;
    }

    public async Task<List<ProductLookupResult>> SearchAsync(string query, Guid? userId, int limit, CancellationToken ct = default)
    {
        var results = new List<ProductLookupResult>();

        // 1) local trgm search
        var local = await _db.Products
            .Where(p => EF.Functions.ILike(p.Name, $"%{query}%"))
            .OrderByDescending(p => p.Name)
            .Take(limit)
            .ToListAsync(ct);
        results.AddRange(local.Select(p => new ProductLookupResult(p, "local")));

        // 2) Open Food Facts v3 search, persisted as Product rows tagged OpenFoodFacts
        if (results.Count < limit)
        {
            try
            {
                var off = await _off.SearchAsync(query, page: 1, pageSize: limit - results.Count, ct);
                var newOff = new List<Product>();
                foreach (var p in off.Products)
                {
                    if (p.Nutriments == null) continue;
                    if (!string.IsNullOrEmpty(p.Code) && results.Any(r => r.Product.Barcode == p.Code)) continue;
                    var product = OpenFoodFactsClient.ToProduct(p);
                    product.CreatedBy = userId;
                    newOff.Add(product);
                    results.Add(new ProductLookupResult(product, "openfoodfacts"));
                }
                if (newOff.Count > 0)
                {
                    _db.Products.AddRange(newOff);
                    await _db.SaveChangesAsync(ct);
                }
            }
            catch (Exception ex) { _logger.LogWarning(ex, "OFF search failed for {Query}", query); }
        }

        // 3) USDA FDC search to augment
        if (results.Count < limit)
        {
            try
            {
                var foods = await _fdc.SearchAsync(query, limit - results.Count, ct);
                foreach (var f in foods)
                {
                    var name = f.Description ?? "";
                    if (results.Any(r => r.Product.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
                    var product = new Product
                    {
                        Barcode = string.IsNullOrEmpty(f.GtinUpc) ? null : f.GtinUpc,
                        Name = name,
                        Brand = f.BrandOwner,
                        Nutrients = UsdaFdcClient.ToNutrients(f),
                        Source = ProductSource.UsdaFdc,
                        CreatedBy = userId,
                    };
                    _db.Products.Add(product);
                    results.Add(new ProductLookupResult(product, "usda"));
                }
                if (foods.Count > 0) await _db.SaveChangesAsync(ct);
            }
            catch (Exception ex) { _logger.LogWarning(ex, "FDC search failed for {Query}", query); }
        }
        return results.Take(limit).ToList();
    }
}
