namespace RecipeShare.Application.DTOs;

/// <summary>Reports the API health and version.</summary>
/// <param name="Status">Current API status.</param>
/// <param name="Version">API version.</param>
public sealed record HealthDto(string Status, string Version);