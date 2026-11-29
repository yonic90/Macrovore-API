using System.Net;
using System.Net.Http.Json;
using FluentAssertions;

namespace NutritionApi.Tests.Integration;

[Trait("Category", "Integration")]
public class AuthFlowTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    public AuthFlowTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task GoogleLogin_Me_RefreshRotation_Logout()
    {
        var client = _factory.CreateClient();

        // 1) OIDC login (mocked)
        var login = await client.PostAsJsonAsync("/v1/auth/google",
            new { idToken = ApiFactory.FakeIdToken("sub-1", "alice@example.com", "Alice") });
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = await login.Content.ReadFromJsonAsync<ApiFactory.AuthResp>();
        auth!.AccessToken.Should().NotBeNullOrEmpty();
        auth.RefreshToken.Should().NotBeNullOrEmpty();
        auth.AccessExpiresAt.Should().BeAfter(DateTime.UtcNow);

        var authed = _factory.CreateClient();
        authed.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", auth.AccessToken);

        // 2) GET /v1/me
        var me = await authed.GetFromJsonAsync<NutritionApi.Dtos.UserDto>("/v1/me");
        me!.Email.Should().Be("alice@example.com");
        me.DisplayName.Should().Be("Alice");
        me.EmailVerified.Should().BeTrue();

        // 3) refresh rotation: old token must be rejected after use
        var refresh = await client.PostAsJsonAsync("/v1/auth/refresh", new { refreshToken = auth.RefreshToken });
        refresh.StatusCode.Should().Be(HttpStatusCode.OK);
        var rotated = await refresh.Content.ReadFromJsonAsync<ApiFactory.AuthResp>();
        rotated!.AccessToken.Should().NotBe(auth.AccessToken);

        var reuse = await client.PostAsJsonAsync("/v1/auth/refresh", new { refreshToken = auth.RefreshToken });
        reuse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 4) logout revokes
        var logout = await authed.PostAsJsonAsync("/v1/auth/logout", new { refreshToken = rotated.RefreshToken });
        logout.StatusCode.Should().Be(HttpStatusCode.OK);
        var afterLogout = await client.PostAsJsonAsync("/v1/auth/refresh", new { refreshToken = rotated.RefreshToken });
        afterLogout.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task EmailOtpFlow_IssuesTokens()
    {
        var client = _factory.CreateClient();
        var email = "otp-user@example.com";

        var req = await client.PostAsJsonAsync("/v1/auth/email", new { email });
        req.StatusCode.Should().Be(HttpStatusCode.OK);

        var code = await _factory.GetEmailOtpAsync(email);
        code.Should().NotBeNullOrEmpty();

        var verify = await client.PostAsJsonAsync("/v1/auth/email/verify", new { email, code });
        verify.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = await verify.Content.ReadFromJsonAsync<ApiFactory.AuthResp>();
        auth!.UserId.Should().NotBeEmpty();

        // wrong code rejected
        var bad = await client.PostAsJsonAsync("/v1/auth/email/verify", new { email = "other@example.com", code = "000000" });
        // other@example.com has no OTP requested -> 401
        bad.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Unauthorized_WithoutToken()
    {
        var client = _factory.CreateClient();
        var resp = await client.GetAsync("/v1/me");
        resp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
