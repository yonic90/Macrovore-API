using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using NutritionApi.Dtos;
using NutritionApi.Pagination;

namespace NutritionApi.Tests.Integration;

[Trait("Category", "Integration")]
public class DiaryTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    public DiaryTests(ApiFactory factory) => _factory = factory;

    private async Task<Guid> CreateProductAsync(HttpClient client, string name = "Test Chicken", double kcalPer100 = 165)
    {
        var resp = await client.PostAsJsonAsync("/v1/products", new
        {
            name,
            nutrients = new { per = 100, unit = "g", kcal = kcalPer100, proteinG = 31, carbsG = 0, fatG = 3.6, fiberG = 0, sugarG = 0, saturatedFatG = 1, saltG = 0.07 },
        });
        resp.EnsureSuccessStatusCode();
        var p = await resp.Content.ReadFromJsonAsync<ProductDto>();
        return p!.Id;
    }

    [Fact]
    public async Task DiaryCrud_AndIdempotentClientId_AndStats()
    {
        var client = await _factory.CreateAuthorizedClientAsync("diary-user", "diary@example.com");
        var productId = await CreateProductAsync(client);
        var today = DateTime.UtcNow;

        // create
        var create = await client.PostAsJsonAsync("/v1/diary/entries", new
        {
            eatenAt = today,
            mealType = "Lunch",
            clientId = "c-1",
            items = new[] { new { productId, grams = 200 } },
        });
        create.StatusCode.Should().Be(HttpStatusCode.OK);
        var entry = await create.Content.ReadFromJsonAsync<DiaryEntryDto>();
        entry!.Items.Should().HaveCount(1);
        entry.Items[0].Kcal.Should().BeApproximately(330, 1e-6); // 165 * 2
        entry.Items[0].ProteinG.Should().BeApproximately(62, 1e-6);

        // idempotent: same ClientId returns the same entry
        var again = await client.PostAsJsonAsync("/v1/diary/entries", new
        {
            eatenAt = today,
            mealType = "Lunch",
            clientId = "c-1",
            items = new[] { new { productId, grams = 200 } },
        });
        var entry2 = await again.Content.ReadFromJsonAsync<DiaryEntryDto>();
        entry2!.Id.Should().Be(entry.Id);

        // list by date
        var list = await client.GetFromJsonAsync<CursorPage<DiaryEntryDto>>($"/v1/diary?date={today:yyyy-MM-dd}");
        list!.Items.Should().Contain(e => e.Id == entry.Id);

        // update
        var upd = await client.PutAsJsonAsync($"/v1/diary/entries/{entry.Id}", new { note = "updated" });
        upd.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await upd.Content.ReadFromJsonAsync<DiaryEntryDto>();
        updated!.Note.Should().Be("updated");

        // stats reflect the entry
        var stats = await client.GetFromJsonAsync<List<DailyStatsDto>>(
            $"/v1/stats/daily?from={today.AddDays(-1):yyyy-MM-dd}&to={today.AddDays(1):yyyy-MM-dd}");
        var day = stats!.First(s => s.Date == DateOnly.FromDateTime(today));
        day.KcalIn.Should().BeApproximately(330, 1e-6);

        // delete (soft)
        var del = await client.DeleteAsync($"/v1/diary/entries/{entry.Id}");
        del.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var listAfter = await client.GetFromJsonAsync<CursorPage<DiaryEntryDto>>($"/v1/diary?date={today:yyyy-MM-dd}");
        listAfter!.Items.Should().NotContain(e => e.Id == entry.Id);
    }

    [Fact]
    public async Task Validation_RejectsEmptyItems()
    {
        var client = await _factory.CreateAuthorizedClientAsync("diary-val", "diaryval@example.com");
        var resp = await client.PostAsJsonAsync("/v1/diary/entries", new
        {
            eatenAt = DateTime.UtcNow,
            mealType = "Snack",
            clientId = "c-bad",
            items = Array.Empty<object>(),
        });
        resp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
