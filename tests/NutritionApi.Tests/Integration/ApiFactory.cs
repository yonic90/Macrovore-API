using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace NutritionApi.Tests.Integration;

/// <summary>
/// WebApplicationFactory backed by a real Postgres (Testcontainers) and a local stub for OFF/FDC.
/// S3 is faked, OIDC/OTP are mocked, Hangfire server is off (jobs enqueued only).
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _pg = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase("nutritionapi_test")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .Build();

    public StubFoodServer Stub { get; } = new();

    public Task InitializeAsync() => _pg.StartAsync();

    public new async Task DisposeAsync()
    {
        await _pg.DisposeAsync();
        await Stub.DisposeAsync();
        await base.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", _pg.GetConnectionString());
        builder.UseSetting("ConnectionStrings:Redis", "disabled");
        builder.UseSetting("Jwt:Key", "TEST_KEY_0123456789abcdef0123456789abcdef0123456789");
        builder.UseSetting("Aes:KeyBase64", Convert.ToBase64String(new byte[32]));
        builder.UseSetting("S3:UseFake", "true");
        builder.UseSetting("Auth:MockOidc", "true");
        builder.UseSetting("Auth:MockOtp", "true");
        builder.UseSetting("Hangfire:RunServerInWeb", "false");
        builder.UseSetting("Seed:Enabled", "true");
        builder.UseSetting("ExternalApis:OpenFoodFactsBaseUrl", Stub.BaseUrl);
        builder.UseSetting("ExternalApis:UsdaFdcBaseUrl", Stub.BaseUrl);
        builder.UseSetting("ExternalApis:UsdaApiKey", "TEST");
    }

    // ---- helpers ----

    public static string FakeIdToken(string sub, string email, string name = "Test User")
    {
        string B64(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var header = B64("{\"alg\":\"RS256\",\"typ\":\"JWT\"}");
        var payload = B64($"{{\"sub\":\"{sub}\",\"email\":\"{email}\",\"name\":\"{name}\"}}");
        return $"{header}.{payload}.{B64("sig")}";
    }

    /// <summary>Logs in via the mocked Google OIDC endpoint and returns an authorized client.</summary>
    public async Task<HttpClient> CreateAuthorizedClientAsync(string sub = "test-sub-1", string email = "test@example.com")
    {
        var client = CreateClient();
        var resp = await client.PostAsJsonAsync("/v1/auth/google", new { idToken = FakeIdToken(sub, email) });
        resp.EnsureSuccessStatusCode();
        var auth = await resp.Content.ReadFromJsonAsync<AuthResp>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return client;
    }

    public async Task<string> GetEmailOtpAsync(string email)
    {
        using var scope = Services.CreateScope();
        var cache = scope.ServiceProvider.GetRequiredService<NutritionApi.Services.ICacheService>();
        return (await cache.GetStringAsync($"dev:otp:email:{email.ToLowerInvariant()}"))!;
    }

    public record AuthResp(Guid UserId, string AccessToken, string RefreshToken, DateTime AccessExpiresAt, DateTime RefreshExpiresAt, string DisplayName);
}
