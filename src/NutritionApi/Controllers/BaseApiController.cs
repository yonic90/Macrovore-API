using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NutritionApi.Auth;

namespace NutritionApi.Controllers;

[ApiController]
[Route("v1")]
[Authorize]
[Produces("application/json")]
public abstract class BaseApiController : ControllerBase
{
    protected Guid UserIdOrThrow(ICurrentUser cu) =>
        cu.UserId ?? throw new UnauthorizedAccessException("Authenticated user required");
}
