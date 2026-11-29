using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NutritionApi.Auth;
using NutritionApi.Data;
using NutritionApi.Data.Entities;
using NutritionApi.Dtos;

namespace NutritionApi.Controllers;

[Route("v1/meal-plans")]
public class MealPlansController : BaseApiController
{
    private readonly AppDbContext _db;
    private readonly ICurrentUser _cu;

    public MealPlansController(AppDbContext db, ICurrentUser cu) { _db = db; _cu = cu; }

    private Guid Uid => UserIdOrThrow(_cu);

    [HttpGet]
    public async Task<List<MealPlanDto>> List() =>
        await _db.MealPlans.Include(p => p.Items).Where(p => p.UserId == Uid).Select(p => ToDto(p)).ToListAsync();

    [HttpPost]
    public async Task<ActionResult<MealPlanDto>> Create([FromBody] CreateMealPlanRequest req)
    {
        var p = new MealPlan { UserId = Uid, Name = req.Name, StartDate = req.StartDate, EndDate = req.EndDate };
        _db.MealPlans.Add(p);
        await _db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), new { id = p.Id }, ToDto(p));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<MealPlanDto>> Get(Guid id)
    {
        var p = await _db.MealPlans.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id && x.UserId == Uid);
        return p == null ? NotFound() : ToDto(p);
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<MealPlanDto>> Update(Guid id, [FromBody] UpdateMealPlanRequest req)
    {
        var p = await _db.MealPlans.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id && x.UserId == Uid);
        if (p == null) return NotFound();
        if (req.Name != null) p.Name = req.Name;
        if (req.StartDate.HasValue) p.StartDate = req.StartDate.Value;
        if (req.EndDate.HasValue) p.EndDate = req.EndDate.Value;
        await _db.SaveChangesAsync();
        return Ok(ToDto(p));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var p = await _db.MealPlans.FirstOrDefaultAsync(x => x.Id == id && x.UserId == Uid);
        if (p == null) return NotFound();
        _db.MealPlans.Remove(p);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Replace all items of the plan.</summary>
    [HttpPut("{id:guid}/items")]
    public async Task<ActionResult<MealPlanDto>> SetItems(Guid id, [FromBody] List<MealPlanItemInput> items)
    {
        var p = await _db.MealPlans.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id && x.UserId == Uid);
        if (p == null) return NotFound();
        _db.MealPlanItems.RemoveRange(p.Items);
        foreach (var i in items)
            p.Items.Add(new MealPlanItem
            {
                PlanId = p.Id,
                DayDate = i.DayDate,
                MealType = Enum.Parse<MealType>(i.MealType, true),
                RecipeId = i.RecipeId,
                ProductId = i.ProductId,
                Grams = i.Grams,
                Servings = i.Servings,
            });
        await _db.SaveChangesAsync();
        return Ok(ToDto(p));
    }

    /// <summary>Generate a grocery list from the plan: aggregate by product, sum grams.</summary>
    [HttpPost("{id:guid}/grocery-list")]
    public async Task<ActionResult<GroceryListDto>> GenerateGroceryList(Guid id, [FromBody] CreateGroceryListRequest? req)
    {
        var p = await _db.MealPlans.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id && x.UserId == Uid);
        if (p == null) return NotFound();

        var products = await _db.Products.ToDictionaryAsync(x => x.Id);
        var recipes = await _db.Recipes.Include(r => r.Items).Where(r => r.UserId == Uid).ToDictionaryAsync(r => r.Id);

        var aggregated = new Dictionary<Guid, (string Name, double Grams)>();
        var custom = new List<(string Name, double Grams)>();
        foreach (var item in p.Items)
        {
            if (item.ProductId is { } pid && products.TryGetValue(pid, out var prod))
            {
                var g = item.Grams ?? 100;
                aggregated.TryGetValue(pid, out var cur);
                aggregated[pid] = (prod.Name, cur.Grams + g);
            }
            else if (item.RecipeId is { } rid && recipes.TryGetValue(rid, out var recipe))
            {
                var servings = item.Servings ?? 1;
                foreach (var ri in recipe.Items)
                {
                    if (ri.ProductId is { } rpid && products.TryGetValue(rpid, out var rp))
                    {
                        var g = ri.Grams * servings;
                        aggregated.TryGetValue(rpid, out var cur);
                        aggregated[rpid] = (rp.Name, cur.Grams + g);
                    }
                    else custom.Add(((ri.CustomName ?? "ingredient") + $" ({recipe.Name})", ri.Grams * servings));
                }
            }
        }

        var list = new GroceryList { UserId = Uid, Name = req?.Name ?? $"Groceries: {p.Name}", CreatedFromPlanId = p.Id };
        foreach (var (pid, v) in aggregated)
            list.Items.Add(new GroceryItem { ListId = list.Id, ProductId = pid, Name = v.Name, Grams = v.Grams });
        foreach (var c in custom)
            list.Items.Add(new GroceryItem { ListId = list.Id, Name = c.Name, Grams = c.Grams });
        _db.GroceryLists.Add(list);
        await _db.SaveChangesAsync();
        return Ok(ToListDto(list));
    }

    private static MealPlanDto ToDto(MealPlan p) => new(
        p.Id, p.Name, p.StartDate, p.EndDate,
        p.Items.Select(i => new MealPlanItemDto(i.Id, i.DayDate, i.MealType.ToString(), i.RecipeId, i.ProductId, i.Grams, i.Servings)).ToList(),
        p.CreatedAt);

    private static GroceryListDto ToListDto(GroceryList l) => new(
        l.Id, l.Name, l.CreatedFromPlanId,
        l.Items.Select(i => new GroceryItemDto(i.Id, i.ProductId, i.Name, i.Grams, i.Checked)).ToList(), l.CreatedAt);
}
