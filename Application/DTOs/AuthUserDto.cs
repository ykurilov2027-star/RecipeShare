namespace RecipeShare.Application.DTOs;

/// <summary>Safe account profile returned by authentication endpoints without secrets or hashes.</summary>
/// <param name="Id">Account identifier.</param>
/// <param name="Username">Unique account username.</param>
/// <param name="Email">Normalized account email address.</param>
/// <param name="DisplayName">Public display name (falls back to username when omitted).</param>
/// <param name="Roles">Assigned role names.</param>
public sealed record AuthUserDto(
    int Id,
    string Username,
    string Email,
    string DisplayName,
    IReadOnlyList<string> Roles);
