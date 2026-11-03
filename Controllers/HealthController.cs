using Microsoft.AspNetCore.Mvc;
using RecipeShare.Application.DTOs;

namespace RecipeShare.Controllers;

/// <summary>Provides API health information.</summary>
[ApiController]
[Route("api/health")]
public sealed class HealthController : ControllerBase
{
    /// <summary>Gets the API health status.</summary>
    /// <response code="200">The API is running.</response>
    [HttpGet]
    [ProducesResponseType(typeof(HealthDto), StatusCodes.Status200OK)]
    public ActionResult<HealthDto> Get()
    {
        return Ok(new HealthDto("RecipeShare API is running", "1.0"));
    }
}
