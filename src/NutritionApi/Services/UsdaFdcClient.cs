using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using NutritionApi.Configuration;
using NutritionApi.Data.Entities;

namespace NutritionApi.Services;

/// <summary>USDA FoodData Central /foods/search (api.data.gov key from config).</summary>
public class UsdaFdcClient
{
    private readonly HttpClient _http;
    private readonly ExternalApisOptions _opt;

    public UsdaFdcClient(HttpClient http, IOptions<AppOptions> options)
    {
        _http = http;
        _opt = options.Value.ExternalApis;
        _http.BaseAddress = new Uri(_opt.UsdaFdcBaseUrl.TrimEnd('/') + "/");
    }

    public async Task<List<FdcFood>> SearchAsync(string query, int pageSize = 10, CancellationToken ct = default)
    {
        var key = string.IsNullOrEmpty(_opt.UsdaApiKey) ? "DEMO_KEY" : _opt.UsdaApiKey;
        var url = $"foods/search?query={Uri.EscapeDataString(query)}&pageSize={pageSize}&api_key={key}";
        var resp = await _http.GetAsync(url, ct);
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound) return new List<FdcFood>();
        resp.EnsureSuccessStatusCode();
        var doc = await resp.Content.ReadFromJsonAsync<FdcSearchResult>(ct);
        return doc?.Foods ?? new List<FdcFood>();
    }

    public async Task<FdcFood?> GetByBarcodeAsync(string barcode, CancellationToken ct = default)
    {
        // FDC search by GTIN/UPC
        var foods = await SearchAsync($"\"{barcode}\"", 5, ct);
        return foods.FirstOrDefault(f => string.Equals(f.GtinUpc, barcode, StringComparison.OrdinalIgnoreCase))
               ?? foods.FirstOrDefault();
    }

    /// <summary>Maps FDC nutrients (per 100 g) to our Nutrients. Public for unit tests.</summary>
    public static Nutrients ToNutrients(FdcFood food)
    {
        double Get(int nutrientId) => food.FoodNutrients?.FirstOrDefault(n => n.NutrientId == nutrientId)?.Value ?? 0;
        // 1008 = Energy (kcal), 1003 = Protein, 1005 = Carbs, 1004 = Fat, 1079 = Fiber, 2000 = Sugars, 1258 = SFA, 1093 = Sodium(mg)
        var sodiumMg = Get(1093);
        return new Nutrients
        {
            Per = 100,
            Unit = "g",
            Kcal = Get(1008) > 0 ? Get(1008) : Get(2048) / 4.184, // 2048 = Energy (kJ)
            ProteinG = Get(1003),
            CarbsG = Get(1005),
            FatG = Get(1004),
            FiberG = Get(1079),
            SugarG = Get(2000),
            SaturatedFatG = Get(1258),
            SaltG = sodiumMg > 0 ? sodiumMg * 2.5 / 1000.0 : 0,
        };
    }
}

public class FdcSearchResult
{
    [JsonPropertyName("foods")] public List<FdcFood>? Foods { get; set; }
}

public class FdcFood
{
    [JsonPropertyName("fdcId")] public long FdcId { get; set; }
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("brandOwner")] public string? BrandOwner { get; set; }
    [JsonPropertyName("gtinUpc")] public string? GtinUpc { get; set; }
    [JsonPropertyName("servingSize")] public double? ServingSize { get; set; }
    [JsonPropertyName("servingSizeUnit")] public string? ServingSizeUnit { get; set; }
    [JsonPropertyName("foodNutrients")] public List<FdcNutrient>? FoodNutrients { get; set; }
}

public class FdcNutrient
{
    [JsonPropertyName("nutrientId")] public int NutrientId { get; set; }
    [JsonPropertyName("nutrientName")] public string? NutrientName { get; set; }
    [JsonPropertyName("value")] public double Value { get; set; }
    [JsonPropertyName("unitName")] public string? UnitName { get; set; }
}
