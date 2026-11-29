using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NutritionApi.Auth;
using NutritionApi.Configuration;
using NutritionApi.Data;
using NutritionApi.Data.Entities;
using NutritionApi.Dtos;
using NutritionApi.Services;

namespace NutritionApi.Controllers;

[ApiController]
[Route("v1/auth")]
[AllowAnonymous]
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("auth")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IJwtTokenService _jwt;
    private readonly IOidcTokenValidator _oidc;
    private readonly ICacheService _cache;
    private readonly IMessageSender _sender;
    private readonly IAuditService _audit;
    private readonly AuthOptions _authOpt;
    private readonly ILogger<AuthController> _logger;

    public AuthController(AppDbContext db, IJwtTokenService jwt, IOidcTokenValidator oidc, ICacheService cache,
        IMessageSender sender, IAuditService audit, IOptions<AppOptions> options, ILogger<AuthController> logger)
    {
        _db = db; _jwt = jwt; _oidc = oidc; _cache = cache; _sender = sender; _audit = audit;
        _authOpt = options.Value.Auth; _logger = logger;
    }

    // ---- OIDC (google / apple) ----
    [HttpPost("google")]
    public Task<AuthResponse> Google([FromBody] OidcLoginRequest req) => OidcLogin("google", req);

    [HttpPost("apple")]
    public Task<AuthResponse> Apple([FromBody] OidcLoginRequest req) => OidcLogin("apple", req);

    private async Task<AuthResponse> OidcLogin(string provider, OidcLoginRequest req)
    {
        var identity = await _oidc.ValidateAsync(provider, req.IdToken);
        var providerEnum = Enum.Parse<AuthProvider>(provider, true);
        var authIdentity = await _db.AuthIdentities
            .Include(a => a.User)
            .FirstOrDefaultAsync(a => a.Provider == providerEnum && a.Subject == identity.Subject);

        User user;
        if (authIdentity != null)
        {
            user = authIdentity.User;
        }
        else
        {
            user = await _db.Users.FirstOrDefaultAsync(u => identity.Email != null && u.Email == identity.Email)
                 ?? new User { Email = identity.Email, DisplayName = identity.Name ?? identity.Email ?? "User" };
            if (user.Id == Guid.Empty) { user.Id = Guid.NewGuid(); _db.Users.Add(user); }
            if (identity.Email != null && user.EmailVerifiedAt == null) user.EmailVerifiedAt = DateTime.UtcNow;
            _db.AuthIdentities.Add(new AuthIdentity { UserId = user.Id, Provider = providerEnum, Subject = identity.Subject });
        }
        var tokens = await IssueAndStoreAsync(user);
        await _audit.LogAsync(user.Id, "auth.login", "AuthIdentity", provider);
        return ToResponse(user, tokens);
    }

    // ---- Email OTP ----
    [HttpPost("email")]
    public async Task<IActionResult> EmailOtp([FromBody] EmailOtpRequest req)
    {
        var code = RandomNumberGenerator.GetInt32(0, (int)Math.Pow(10, _authOpt.OtpLength)).ToString($"D{_authOpt.OtpLength}");
        await _cache.SetStringAsync($"otp:email:{req.Email.ToLowerInvariant()}", Hash(code), TimeSpan.FromMinutes(_authOpt.OtpTtlMinutes));
        if (_authOpt.MockOtp)
        {
            _logger.LogInformation("[DEV] OTP for {Email}: {Code}", req.Email, code);
            await _cache.SetStringAsync($"dev:otp:email:{req.Email.ToLowerInvariant()}", code, TimeSpan.FromMinutes(_authOpt.OtpTtlMinutes));
        }
        await _sender.SendEmailAsync(req.Email, "Your NutritionApi code", $"Code: {code}");
        return Ok(new { sent = true });
    }

    [HttpPost("email/verify")]
    public async Task<AuthResponse> EmailVerify([FromBody] EmailOtpVerifyRequest req)
    {
        await VerifyOtpAsync("email", req.Email.ToLowerInvariant(), req.Code);
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == req.Email)
                   ?? throw new InvalidOperationException("Request an OTP first");
        user.EmailVerifiedAt ??= DateTime.UtcNow;
        if (!await _db.AuthIdentities.AnyAsync(a => a.UserId == user.Id && a.Provider == AuthProvider.Email))
            _db.AuthIdentities.Add(new AuthIdentity { UserId = user.Id, Provider = AuthProvider.Email, Subject = req.Email });
        var tokens = await IssueAndStoreAsync(user);
        await _audit.LogAsync(user.Id, "auth.login", "AuthIdentity", "email");
        return ToResponse(user, tokens);
    }

    // ---- Phone OTP ----
    [HttpPost("phone/otp")]
    public async Task<IActionResult> PhoneOtp([FromBody] PhoneOtpRequest req)
    {
        var code = RandomNumberGenerator.GetInt32(0, (int)Math.Pow(10, _authOpt.OtpLength)).ToString($"D{_authOpt.OtpLength}");
        await _cache.SetStringAsync($"otp:phone:{req.Phone}", Hash(code), TimeSpan.FromMinutes(_authOpt.OtpTtlMinutes));
        if (_authOpt.MockOtp)
        {
            _logger.LogInformation("[DEV] OTP for {Phone}: {Code}", req.Phone, code);
            await _cache.SetStringAsync($"dev:otp:phone:{req.Phone}", code, TimeSpan.FromMinutes(_authOpt.OtpTtlMinutes));
        }
        await _sender.SendSmsAsync(req.Phone, $"Your NutritionApi code: {code}");
        return Ok(new { sent = true });
    }

    [HttpPost("phone/verify")]
    public async Task<AuthResponse> PhoneVerify([FromBody] PhoneOtpVerifyRequest req)
    {
        await VerifyOtpAsync("phone", req.Phone, req.Code);
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Phone == req.Phone)
                   ?? new User { Phone = req.Phone, DisplayName = req.Phone };
        if (user.Id == Guid.Empty) { user.Id = Guid.NewGuid(); _db.Users.Add(user); }
        user.PhoneVerifiedAt ??= DateTime.UtcNow;
        if (!await _db.AuthIdentities.AnyAsync(a => a.UserId == user.Id && a.Provider == AuthProvider.Phone))
            _db.AuthIdentities.Add(new AuthIdentity { UserId = user.Id, Provider = AuthProvider.Phone, Subject = req.Phone });
        var tokens = await IssueAndStoreAsync(user);
        await _audit.LogAsync(user.Id, "auth.login", "AuthIdentity", "phone");
        return ToResponse(user, tokens);
    }

    // ---- Refresh (rotation, hashed in DB) ----
    [HttpPost("refresh")]
    public async Task<AuthResponse> Refresh([FromBody] RefreshRequest req)
    {
        var hash = _jwt.HashRefreshToken(req.RefreshToken);
        var stored = await _db.RefreshTokens.FirstOrDefaultAsync(r => r.TokenHash == hash);
        if (stored == null || stored.RevokedAt != null || stored.ExpiresAt < DateTime.UtcNow)
            throw new UnauthorizedAccessException("Invalid or expired refresh token");
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == stored.UserId)
                   ?? throw new UnauthorizedAccessException("User not found");

        // rotate
        stored.RevokedAt = DateTime.UtcNow;
        var tokens = await IssueAndStoreAsync(user);
        stored.ReplacedByHash = _jwt.HashRefreshToken(tokens.RefreshToken);
        await _db.SaveChangesAsync();
        return ToResponse(user, tokens);
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout([FromBody] RefreshRequest req)
    {
        var hash = _jwt.HashRefreshToken(req.RefreshToken);
        var stored = await _db.RefreshTokens.FirstOrDefaultAsync(r => r.TokenHash == hash);
        if (stored != null) { stored.RevokedAt = DateTime.UtcNow; await _db.SaveChangesAsync(); }
        return Ok(new { loggedOut = true });
    }

    private async Task VerifyOtpAsync(string channel, string subject, string code)
    {
        var stored = await _cache.GetStringAsync($"otp:{channel}:{subject}");
        if (stored == null || stored != Hash(code))
            throw new UnauthorizedAccessException("Invalid or expired code");
        await _cache.DeleteAsync($"otp:{channel}:{subject}");
    }

    private async Task<TokenPair> IssueAndStoreAsync(User user)
    {
        var tokens = _jwt.IssuePair(user);
        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = _jwt.HashRefreshToken(tokens.RefreshToken),
            ExpiresAt = tokens.RefreshExpiresAt,
        });
        await _db.SaveChangesAsync();
        return tokens;
    }

    private static AuthResponse ToResponse(User u, TokenPair t) =>
        new(u.Id, t.AccessToken, t.RefreshToken, t.AccessExpiresAt, t.RefreshExpiresAt, u.DisplayName);

    private static string Hash(string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code))).ToLowerInvariant();
}
