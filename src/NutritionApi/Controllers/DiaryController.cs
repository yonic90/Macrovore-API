using System.Text.Json;
using Hangfire;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NutritionApi.Auth;
using NutritionApi.Data;
using NutritionApi.Data.Entities;
using NutritionApi.Dtos;
using NutritionApi.Jobs;
using NutritionApi.Pagination;
using NutritionApi.Services;

namespace NutritionApi.Controllers;

[Route("v1/diary")]
public class DiaryController : BaseApiController
{
    private readonly AppDbContext _db;
    private readonly ICurrentUser _cu;
    private readonly ILlmService _llm;
    private readonly IBackgroundJobClient _jobs;
    private readonly IAuditService _audit;

    public DiaryController(AppDbContext db, ICurrentUser cu, ILlmService llm, IBackgroundJobClient jobs, IAuditService audit)
    { _db = db; _cu = cu; _llm = llm; _jobs = jobs; _audit = audit; }

    private Guid Uid => UserIdOrThrow(_cu);

    /// <summary>List diary entries for a date (UTC), cursor-paginated by EatenAt desc.</summary>
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] DateTime? date, [FromQuery] string? cursor, [FromQuery] int limit = 50)
    {
        limit = Math.Clamp(limit, 1, 200);
        var day = (date ?? DateTime.UtcNow).Date;
        var query = _db.DiaryEntries.Include(e => e.Items)
            .Where(e => e.UserId == Uid && e.DeletedAt == null && e.EatenAt >= day && e.EatenAt < day.AddDays(1))
            .OrderByDescending(e => e.EatenAt).ThenByDescending(e => e.Id);
        var all = await query.ToListAsync();
        var page = CursorPaging.Page(all, cursor, limit, e => e.EatenAt, e => e.Id, k => k.ToString("O"));
        return Ok(new CursorPage<DiaryEntryDto>
        {
            Items = page.Items.Select(DiaryEntryDto.From).ToList(),
            NextCursor = page.NextCursor,
            HasMore = page.HasMore,
        });
    }

    [HttpPost("entries")]
    public async Task<ActionResult<DiaryEntryDto>> CreateEntry([FromBody] CreateDiaryEntryRequest req)
    {
        // idempotent by (UserId, ClientId)
        var existing = await _db.DiaryEntries.Include(e => e.Items)
            .FirstOrDefaultAsync(e => e.UserId == Uid && e.ClientId == req.ClientId && e.DeletedAt == null);
        if (existing != null) return Ok(DiaryEntryDto.From(existing));

        var entry = new DiaryEntry
        {
            UserId = Uid,
            EatenAt = req.EatenAt.ToUniversalTime(),
            MealType = Enum.Parse<MealType>(req.MealType, true),
            Note = req.Note,
            ClientId = req.ClientId,
        };
        foreach (var i in req.Items)
            entry.Items.Add(await BuildItemAsync(entry.Id, i));
        _db.DiaryEntries.Add(entry);
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            var dupe = await _db.DiaryEntries.Include(e => e.Items)
                .FirstAsync(e => e.UserId == Uid && e.ClientId == req.ClientId);
            return Ok(DiaryEntryDto.From(dupe));
        }
        await _audit.LogAsync(Uid, "diary.create", "DiaryEntry", entry.Id.ToString());
        return CreatedAtAction(nameof(Get), DiaryEntryDto.From(entry));
    }

    [HttpPut("entries/{id:guid}")]
    public async Task<ActionResult<DiaryEntryDto>> UpdateEntry(Guid id, [FromBody] UpdateDiaryEntryRequest req)
    {
        var entry = await _db.DiaryEntries.Include(e => e.Items)
            .FirstOrDefaultAsync(e => e.Id == id && e.UserId == Uid && e.DeletedAt == null);
        if (entry == null) return NotFound();
        if (req.EatenAt.HasValue) entry.EatenAt = req.EatenAt.Value.ToUniversalTime();
        if (req.MealType != null) entry.MealType = Enum.Parse<MealType>(req.MealType, true);
        if (req.Note != null) entry.Note = req.Note;
        if (req.Items != null)
        {
            _db.DiaryItems.RemoveRange(entry.Items);
            foreach (var i in req.Items)
                entry.Items.Add(await BuildItemAsync(entry.Id, i));
        }
        await _db.SaveChangesAsync();
        return Ok(DiaryEntryDto.From(entry));
    }

    [HttpDelete("entries/{id:guid}")]
    public async Task<IActionResult> DeleteEntry(Guid id)
    {
        var entry = await _db.DiaryEntries.FirstOrDefaultAsync(e => e.Id == id && e.UserId == Uid && e.DeletedAt == null);
        if (entry == null) return NotFound();
        entry.DeletedAt = DateTime.UtcNow; // soft delete
        await _db.SaveChangesAsync();
        await _audit.LogAsync(Uid, "diary.delete", "DiaryEntry", id.ToString());
        return NoContent();
    }

    /// <summary>Parse free text / audio transcript via LLM -> proposed items for client confirmation.</summary>
    [HttpPost("parse")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("parse")]
    public async Task<ParseResponse> Parse([FromBody] ParseRequest req)
    {
        var text = req.Text ?? $"[audio] {req.AudioUrl}";
        var job = new AiJob
        {
            UserId = Uid,
            Type = string.IsNullOrEmpty(req.Text) ? AiJobType.Voice : AiJobType.Text,
            Status = AiJobStatus.Queued,
            Input = JsonSerializer.Serialize(new Dictionary<string, string> { ["text"] = text }),
        };
        _db.AiJobs.Add(job);
        await _db.SaveChangesAsync();
        _jobs.Enqueue<AiJobRunner>(x => x.ProcessTextParseAsync(job.Id, CancellationToken.None));
        // process inline so clients get proposals immediately (job also queued for durability)
        var items = await _llm.ParseAsync(text, Uid, HttpContext.RequestAborted);
        job.Status = AiJobStatus.Done;
        job.Result = JsonSerializer.Serialize(new { items });
        job.CompletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return new ParseResponse(job.Id, items.Select(i => new ParsedItemDto(i.Name, i.Grams, i.ProductId, i.Kcal, i.ProteinG, i.CarbsG, i.FatG)).ToList());
    }

    /// <summary>Confirm parsed items and log them to the diary in one call.</summary>
    [HttpPost("entries/confirm")]
    public async Task<ActionResult<DiaryEntryDto>> ConfirmParse([FromBody] ConfirmParseRequest req)
    {
        var job = await _db.AiJobs.FirstOrDefaultAsync(j => j.Id == req.JobId && j.UserId == Uid);
        if (job == null) return NotFound(new { error = "AiJob not found" });
        var entry = new DiaryEntry
        {
            UserId = Uid,
            EatenAt = req.EatenAt.ToUniversalTime(),
            MealType = Enum.Parse<MealType>(req.MealType, true),
            ClientId = req.ClientId,
        };
        foreach (var i in req.Items)
        {
            entry.Items.Add(new DiaryItem
            {
                EntryId = entry.Id,
                ProductId = i.ProductId,
                CustomName = i.CustomName,
                Grams = i.Grams,
                Kcal = i.Kcal,
                ProteinG = i.ProteinG,
                CarbsG = i.CarbsG,
                FatG = i.FatG,
                FiberG = i.FiberG,
                SugarG = i.SugarG,
                SaltG = i.SaltG,
            });
        }
        _db.DiaryEntries.Add(entry);
        await _db.SaveChangesAsync();
        return Ok(DiaryEntryDto.From(entry));
    }

    /// <summary>Bot-friendly: parse + log in one call.</summary>
    [HttpPost("entries/quick-add")]
    public async Task<ActionResult<QuickAddResponse>> QuickAdd([FromBody] QuickAddRequest req)
    {
        var existing = await _db.DiaryEntries.Include(e => e.Items)
            .FirstOrDefaultAsync(e => e.UserId == Uid && e.ClientId == req.ClientId && e.DeletedAt == null);
        if (existing != null) return Ok(new QuickAddResponse(existing.Id, existing.Items.Select(i => new DiaryItemDto(i.Id, i.ProductId, i.RecipeId, i.CustomName, i.Grams, i.Kcal, i.ProteinG, i.CarbsG, i.FatG, i.FiberG, i.SugarG, i.SaltG)).ToList()));

        var text = req.Text ?? $"[audio] {req.AudioUrl}";
        var parsed = await _llm.ParseAsync(text, Uid, HttpContext.RequestAborted);
        var entry = new DiaryEntry
        {
            UserId = Uid,
            EatenAt = (req.EatenAt ?? DateTime.UtcNow).ToUniversalTime(),
            MealType = Enum.Parse<MealType>(req.MealType, true),
            ClientId = req.ClientId,
        };
        foreach (var p in parsed)
        {
            entry.Items.Add(new DiaryItem
            {
                EntryId = entry.Id,
                ProductId = p.ProductId,
                CustomName = p.Name,
                Grams = p.Grams,
                Kcal = p.Kcal,
                ProteinG = p.ProteinG,
                CarbsG = p.CarbsG,
                FatG = p.FatG,
                FiberG = p.FiberG,
                SugarG = p.SugarG,
                SaltG = p.SaltG,
            });
        }
        _db.DiaryEntries.Add(entry);
        await _db.SaveChangesAsync();
        return Ok(new QuickAddResponse(entry.Id, entry.Items.Select(i => new DiaryItemDto(i.Id, i.ProductId, i.RecipeId, i.CustomName, i.Grams, i.Kcal, i.ProteinG, i.CarbsG, i.FatG, i.FiberG, i.SugarG, i.SaltG)).ToList()));
    }

    private async Task<DiaryItem> BuildItemAsync(Guid entryId, DiaryItemInput i)
    {
        Nutrients? per100 = null;
        if (i.ProductId is { } pid)
        {
            var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == pid)
                          ?? throw new ArgumentException($"Product {pid} not found");
            per100 = product.Nutrients;
        }
        else if (i.RecipeId is { } rid)
        {
            var recipe = await _db.Recipes.FirstOrDefaultAsync(r => r.Id == rid && r.UserId == Uid)
                         ?? throw new ArgumentException($"Recipe {rid} not found");
            per100 = recipe.PerServing is null ? null : JsonSerializer.Deserialize<Nutrients>(recipe.PerServing);
        }
        var m = MacroCalculator.ForItem(i.Grams, per100);
        return new DiaryItem
        {
            EntryId = entryId,
            ProductId = i.ProductId,
            RecipeId = i.RecipeId,
            CustomName = i.CustomName,
            Grams = i.Grams,
            Kcal = m.Kcal,
            ProteinG = m.ProteinG,
            CarbsG = m.CarbsG,
            FatG = m.FatG,
            FiberG = m.FiberG,
            SugarG = m.SugarG,
            SaltG = m.SaltG,
        };
    }
}
