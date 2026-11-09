namespace RecipeShare.Application.DTOs;

/// <summary>Account registration result and its confirmation background job identifier.</summary>
/// <param name="Registration">The newly created account's public information.</param>
/// <param name="JobId">Identifier used to check the confirmation job status.</param>
public sealed record CreateRegistrationResponse(RegistrationDto Registration, Guid JobId);
