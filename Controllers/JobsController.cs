using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;

namespace RecipeShare.Controllers;

/// <summary>Provides status information for background jobs.</summary>
[ApiController]
[AllowAnonymous]
[Route("jobs")]
public sealed class JobsController(IJobStatusStore jobStatusStore) : ControllerBase
{
    /// <summary>Gets the status of a background job.</summary>
    /// <param name="id">Background job identifier.</param>
    /// <response code="200">The job status was found.</response>
    /// <response code="404">No job exists with the specified identifier.</response>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(JobStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public ActionResult<JobStatusDto> GetStatus(Guid id)
    {
        var status = jobStatusStore.GetStatus(id);
        if (status is null)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Job not found",
                detail: "No background job exists with the specified identifier.");
        }

        return Ok(new JobStatusDto(id, status.Value.ToString()));
    }
}
