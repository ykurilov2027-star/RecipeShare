namespace RecipeShare.Application.DTOs;

/// <summary>Status of a background job.</summary>
/// <param name="JobId">Background job identifier.</param>
/// <param name="Status">Current job status.</param>
public sealed record JobStatusDto(Guid JobId, string Status);
