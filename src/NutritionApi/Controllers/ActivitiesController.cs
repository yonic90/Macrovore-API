using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NutritionApi.Auth;
using NutritionApi.Data;
using NutritionApi.Data.Entities;
using NutritionApi.Dtos;
using NutritionApi.Pagination;

namespace NutritionApi.Controllers;

[Route("v1/activities")]
public class ActivitiesController : BaseApiController
{
    private readonly AppDbContext _db;
    private readonly ICurrentUser _cu;
    public ActivitiesController(AppDbContext db, ICurrentUser cu) { _db = db; _cu = cu; }

    private Guid Uid => UserIdOrThrow(_cu);

    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? cursor, [FromQuery] int limit = 100)
    {
        limit = Math.Clamp(limit, 1, 500);
        var q = _db.ActivityEntries.Where(a => a.UserId == Uid);
        if (from.HasValue) q = q.Where(a => a.StartedAt >= from.Value);
        if (to.HasValue) q = q.Where(a => a.StartedAt <= to.Value);
        var all = await q.OrderByDescending(a => a.StartedAt).ThenByDescending(a => a.Id).ToListAsync();
        var page = CursorPaging.Page(all, cursor, limit, a => a.StartedAt, a => a.Id, k => k.ToString("O"));
        return Ok(new CursorPage<ActivityDto>
        {
            Items = page.Items.Select(a => new ActivityDto(a.Id, a.StartedAt, a.DurationS, a.Type, a.KcalBurned, a.Source.ToString(), a.ExternalId)).ToList(),
            NextCursor = page.NextCursor,
            HasMore = page.HasMore,
        });
    }

    [HttpPost]
    public async Task<ActionResult<ActivityDto>> Post([FromBody] ActivityInput req)
    {
        var source = Enum.Parse<ActivitySource>(req.Source, true);
        if (!string.IsNullOrEmpty(req.ExternalId))
        {
            var existing = await _db.ActivityEntries.FirstOrDefaultAsync(a => a.Source == source && a.ExternalId == req.ExternalId);
            if (existing != null) return Ok(new ActivityDto(existing.Id, existing.StartedAt, existing.DurationS, existing.Type, existing.KcalBurned, existing.Source.ToString(), existing.ExternalId));
        }
        var a = new ActivityEntry
        {
            UserId = Uid,
            StartedAt = req.StartedAt.ToUniversalTime(),
            DurationS = req.DurationS,
            Type = req.Type,
            KcalBurned = req.KcalBurned,
            Source = source,
            ExternalId = req.ExternalId,
        };
        _db.ActivityEntries.Add(a);
        await _db.SaveChangesAsync();
        return Ok(new ActivityDto(a.Id, a.StartedAt, a.DurationS, a.Type, a.KcalBurned, a.Source.ToString(), a.ExternalId));
    }
}
