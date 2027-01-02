using Microsoft.AspNetCore.Mvc;

namespace TaskFlow.Api.Controllers;

[ApiController]
[Route("api/tenants")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
public sealed class TenantsController : ControllerBase
{
    [HttpGet("current/status")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public IActionResult GetCurrentStatus() => NoContent();
}
