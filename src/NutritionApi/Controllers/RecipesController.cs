using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NutritionApi.Auth;
using NutritionApi.Data;
using NutritionApi.Data.Entities;
using NutritionApi.Dtos;
using NutritionApi.Services;

namespace NutritionApi.Controllers;

[Route("v1/recipes")]
public class RecipesController : BaseApiController
{
    private readonly AppDbContext _db;
    private readonly ICurrentUser _cu;
    private readonly IAuditService _audit;

    public RecipesController(AppDbContext db, ICurrentUser cu, IAuditService audit)
    { _db = db; _cu = cu; _audit = audit; }

    private Guid Uid => UserIdOrThrow(_cu);

    [HttpGet]
    public async Task<List<RecipeDto>> List() =>
        await _db.Recipes.Include(r => r.Items).Where(r => r.UserId == Uid)
            .Select(r => ToDto(r)).ToListAsync();

    [HttpPost]
    public async Task<ActionResult<RecipeDto>> Create([FromBody] CreateRecipeRequest req)
    {
        var r = new Recipe { UserId = Uid, Name = req.Name, Servings = req.Servings, Instructions = req.Instructions, ImageUrl = req.ImageUrl };
        _db.Recipes.Add(r);
        await _db.SaveChangesAsync();
        await _audit.LogAsync(Uid, "recipe.create", "Recipe", r.Id.ToString());
        return CreatedAtAction(nameof(Get), new { id = r.Id }, ToDto(r));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<RecipeDto>> Get(Guid id)
    {
        var r = await _db.Recipes.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id && x.UserId == Uid);
        return r == null ? NotFound() : ToDto(r);
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<RecipeDto>> Update(Guid id, [FromBody] UpdateRecipeRequest req)
    {
        var r = await _db.Recipes.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id && x.UserId == Uid);
        if (r == null) return NotFound();
        if (req.Name != null) r.Name = req.Name;
        if (req.Servings.HasValue) r.Servings = req.Servings.Value;
        if (req.Instructions != null) r.Instructions = req.Instructions;
        if (req.ImageUrl != null) r.ImageUrl = req.ImageUrl;
        await RecomputeAsync(r);
        await _db.SaveChangesAsync();
        return Ok(ToDto(r));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var r = await _db.Recipes.FirstOrDefaultAsync(x => x.Id == id && x.UserId == Uid);
        if (r == null) return NotFound();
        _db.Recipes.Remove(r);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("{id:guid}/items")]
    public async Task<ActionResult<RecipeDto>> AddItem(Guid id, [FromBody] AddRecipeItemRequest req)
    {
        var r = await _db.Recipes.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id && x.UserId == Uid);
        if (r == null) return NotFound();
        r.Items.Add(new RecipeItem { RecipeId = r.Id, ProductId = req.ProductId, CustomName = req.CustomName, Grams = req.Grams });
        await RecomputeAsync(r);
        await _db.SaveChangesAsync();
        return Ok(ToDto(r));
    }

    /// <summary>Log a serving of the recipe to the diary with a macro snapshot.</summary>
    [HttpPost("{id:guid}/log")]
    public async Task<ActionResult<DiaryEntryDto>> Log(Guid id, [FromBody] LogRecipeRequest req)
    {
        var r = await _db.Recipes.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id && x.UserId == Uid);
        if (r == null) return NotFound();

        var existing = await _db.DiaryEntries.Include(e => e.Items)
            .FirstOrDefaultAsync(e => e.UserId == Uid && e.ClientId == req.ClientId && e.DeletedAt == null);
        if (existing != null) return Ok(DiaryEntryDto.From(existing));

        var products = await _db.Products.ToDictionaryAsync(p => p.Id);
        var entry = new DiaryEntry
        {
            UserId = Uid,
            EatenAt = req.EatenAt.ToUniversalTime(),
            MealType = Enum.Parse<MealType>(req.MealType, true),
            ClientId = req.ClientId,
            Note = $"Recipe: {r.Name} x {req.Servings}",
        };
        foreach (var item in r.Items)
        {
            var grams = item.Grams * req.Servings;
            Nutrients? per100 = item.ProductId is { } pid && products.TryGetValue(pid, out var p) ? p.Nutrients : null;
            var m = MacroCalculator.ForItem(grams, per100);
            entry.Items.Add(new DiaryItem
            {
                EntryId = entry.Id,
                RecipeId = r.Id,
                ProductId = item.ProductId,
                CustomName = item.CustomName ?? products.GetValueOrDefault(item.ProductId ?? Guid.Empty)?.Name,
                Grams = grams,
                Kcal = m.Kcal,
                ProteinG = m.ProteinG,
                CarbsG = m.CarbsG,
                FatG = m.FatG,
                FiberG = m.FiberG,
                SugarG = m.SugarG,
                SaltG = m.SaltG,
            });
        }
        _db.DiaryEntries.Add(entry);
        await _db.SaveChangesAsync();
        return Ok(DiaryEntryDto.From(entry));
    }

    private async Task RecomputeAsync(Recipe r)
    {
        var products = await _db.Products.Where(p => r.Items.Select(i => i.ProductId).Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        var (total, per) = MacroCalculator.ComputeRecipe(
            r.Items.Select(i => (i.Grams, i.ProductId is { } pid && products.TryGetValue(pid, out var p) ? p.Nutrients : null)),
            r.Servings);
        r.Total = total;
        r.PerServing = per;
    }

    private static RecipeDto ToDto(Recipe r) => new(
        r.Id, r.Name, r.Servings, r.Instructions, r.ImageUrl, r.Total, r.PerServing,
        r.Items.Select(i => new RecipeItemDto(i.Id, i.ProductId, i.CustomName, i.Grams)).ToList(), r.CreatedAt);
}
