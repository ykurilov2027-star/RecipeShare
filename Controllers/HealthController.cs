using Microsoft.AspNetCore.Mvc;

namespace RecipeShare.Controllers;

[ApiController]
[Route("api/[controller]")]
public class HealthController : ControllerBase
{
    [HttpGet]
    public IActionResult Get()
    {
        return Ok(new
        {
            status = "RecipeShare API is running",
            version = "1.0"
        });
    }
}
