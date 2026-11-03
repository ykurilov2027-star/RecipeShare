namespace RecipeShare.Application.DTOs;

/// <summary>Public account information returned by authentication endpoints.</summary>
/// <param name="Id">Account identifier.</param>
/// <param name="Username">Public username.</param>
/// <param name="Email">Account email address.</param>
public sealed record UserDto(int Id, string Username, string Email);