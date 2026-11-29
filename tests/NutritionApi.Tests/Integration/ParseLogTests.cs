using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using NutritionApi.Dtos;
using NutritionApi.Pagination;

namespace NutritionApi.Tests.Integration;

[Trait("Category", "Integration")]
public class ParseLogTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    public ParseLogTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Parse_Confirm_Log_Flow()
    {
        var client = await _factory.CreateAuthorizedClientAsync("parse-user", "parse@example.com");

        // 1) parse text -> proposals
        var parse = await client.PostAsJsonAsync("/v1/diary/parse", new { text = "200g chicken breast for lunch" });
        parse.StatusCode.Should().Be(HttpStatusCode.OK);
        var parsed = await parse.Content.ReadFromJsonAsync<ParseResponse>();
        parsed!.Items.Should().Contain(i => i.Name.Contains("chicken breast") && i.Grams == 200);
        var chicken = parsed.Items.First(i => i.Name.Contains("chicken breast"));
        chicken.Kcal.Should().BeApproximately(330, 1e-6); // 165 * 2

        // 2) confirm -> diary entry with snapshot
        var eatenAt = DateTime.UtcNow;
        var confirm = await client.PostAsJsonAsync("/v1/diary/entries/confirm", new
        {
            jobId = parsed.JobId,
            eatenAt,
            mealType = "Lunch",
            clientId = "parse-1",
            items = new[]
            {
                new { productId = (Guid?)null, customName = chicken.Name, grams = chicken.Grams, kcal = chicken.Kcal, proteinG = chicken.ProteinG, carbsG = chicken.CarbsG, fatG = chicken.FatG, fiberG = 0, sugarG = 0, saltG = 0 },
            },
        });
        confirm.StatusCode.Should().Be(HttpStatusCode.OK);
        var entry = await confirm.Content.ReadFromJsonAsync<DiaryEntryDto>();
        entry!.Items[0].Kcal.Should().BeApproximately(330, 1e-6);

        // 3) diary shows it
        var list = await client.GetFromJsonAsync<CursorPage<DiaryEntryDto>>($"/v1/diary?date={eatenAt:yyyy-MM-dd}");
        list!.Items.Should().Contain(e => e.Id == entry.Id);
    }

    [Fact]
    public async Task QuickAdd_IsIdempotentByClientId()
    {
        var client = await _factory.CreateAuthorizedClientAsync("quick-user", "quick@example.com");

        var body = new { text = "1 banana and 100g oats", eatenAt = DateTime.UtcNow, mealType = "Breakfast", clientId = "qa-1" };
        var r1 = await client.PostAsJsonAsync("/v1/diary/entries/quick-add", body);
        r1.StatusCode.Should().Be(HttpStatusCode.OK);
        var a = await r1.Content.ReadFromJsonAsync<QuickAddResponse>();
        a!.Items.Should().NotBeEmpty();

        var r2 = await client.PostAsJsonAsync("/v1/diary/entries/quick-add", body);
        var b = await r2.Content.ReadFromJsonAsync<QuickAddResponse>();
        b!.EntryId.Should().Be(a!.EntryId);
    }
}
