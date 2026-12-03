namespace RecipeShare.Application.DTOs;

/// <summary>Authenticated user claims extracted from the current token or session.</summary>
/// <param name="Id">User identifier claim (<c>sub</c>).</param>
/// <param name="Email">User email claim.</param>
/// <param name="Roles">Assigned role claims.</param>
public sealed record CurrentUserDto(string Id, string Email, string[] Roles);
