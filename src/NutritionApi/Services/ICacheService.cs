using Microsoft.Extensions.Caching.Memory;

namespace NutritionApi.Services;

public interface ICacheService
{
    Task<string?> GetStringAsync(string key);
    Task SetStringAsync(string key, string value, TimeSpan ttl);
    Task<bool> AddAsync(string key, string value, TimeSpan ttl); // set-if-absent
    Task DeleteAsync(string key);
    Task<T?> GetAsync<T>(string key);
    Task SetAsync<T>(string key, T value, TimeSpan ttl);
}

/// <summary>Redis-backed cache (StackExchange.Redis). Falls back to in-memory when disabled/unavailable.</summary>
public class RedisCacheService : ICacheService, IDisposable
{
    private readonly StackExchange.Redis.ConnectionMultiplexer? _redis;
    private readonly MemoryCacheService _fallback = new();
    private readonly ILogger<RedisCacheService> _logger;

    public RedisCacheService(IConfiguration config, ILogger<RedisCacheService> logger)
    {
        _logger = logger;
        var cs = config.GetConnectionString("Redis");
        if (string.IsNullOrWhiteSpace(cs) || cs.Equals("disabled", StringComparison.OrdinalIgnoreCase)) return;
        try { _redis = StackExchange.Redis.ConnectionMultiplexer.Connect(cs); }
        catch (Exception ex) { _logger.LogWarning(ex, "Redis unavailable, using in-memory cache"); }
    }

    private StackExchange.Redis.IDatabase Db => _redis?.GetDatabase() ?? throw new InvalidOperationException("no redis");

    public async Task<string?> GetStringAsync(string key) =>
        _redis is null ? await _fallback.GetStringAsync(key) : (string?)(await Db.StringGetAsync(key));

    public async Task SetStringAsync(string key, string value, TimeSpan ttl)
    {
        if (_redis is null) { await _fallback.SetStringAsync(key, value, ttl); return; }
        await Db.StringSetAsync(key, value, ttl);
    }

    public async Task<bool> AddAsync(string key, string value, TimeSpan ttl)
    {
        if (_redis is null) return await _fallback.AddAsync(key, value, ttl);
        return await Db.StringSetAsync(key, value, ttl, StackExchange.Redis.When.NotExists);
    }

    public async Task DeleteAsync(string key)
    {
        if (_redis is null) { await _fallback.DeleteAsync(key); return; }
        await Db.KeyDeleteAsync(key);
    }

    public async Task<T?> GetAsync<T>(string key)
    {
        var s = await GetStringAsync(key);
        return s is null ? default : System.Text.Json.JsonSerializer.Deserialize<T>(s);
    }

    public async Task SetAsync<T>(string key, T value, TimeSpan ttl) =>
        await SetStringAsync(key, System.Text.Json.JsonSerializer.Serialize(value), ttl);

    public void Dispose() => _redis?.Dispose();
}

/// <summary>In-memory cache used in tests / when Redis is disabled.</summary>
public class MemoryCacheService : ICacheService
{
    private readonly Microsoft.Extensions.Caching.Memory.MemoryCache _cache = new(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions());

    public Task<string?> GetStringAsync(string key) => Task.FromResult(_cache.TryGetValue(key, out string? v) ? v : null);
    public Task SetStringAsync(string key, string value, TimeSpan ttl) { _cache.Set(key, value, ttl); return Task.CompletedTask; }
    public Task<bool> AddAsync(string key, string value, TimeSpan ttl)
    {
        if (_cache.TryGetValue(key, out _)) return Task.FromResult(false);
        _cache.Set(key, value, ttl);
        return Task.FromResult(true);
    }
    public Task DeleteAsync(string key) { _cache.Remove(key); return Task.CompletedTask; }
    public async Task<T?> GetAsync<T>(string key)
    {
        var s = await GetStringAsync(key);
        return s is null ? default : System.Text.Json.JsonSerializer.Deserialize<T>(s);
    }
    public async Task SetAsync<T>(string key, T value, TimeSpan ttl) =>
        await SetStringAsync(key, System.Text.Json.JsonSerializer.Serialize(value), ttl);
}
