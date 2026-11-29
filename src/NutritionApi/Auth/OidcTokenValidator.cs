using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using NutritionApi.Configuration;

namespace NutritionApi.Auth;

public record OidcIdentity(string Provider, string Subject, string? Email, string? Name);

public interface IOidcTokenValidator
{
    /// <summary>Validates an OIDC id_token and returns the identity. Throws on invalid token.</summary>
    Task<OidcIdentity> ValidateAsync(string provider, string idToken, CancellationToken ct = default);
}

public class OidcTokenValidator : IOidcTokenValidator
{
    private readonly AuthOptions _opt;
    private readonly IHttpClientFactory _http;
    private static readonly Dictionary<string, (JsonWebKeySet Keys, DateTime Fetched)> s_jwks = new();

    public OidcTokenValidator(IOptions<AppOptions> options, IHttpClientFactory http)
    {
        _opt = options.Value.Auth;
        _http = http;
    }

    public async Task<OidcIdentity> ValidateAsync(string provider, string idToken, CancellationToken ct = default)
    {
        var handler = new JwtSecurityTokenHandler();
        if (!_opt.MockOidc)
        {
            var (issuer, jwksUrl) = provider switch
            {
                "google" => (_opt.GoogleIssuer, _opt.GoogleJwksUrl),
                "apple" => (_opt.AppleIssuer, _opt.AppleJwksUrl),
                _ => throw new InvalidOperationException($"Unknown OIDC provider {provider}"),
            };
            var keys = await GetKeysAsync(jwksUrl, ct);
            var principal = handler.ValidateToken(idToken, new TokenValidationParameters
            {
                ValidIssuer = issuer,
                ValidAudiences = null, // client_id varies per platform; set per-app in prod
                IssuerSigningKeys = keys,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromMinutes(2),
            }, out _);
            return ToIdentity(provider, principal.Claims);
        }

        // DEV MOCK: decode without signature verification. Never enable in production.
        var token = handler.ReadJwtToken(idToken);
        return ToIdentity(provider, token.Claims);
    }

    private static OidcIdentity ToIdentity(string provider, IEnumerable<Claim> claims)
    {
        var sub = claims.FirstOrDefault(c => c.Type == "sub")?.Value
                  ?? throw new SecurityTokenException("id_token missing sub");
        var email = claims.FirstOrDefault(c => c.Type is "email")?.Value;
        var name = claims.FirstOrDefault(c => c.Type is "name")?.Value;
        return new OidcIdentity(provider, sub, email, name);
    }

    private async Task<IEnumerable<SecurityKey>> GetKeysAsync(string jwksUrl, CancellationToken ct)
    {
        lock (s_jwks)
        {
            if (s_jwks.TryGetValue(jwksUrl, out var cached) && cached.Fetched > DateTime.UtcNow.AddHours(-1))
                return cached.Keys.GetSigningKeys();
        }
        var client = _http.CreateClient("oidc");
        var json = await client.GetStringAsync(jwksUrl, ct);
        var set = new JsonWebKeySet(json);
        lock (s_jwks) s_jwks[jwksUrl] = (set, DateTime.UtcNow);
        return set.GetSigningKeys();
    }
}
