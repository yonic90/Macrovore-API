using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using NutritionApi.Dtos;

namespace NutritionApi.Tests.Integration;

[Trait("Category", "Integration")]
public class BarcodeChainTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    public BarcodeChainTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task ScanBarcode_FallsThroughToOff_ThenCachesLocally()
    {
        var client = await _factory.CreateAuthorizedClientAsync("scan-user", "scan@example.com");

        // 1st call: stub OFF has the product -> Source=OpenFoodFacts
        var r1 = await client.PostAsJsonAsync("/v1/scan/barcode", new { code = StubFoodServer.KnownBarcode });
        r1.StatusCode.Should().Be(HttpStatusCode.OK);
        var p1 = await r1.Content.ReadFromJsonAsync<ProductDto>();
        p1!.Name.Should().Be("Stub Rolled Oats");
        p1.Source.Should().Be("OpenFoodFacts");
        p1.Nutrients!.Kcal.Should().Be(350);
        p1.MatchedFrom.Should().Be("openfoodfacts");

        // 2nd call: served from local Product table (cached hit)
        var r2 = await client.PostAsJsonAsync("/v1/scan/barcode", new { code = StubFoodServer.KnownBarcode });
        var p2 = await r2.Content.ReadFromJsonAsync<ProductDto>();
        p2!.Id.Should().Be(p1.Id);
        p2.MatchedFrom.Should().Be("local");

        // GET /v1/products?barcode= works too
        var g = await client.GetFromJsonAsync<ProductDto>($"/v1/products?barcode={StubFoodServer.KnownBarcode}");
        g!.Id.Should().Be(p1.Id);
    }

    [Fact]
    public async Task ScanBarcode_Unknown_Returns404()
    {
        var client = await _factory.CreateAuthorizedClientAsync("scan-404", "scan404@example.com");
        var resp = await client.PostAsJsonAsync("/v1/scan/barcode", new { code = "unknown-barcode-000" });
        resp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Search_UsesFdcStub_AndCachesAsProduct()
    {
        var client = await _factory.CreateAuthorizedClientAsync("search-user", "search@example.com");
        var resp = await client.GetAsync("/v1/products/search?q=chicken");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await resp.Content.ReadFromJsonAsync<SearchProductsResponse>();
        result!.Items.Should().Contain(p => p.Name == "Stub FDC Chicken Breast" && p.Source == "UsdaFdc");
    }

    [Fact]
    public async Task Search_ChainIncludesOpenFoodFacts()
    {
        var client = await _factory.CreateAuthorizedClientAsync("search-off", "searchoff@example.com");
        var resp = await client.GetAsync("/v1/products/search?q=cola");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await resp.Content.ReadFromJsonAsync<SearchProductsResponse>();
        result!.Items.Should().Contain(p => p.Name == "Stub Cola" && p.Source == "OpenFoodFacts");
        var cola = result.Items.First(p => p.Name == "Stub Cola");
        cola.Barcode.Should().Be("5449000000996");
        cola.Nutrients!.Kcal.Should().Be(42);
    }

    [Fact]
    public async Task OffSearch_LiveEndpoint_ReturnsStubData()
    {
        var client = await _factory.CreateAuthorizedClientAsync("off-live", "offlive@example.com");
        var resp = await client.GetAsync("/v1/products/off-search?q=cola&page=1&pageSize=10");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var json = await resp.Content.ReadFromJsonAsync<System.Text.Json.JsonDocument>();
        json!.RootElement.GetProperty("source").GetString().Should().Be("openfoodfacts");
        json.RootElement.GetProperty("count").GetInt32().Should().Be(1);
        json.RootElement.GetProperty("items")[0].GetProperty("name").GetString().Should().Be("Stub Cola");
    }
}
