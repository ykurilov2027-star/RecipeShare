using System.ComponentModel.DataAnnotations;
using RecipeShare.Application.Validation;

namespace RecipeShare.Application.DTOs;

/// <summary>Data required to register a new account.</summary>
public sealed class RegisterRequest
{
    /// <summary>Unique public username.</summary>
    [Required, MinLength(2), MaxLength(50)]
    [RegularExpression(@"^[\p{L}\p{N}_.-]+$")]
    public string Username { get; init; } = string.Empty;

    /// <summary>Email address used for sign-in.</summary>
    [Required, EmailAddress, MaxLength(320)]
    public string Email { get; init; } = string.Empty;

    /// <summary>Password containing 8 to 72 ASCII alphanumeric characters with uppercase, lowercase, and digit.</summary>
    [Required, Password]
    public string Password { get; init; } = string.Empty;

    /// <summary>Optional public display name shown in API responses.</summary>
    [NotWhiteSpace, MaxLength(80)]
    public string? DisplayName { get; init; }
}
