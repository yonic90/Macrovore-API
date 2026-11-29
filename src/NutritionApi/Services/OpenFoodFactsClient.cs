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
        const string fields = "code,product_name,product_name_en,brands,image_front_url,nutriments,quantity,serving_size";
        var url = $"api/v3/product/{Uri.EscapeDataString(barcode)}?fields={fields}";
        var resp = await _http.GetAsync(url, ct);
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        resp.EnsureSuccessStatusCode();
        var doc = await resp.Content.ReadFromJsonAsync<OffRoot>(ct);
        return doc?.Product;
    }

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

public class OffProduct
{
    [JsonPropertyName("code")] public string? Code { get; set; }
    [JsonPropertyName("product_name")] public string? ProductName { get; set; }
    [JsonPropertyName("product_name_en")] public string? ProductNameEn { get; set; }
    [JsonPropertyName("brands")] public string? Brands { get; set; }
    [JsonPropertyName("image_front_url")] public string? ImageFrontUrl { get; set; }
    [JsonPropertyName("quantity")] public string? Quantity { get; set; }
    [JsonPropertyName("serving_size")] public string? ServingSize { get; set; }
    [JsonPropertyName("nutriments")] public Dictionary<string, double>? Nutriments { get; set; }
}
