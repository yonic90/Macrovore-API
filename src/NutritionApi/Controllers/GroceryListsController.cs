using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NutritionApi.Auth;
using NutritionApi.Data;
using NutritionApi.Data.Entities;
using NutritionApi.Dtos;

namespace NutritionApi.Controllers;

[Route("v1")]
public class GroceryListsController : BaseApiController
{
    private readonly AppDbContext _db;
    private readonly ICurrentUser _cu;
    public GroceryListsController(AppDbContext db, ICurrentUser cu) { _db = db; _cu = cu; }

    private Guid Uid => UserIdOrThrow(_cu);

    [HttpGet("grocery-lists")]
    public async Task<List<GroceryListDto>> List() =>
        await _db.GroceryLists.Include(l => l.Items).Where(l => l.UserId == Uid).Select(l => ToDto(l)).ToListAsync();

    [HttpPost("grocery-lists")]
    public async Task<ActionResult<GroceryListDto>> Create([FromBody] CreateGroceryListRequest req)
    {
        var l = new GroceryList { UserId = Uid, Name = req.Name };
        _db.GroceryLists.Add(l);
        await _db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), new { id = l.Id }, ToDto(l));
    }

    [HttpGet("grocery-lists/{id:guid}")]
    public async Task<ActionResult<GroceryListDto>> Get(Guid id)
    {
        var l = await _db.GroceryLists.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id && x.UserId == Uid);
        return l == null ? NotFound() : ToDto(l);
    }

    [HttpPut("grocery-lists/{id:guid}")]
    public async Task<ActionResult<GroceryListDto>> Update(Guid id, [FromBody] UpdateGroceryListRequest req)
    {
        var l = await _db.GroceryLists.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id && x.UserId == Uid);
        if (l == null) return NotFound();
        if (req.Name != null) l.Name = req.Name;
        await _db.SaveChangesAsync();
        return Ok(ToDto(l));
    }

    [HttpDelete("grocery-lists/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var l = await _db.GroceryLists.FirstOrDefaultAsync(x => x.Id == id && x.UserId == Uid);
        if (l == null) return NotFound();
        _db.GroceryLists.Remove(l);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("grocery-lists/{id:guid}/items")]
    public async Task<ActionResult<GroceryListDto>> AddItem(Guid id, [FromBody] AddGroceryItemRequest req)
    {
        var l = await _db.GroceryLists.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id && x.UserId == Uid);
        if (l == null) return NotFound();
        l.Items.Add(new GroceryItem { ListId = l.Id, ProductId = req.ProductId, Name = req.Name, Grams = req.Grams });
        await _db.SaveChangesAsync();
        return Ok(ToDto(l));
    }

    [HttpPatch("grocery-items/{id:guid}")]
    public async Task<ActionResult<GroceryItemDto>> PatchItem(Guid id, [FromBody] PatchGroceryItemRequest req)
    {
        var item = await _db.GroceryItems.Include(i => i.List)
            .FirstOrDefaultAsync(i => i.Id == id && i.List.UserId == Uid);
        if (item == null) return NotFound();
        if (req.Checked.HasValue) item.Checked = req.Checked.Value;
        if (req.Name != null) item.Name = req.Name;
        if (req.Grams.HasValue) item.Grams = req.Grams;
        await _db.SaveChangesAsync();
        return Ok(new GroceryItemDto(item.Id, item.ProductId, item.Name, item.Grams, item.Checked));
    }

    private static GroceryListDto ToDto(GroceryList l) => new(
        l.Id, l.Name, l.CreatedFromPlanId,
        l.Items.Select(i => new GroceryItemDto(i.Id, i.ProductId, i.Name, i.Grams, i.Checked)).ToList(), l.CreatedAt);
}
