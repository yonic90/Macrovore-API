using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NutritionApi.Auth;
using NutritionApi.Data;
using NutritionApi.Data.Entities;
using NutritionApi.Dtos;
using NutritionApi.Pagination;

namespace NutritionApi.Controllers;

[Route("v1/weight")]
public class WeightController : BaseApiController
{
    private readonly AppDbContext _db;
    private readonly ICurrentUser _cu;
    public WeightController(AppDbContext db, ICurrentUser cu) { _db = db; _cu = cu; }

    private Guid Uid => UserIdOrThrow(_cu);

    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? cursor, [FromQuery] int limit = 100)
    {
        limit = Math.Clamp(limit, 1, 500);
        var q = _db.WeightEntries.Where(w => w.UserId == Uid);
        if (from.HasValue) q = q.Where(w => w.MeasuredAt >= from.Value);
        if (to.HasValue) q = q.Where(w => w.MeasuredAt <= to.Value);
        var all = await q.OrderByDescending(w => w.MeasuredAt).ThenByDescending(w => w.Id).ToListAsync();
        var page = CursorPaging.Page(all, cursor, limit, w => w.MeasuredAt, w => w.Id, k => k.ToString("O"));
        return Ok(new CursorPage<WeightDto>
        {
            Items = page.Items.Select(w => new WeightDto(w.Id, w.MeasuredAt, w.Kg, w.Source.ToString(), w.ClientId)).ToList(),
            NextCursor = page.NextCursor,
            HasMore = page.HasMore,
        });
    }

    [HttpPost]
    public async Task<ActionResult<WeightDto>> Post([FromBody] WeightInput req)
    {
        if (!string.IsNullOrEmpty(req.ClientId))
        {
            var existing = await _db.WeightEntries.FirstOrDefaultAsync(w => w.UserId == Uid && w.ClientId == req.ClientId);
            if (existing != null) return Ok(new WeightDto(existing.Id, existing.MeasuredAt, existing.Kg, existing.Source.ToString(), existing.ClientId));
        }
        var w = new WeightEntry
        {
            UserId = Uid,
            MeasuredAt = req.MeasuredAt.ToUniversalTime(),
            Kg = req.Kg,
            Source = Enum.Parse<WeightSource>(req.Source, true),
            ClientId = req.ClientId,
        };
        _db.WeightEntries.Add(w);
        await _db.SaveChangesAsync();
        return Ok(new WeightDto(w.Id, w.MeasuredAt, w.Kg, w.Source.ToString(), w.ClientId));
    }
}
