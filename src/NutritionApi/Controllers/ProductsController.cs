using Hangfire;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NutritionApi.Auth;
using NutritionApi.Configuration;
using NutritionApi.Data;
using NutritionApi.Data.Entities;
using NutritionApi.Dtos;
using NutritionApi.Jobs;
using NutritionApi.Pagination;
using NutritionApi.Services;

namespace NutritionApi.Controllers;

public class ProductsController : BaseApiController
{
    private readonly AppDbContext _db;
    private readonly ICurrentUser _cu;
    private readonly IFoodLookupService _lookup;
    private readonly OpenFoodFactsClient _off;
    private readonly IS3StorageService _s3;
    private readonly S3Options _s3opt;
    private readonly IBackgroundJobClient _jobs;
    private readonly IAuditService _audit;

    public ProductsController(AppDbContext db, ICurrentUser cu, IFoodLookupService lookup, OpenFoodFactsClient off, IS3StorageService s3,
        IOptions<AppOptions> options, IBackgroundJobClient jobs, IAuditService audit)
    {
        _db = db; _cu = cu; _lookup = lookup; _off = off; _s3 = s3; _s3opt = options.Value.S3; _jobs = jobs; _audit = audit;
    }

    private Guid Uid => UserIdOrThrow(_cu);

    /// <summary>Lookup chain: local DB -> Open Food Facts v3 -> USDA FDC. 404 when nothing found.</summary>
    [HttpGet("products")]
    [AllowAnonymous]
    public async Task<IActionResult> GetByBarcode([FromQuery] string? barcode, [FromQuery] string? q, [FromQuery] string? cursor, [FromQuery] int limit = 20)
    {
        limit = Math.Clamp(limit, 1, 100);
        if (!string.IsNullOrWhiteSpace(barcode))
        {
            var found = await _lookup.FindByBarcodeAsync(barcode, UidOrNull(), HttpContext.RequestAborted);
            if (found == null) return NotFound(new { error = "No product found for barcode", barcode });
            return Ok(ProductDto.From(found.Product, found.MatchedFrom));
        }
        if (!string.IsNullOrWhiteSpace(q))
        {
            var results = await _lookup.SearchAsync(q, UidOrNull(), limit, HttpContext.RequestAborted);
            return Ok(new SearchProductsResponse(results.Select(r => ProductDto.From(r.Product, r.MatchedFrom)).ToList()));
        }
        // list own products, cursor paginated by name
        var query = _db.Products.Where(p => p.CreatedBy == Uid).OrderByDescending(p => p.Name).ThenByDescending(p => p.Id);
        var all = await query.ToListAsync();
        var page = CursorPaging.Page(all, cursor, limit, p => p.Name, p => p.Id, k => k);
        return Ok(new { items = page.Items.Select(p => ProductDto.From(p)).ToList(), nextCursor = page.NextCursor, hasMore = page.HasMore });
    }

    /// <summary>
    /// Live Open Food Facts v3 search (not persisted). Data © Open Food Facts contributors, ODbL.
    /// </summary>
    [HttpGet("products/off-search")]
    [AllowAnonymous]
    public async Task<IActionResult> OffSearch([FromQuery] string q, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        if (string.IsNullOrWhiteSpace(q)) return BadRequest(new { error = "q is required" });
        var result = await _off.SearchAsync(q, page, pageSize, HttpContext.RequestAborted);
        return Ok(new
        {
            source = "openfoodfacts",
            count = result.Count,
            page = result.Page,
            pageCount = result.PageCount,
            items = result.Products.Select(p => ProductDto.From(OpenFoodFactsClient.ToProduct(p), "openfoodfacts")).ToList(),
        });
    }

    [HttpPost("products")]
    public async Task<ActionResult<ProductDto>> Create([FromBody] CreateProductRequest req)
    {
        if (!string.IsNullOrEmpty(req.Barcode) && await _db.Products.AnyAsync(p => p.Barcode == req.Barcode))
            return Conflict(new { error = "Barcode already exists" });
        var p = new Product
        {
            Barcode = req.Barcode,
            Name = req.Name,
            Brand = req.Brand,
            ImageUrl = req.ImageUrl,
            Nutrients = new Nutrients
            {
                Per = req.Nutrients.Per,
                Unit = req.Nutrients.Unit,
                Kcal = req.Nutrients.Kcal,
                ProteinG = req.Nutrients.ProteinG,
                CarbsG = req.Nutrients.CarbsG,
                FatG = req.Nutrients.FatG,
                FiberG = req.Nutrients.FiberG,
                SugarG = req.Nutrients.SugarG,
                SaturatedFatG = req.Nutrients.SaturatedFatG,
                SaltG = req.Nutrients.SaltG,
            },
            Source = ProductSource.User,
            CreatedBy = Uid,
        };
        _db.Products.Add(p);
        await _db.SaveChangesAsync();
        await _audit.LogAsync(Uid, "product.create", "Product", p.Id.ToString());
        return CreatedAtAction(nameof(GetById), new { id = p.Id }, ProductDto.From(p));
    }

