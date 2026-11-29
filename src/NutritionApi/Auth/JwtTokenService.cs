using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using NutritionApi.Configuration;
using NutritionApi.Data.Entities;

namespace NutritionApi.Auth;

public record TokenPair(string AccessToken, string RefreshToken, DateTime AccessExpiresAt, DateTime RefreshExpiresAt);

public interface IJwtTokenService
{
    TokenPair IssuePair(User user);
    string HashRefreshToken(string token);
}

public class JwtTokenService : IJwtTokenService
{
    private readonly JwtOptions _opt;
    public JwtTokenService(IOptions<AppOptions> options) => _opt = options.Value.Jwt;

    public TokenPair IssuePair(User user)
    {
        var now = DateTime.UtcNow;
        var accessExp = now.AddMinutes(_opt.AccessTokenMinutes);
        var refreshExp = now.AddDays(_opt.RefreshTokenDays);

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_opt.Key));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim("display_name", user.DisplayName),
        };
        var access = new JwtSecurityToken(_opt.Issuer, _opt.Audience, claims, now, accessExp, creds);
        var accessToken = new JwtSecurityTokenHandler().WriteToken(access);

        var refreshBytes = RandomNumberGenerator.GetBytes(48);
        var refreshToken = Convert.ToBase64String(refreshBytes);

        return new TokenPair(accessToken, refreshToken, accessExp, refreshExp);
    }

    public string HashRefreshToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
}
