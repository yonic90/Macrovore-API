using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NutritionApi.Auth;
using NutritionApi.Data;
using NutritionApi.Dtos;

namespace NutritionApi.Controllers;

[Route("v1/stats")]
public class StatsController : BaseApiController
{
    private readonly AppDbContext _db;
    private readonly ICurrentUser _cu;
    public StatsController(AppDbContext db, ICurrentUser cu) { _db = db; _cu = cu; }

    private Guid Uid => UserIdOrThrow(_cu);

    /// <summary>Daily kcal in/out, net, macros vs goals, latest weight.</summary>
    [HttpGet("daily")]
    public async Task<List<DailyStatsDto>> Daily([FromQuery] DateTime from, [FromQuery] DateTime to)
    {
        var entries = await _db.DiaryEntries.Include(e => e.Items)
            .Where(e => e.UserId == Uid && e.DeletedAt == null && e.EatenAt >= from && e.EatenAt <= to)
            .ToListAsync();
        var activities = await _db.ActivityEntries
            .Where(a => a.UserId == Uid && a.StartedAt >= from && a.StartedAt <= to).ToListAsync();
        var weights = await _db.WeightEntries
            .Where(w => w.UserId == Uid && w.MeasuredAt >= from && w.MeasuredAt <= to).ToListAsync();
        var goals = await _db.Goals.Where(g => g.UserId == Uid).OrderByDescending(g => g.EffectiveFrom).ToListAsync();

        var days = Enumerable.Range(0, (int)(to.Date - from.Date).TotalDays + 1)
            .Select(i => from.Date.AddDays(i)).ToList();
        return days.Select(d =>
        {
            var dayEntries = entries.Where(e => e.EatenAt.Date == d).ToList();
            var items = dayEntries.SelectMany(e => e.Items).ToList();
            var kcalIn = items.Sum(i => i.Kcal);
            var kcalOut = activities.Where(a => a.StartedAt.Date == d).Sum(a => a.KcalBurned);
            var goal = goals.FirstOrDefault(g => g.EffectiveFrom <= DateOnly.FromDateTime(d)) ?? goals.LastOrDefault();
            var weight = weights.Where(w => w.MeasuredAt.Date <= d).OrderByDescending(w => w.MeasuredAt).FirstOrDefault();
            return new DailyStatsDto(
                DateOnly.FromDateTime(d), kcalIn, kcalOut, kcalIn - kcalOut,
                items.Sum(i => i.ProteinG), items.Sum(i => i.CarbsG), items.Sum(i => i.FatG),
                items.Sum(i => i.FiberG), items.Sum(i => i.SugarG), items.Sum(i => i.SaltG),
                weight?.Kg, goal?.TargetKcal, goal?.ProteinG, goal?.CarbsG, goal?.FatG);
        }).ToList();
    }

    /// <summary>Weight series + 7-day moving average.</summary>
    [HttpGet("weight")]
    public async Task<WeightStatsDto> WeightSeries([FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var q = _db.WeightEntries.Where(w => w.UserId == Uid);
        if (from.HasValue) q = q.Where(w => w.MeasuredAt >= from.Value);
        if (to.HasValue) q = q.Where(w => w.MeasuredAt <= to.Value);
        var points = await q.OrderBy(w => w.MeasuredAt).ToListAsync();
        var result = new List<WeightPointDto>();
        for (var i = 0; i < points.Count; i++)
        {
            var window = points.Skip(Math.Max(0, i - 6)).Take(7).Select(w => w.Kg).ToList();
            result.Add(new WeightPointDto(points[i].MeasuredAt, points[i].Kg, window.Average()));
        }
        return new WeightStatsDto(result);
    }

    /// <summary>Progress over the current week or month.</summary>
    [HttpGet("progress")]
    public async Task<ProgressDto> Progress([FromQuery] string period = "week")
    {
        var now = DateTime.UtcNow.Date;
        var start = period == "month" ? new DateTime(now.Year, now.Month, 1) : now.AddDays(-(int)now.DayOfWeek);
        var prevStart = period == "month" ? start.AddMonths(-1) : start.AddDays(-7);
        var prevEnd = start;

        var entries = await _db.DiaryEntries.Include(e => e.Items)
            .Where(e => e.UserId == Uid && e.DeletedAt == null && e.EatenAt >= prevStart && e.EatenAt < now.AddDays(1)).ToListAsync();
        var acts = await _db.ActivityEntries.Where(a => a.UserId == Uid && a.StartedAt >= prevStart).ToListAsync();
        var weights = await _db.WeightEntries.Where(w => w.UserId == Uid).OrderBy(w => w.MeasuredAt).ToListAsync();

        double AvgKcal(DateTime from, DateTime to) =>
            entries.Where(e => e.EatenAt >= from && e.EatenAt < to).SelectMany(e => e.Items).Sum(i => i.Kcal)
            / Math.Max(1, (to - from).TotalDays);
        double AvgOut(DateTime from, DateTime to) =>
            acts.Where(a => a.StartedAt >= from && a.StartedAt < to).Sum(a => a.KcalBurned) / Math.Max(1, (to - from).TotalDays);

        var wStart = weights.Where(w => w.MeasuredAt < start).LastOrDefault()?.Kg ?? weights.FirstOrDefault()?.Kg ?? 0;
        var wEnd = weights.LastOrDefault()?.Kg ?? 0;
        var curItems = entries.Where(e => e.EatenAt >= start).SelectMany(e => e.Items).ToList();
        var days = Math.Max(1, (now.AddDays(1) - start).TotalDays);
        return new ProgressDto(
            period, AvgKcal(start, now.AddDays(1)), AvgOut(start, now.AddDays(1)),
            AvgKcal(start, now.AddDays(1)) - AvgOut(start, now.AddDays(1)),
            wStart, wEnd, wEnd - wStart,
            curItems.Sum(i => i.ProteinG) / days, curItems.Sum(i => i.CarbsG) / days, curItems.Sum(i => i.FatG) / days);
    }
}
