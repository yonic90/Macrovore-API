using NutritionApi.Data;
using NutritionApi.Data.Entities;

namespace NutritionApi.Services;

public interface IAuditService
{
    Task LogAsync(Guid? userId, string action, string? entity = null, string? entityId = null);
}

public class AuditService : IAuditService
{
    private readonly AppDbContext _db;
    public AuditService(AppDbContext db) => _db = db;

    public async Task LogAsync(Guid? userId, string action, string? entity = null, string? entityId = null)
    {
        _db.AuditLogs.Add(new AuditLog { UserId = userId, Action = action, Entity = entity, EntityId = entityId });
        await _db.SaveChangesAsync();
    }
}
