using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using NutritionApi.Configuration;
using NutritionApi.Data.Entities;

namespace NutritionApi.Services;

/// <summary>Open Food Facts v3 API client (no key; descriptive User-Agent; fields= param).</summary>
public class OpenFoodFactsClient
{
    private readonly HttpClient _http;
    private readonly ExternalApisOptions _opt;

    public OpenFoodFactsClient(HttpClient http, IOptions<AppOptions> options)
    {
        _http = http;
        _opt = options.Value.ExternalApis;
        _http.BaseAddress = new Uri(_opt.OpenFoodFactsBaseUrl.TrimEnd('/') + "/");
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(_opt.OpenFoodFactsUserAgent);
    }

    public async Task<OffProduct?> GetByBarcodeAsync(string barcode, CancellationToken ct = default)
    {
        var url = $"api/v3/product/{Uri.EscapeDataString(barcode)}?fields={ProductFields}";
        var resp = await _http.GetAsync(url, ct);
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        resp.EnsureSuccessStatusCode();
        var doc = await resp.Content.ReadFromJsonAsync<OffRoot>(ct);
        return doc?.Product;
    }

    /// <summary>OFF v3 search: GET /api/v3/search?search_terms=...&amp;fields=...&amp;page_size=...&amp;page=...</summary>
    public async Task<OffSearchResult> SearchAsync(string query, int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        var url = $"api/v3/search?search_terms={Uri.EscapeDataString(query)}&fields={SearchFields}" +
                  $"&page_size={Math.Clamp(pageSize, 1, 100)}&page={Math.Max(1, page)}&sort_by=unique_scans_n";
        var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        var doc = await resp.Content.ReadFromJsonAsync<OffSearchRoot>(ct);
        return new OffSearchResult
        {
            Count = doc?.Count ?? 0,
            Page = doc?.Page ?? page,
            PageCount = doc?.PageCount ?? 0,
            Products = doc?.Products ?? new List<OffProduct>(),
        };
    }

    private const string ProductFields = "code,product_name,product_name_en,brands,image_front_url,nutriments,quantity,serving_size";
    private const string SearchFields = "code,product_name,product_name_en,brands,image_front_url,nutriments,quantity,serving_size,nutriscore_grade";

    /// <summary>Maps an OFF product to a local Product entity (Source=OpenFoodFacts). Public for unit tests.</summary>
    public static Product ToProduct(OffProduct p) => new()
    {
        Barcode = string.IsNullOrEmpty(p.Code) ? null : p.Code,
        Name = p.ProductNameEn ?? p.ProductName ?? $"OFF {p.Code}",
        Brand = p.Brands,
        ImageUrl = p.ImageFrontUrl,
        Nutrients = ToNutrients(p),
        Source = ProductSource.OpenFoodFacts,
    };

    /// <summary>Maps an OFF product to our Nutrients (per 100 g). Public for unit tests.</summary>
    public static Nutrients? ToNutrients(OffProduct p)
    {
        var n = p.Nutriments;
        if (n is null) return null;
        double Get(string name) => n.TryGetValue(name, out var v) ? v : 0;
        // OFF salt and sodium are both in grams. Prefer salt; derive salt = sodium * 2.5 if missing.
        var salt = Get("salt_100g") is var s && s > 0 ? s : Get("sodium_100g") * 2.5;
        return new Nutrients
        {
            Per = 100,
            Unit = "g",
            Kcal = Get("energy-kcal_100g") is var k && k > 0 ? k : Get("energy_100g") / 4.184,
            ProteinG = Get("proteins_100g"),
            CarbsG = Get("carbohydrates_100g"),
            FatG = Get("fat_100g"),
            FiberG = Get("fiber_100g"),
            SugarG = Get("sugars_100g"),
            SaturatedFatG = Get("saturated-fat_100g"),
            SaltG = salt,
        };
    }
}

// ---- OFF v3 DTOs ----
public class OffRoot
{
    [JsonPropertyName("status")] public int Status { get; set; }
    [JsonPropertyName("product")] public OffProduct? Product { get; set; }
}

public class OffSearchRoot
{
    [JsonPropertyName("count")] public int Count { get; set; }
    [JsonPropertyName("page")] public int Page { get; set; }
    [JsonPropertyName("page_count")] public int PageCount { get; set; }
    [JsonPropertyName("products")] public List<OffProduct>? Products { get; set; }
}

public class OffSearchResult
{
    public int Count { get; set; }
    public int Page { get; set; }
    public int PageCount { get; set; }
    public List<OffProduct> Products { get; set; } = new();
}

public class OffProduct
{
    [JsonPropertyName("code")] public string? Code { get; set; }
    [JsonPropertyName("product_name")] public string? ProductName { get; set; }
    [JsonPropertyName("product_name_en")] public string? ProductNameEn { get; set; }
    [JsonPropertyName("brands")] public string? Brands { get; set; }
    [JsonPropertyName("image_front_url")] public string? ImageFrontUrl { get; set; }
    [JsonPropertyName("quantity")] public string? Quantity { get; set; }
    [JsonPropertyName("serving_size")] public string? ServingSize { get; set; }
    [JsonPropertyName("nutriscore_grade")] public string? NutriScoreGrade { get; set; }
    [JsonPropertyName("nutriments")] public Dictionary<string, double>? Nutriments { get; set; }
}
