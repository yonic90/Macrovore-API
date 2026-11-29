using System.Security.Cryptography;
using System.Text;
using NutritionApi.Auth;
using NutritionApi.Services;

namespace NutritionApi.Middleware;

/// <summary>
/// Replays responses for duplicate Idempotency-Key on write requests (24h window).
/// Key is scoped to user + method + path + body hash.
/// </summary>
public class IdempotencyMiddleware
{
    private readonly RequestDelegate _next;
    private static readonly HashSet<string> s_methods = new(StringComparer.OrdinalIgnoreCase) { "POST", "PUT", "PATCH", "DELETE" };

    public IdempotencyMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext ctx, ICacheService cache, ICurrentUser currentUser)
    {
        if (!s_methods.Contains(ctx.Request.Method) || !ctx.Request.Headers.TryGetValue("Idempotency-Key", out var keyHeader))
        {
            await _next(ctx);
            return;
        }

        var key = keyHeader.ToString();
        if (key.Length > 128) { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsync("{\"error\":\"Idempotency-Key too long\"}"); return; }

        ctx.Request.EnableBuffering();
        string bodyHash;
        using (var reader = new StreamReader(ctx.Request.Body, Encoding.UTF8, leaveOpen: true))
        {
            var body = await reader.ReadToEndAsync();
            ctx.Request.Body.Position = 0;
            bodyHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body))).ToLowerInvariant()[..16];
        }

        var cacheKey = $"idem:{currentUser.UserId?.ToString() ?? "anon"}:{ctx.Request.Method}:{ctx.Request.Path}:{key}:{bodyHash}";
        var cached = await cache.GetStringAsync(cacheKey);
        if (cached != null)
        {
            var parts = cached.Split('\n', 2);
            ctx.Response.StatusCode = int.Parse(parts[0]);
            ctx.Response.ContentType = "application/json";
            await ctx.Response.WriteAsync(parts[1]);
            return;
        }

        var originalBody = ctx.Response.Body;
        await using var buffer = new MemoryStream();
        ctx.Response.Body = buffer;
        try
        {
            await _next(ctx);
            if (ctx.Response.StatusCode is >= 200 and < 300)
            {
                buffer.Position = 0;
                var responseBody = await new StreamReader(buffer).ReadToEndAsync();
                await cache.SetStringAsync(cacheKey, $"{ctx.Response.StatusCode}\n{responseBody}", TimeSpan.FromHours(24));
                buffer.Position = 0;
                await buffer.CopyToAsync(originalBody);
            }
            else
            {
                buffer.Position = 0;
                await buffer.CopyToAsync(originalBody);
            }
        }
        finally
        {
            ctx.Response.Body = originalBody;
        }
    }
}
