using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace NutritionApi.Controllers;

/// <summary>Liveness/readiness probe (anonymous).</summary>
[ApiController]
[AllowAnonymous]
public class HealthController : ControllerBase
{
    [HttpGet("/v1/health")]
    public IActionResult Get() => Ok(new { status = "ok", at = DateTime.UtcNow });

    [HttpGet("/v1/health/ready")]
    public IActionResult Ready() => Ok(new { status = "ready", at = DateTime.UtcNow });
}