    [HttpGet("products/{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<ProductDto>> GetById(Guid id)
    {
        var p = await _db.Products.FirstOrDefaultAsync(x => x.Id == id);
        return p == null ? NotFound() : Ok(ProductDto.From(p));
    }

    [HttpPut("products/{id:guid}")]
    public async Task<ActionResult<ProductDto>> Update(Guid id, [FromBody] UpdateProductRequest req)
    {
        var p = await _db.Products.FirstOrDefaultAsync(x => x.Id == id && (x.CreatedBy == Uid || x.Source != ProductSource.User));
        if (p == null) return NotFound();
        if (req.Name != null) p.Name = req.Name;
        if (req.Brand != null) p.Brand = req.Brand;
        if (req.ImageUrl != null) p.ImageUrl = req.ImageUrl;
        if (req.Verified.HasValue && p.CreatedBy == Uid) p.Verified = req.Verified.Value;
        if (req.Nutrients != null)
            p.Nutrients = new Nutrients
            {
                Per = req.Nutrients.Per,
                Unit = req.Nutrients.Unit,
                Kcal = req.Nutrients.Kcal,
                ProteinG = req.Nutrients.ProteinG,
                CarbsG = req.Nutrients.CarbsG,
                FatG = req.Nutrients.FatG,
                FiberG = req.Nutrients.FiberG,
                SugarG = req.Nutrients.SugarG,
                SaturatedFatG = req.Nutrients.SaturatedFatG,
                SaltG = req.Nutrients.SaltG,
            };
        await _db.SaveChangesAsync();
        await _audit.LogAsync(Uid, "product.update", "Product", p.Id.ToString());
        return Ok(ProductDto.From(p));
    }

    /// <summary>Presigned S3 upload for a product photo; creates ProductPhoto + enqueues label OCR AiJob.</summary>
    [HttpPost("products/{id:guid}/photos")]
    public async Task<ActionResult<PresignResponse>> AddPhoto(Guid id, [FromBody] PresignRequest req)
    {
        var product = await _db.Products.FirstOrDefaultAsync(x => x.Id == id);
        if (product == null) return NotFound();
        ValidateUpload(req);
        var key = $"users/{Uid}/products/{id}/{Guid.NewGuid()}{Ext(req.ContentType)}";
        var presigned = await _s3.CreatePresignedPutAsync(key, req.ContentType, _s3opt.MaxUploadBytes, TimeSpan.FromMinutes(_s3opt.PresignPutMinutes));
        var photo = new ProductPhoto { ProductId = id, UserId = Uid, S3Key = key, OcrStatus = OcrStatus.Pending };
        _db.ProductPhotos.Add(photo);

        var aiJob = new AiJob
        {
            UserId = Uid,
            Type = AiJobType.Label,
            Status = AiJobStatus.Queued,
            Input = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string> { ["s3Key"] = key, ["photoId"] = photo.Id.ToString() }),
        };
        _db.AiJobs.Add(aiJob);
        await _db.SaveChangesAsync();
        _jobs.Enqueue<AiJobRunner>(x => x.ProcessLabelOcrAsync(aiJob.Id, CancellationToken.None));
        return Ok(new PresignResponse(presigned.Url, presigned.S3Key, presigned.ExpiresAt, presigned.Headers));
    }

    private void ValidateUpload(PresignRequest req)
    {
        if (req.SizeBytes > _s3opt.MaxUploadBytes) throw new ArgumentException($"File too large (max {_s3opt.MaxUploadBytes} bytes)");
        if (!_s3opt.AllowedContentTypes.Contains(req.ContentType)) throw new ArgumentException($"Content-Type {req.ContentType} not allowed");
    }

    private static string Ext(string ct) => ct switch
    {
        "image/jpeg" => ".jpg",
        "image/png" => ".png",
        "image/webp" => ".webp",
        "audio/mpeg" => ".mp3",
        "audio/wav" => ".wav",
        "audio/ogg" => ".ogg",
        "audio/mp4" => ".m4a",
        _ => "",
    };

    private Guid? UidOrNull() => _cu.UserId;
}
