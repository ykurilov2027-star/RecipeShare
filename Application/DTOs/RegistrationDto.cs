namespace RecipeShare.Application.DTOs;

/// <summary>Public account information returned after account registration.</summary>
/// <param name="Id">Account identifier.</param>
/// <param name="Username">Public username.</param>
/// <param name="Email">Account email address.</param>
public sealed record RegistrationDto(int Id, string Username, string Email);
