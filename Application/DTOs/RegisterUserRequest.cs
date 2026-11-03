using System.ComponentModel.DataAnnotations;

namespace RecipeShare.Application.DTOs;

/// <summary>Credentials and profile details for creating an account.</summary>
public sealed record RegisterUserRequest
{
    /// <summary>Public username.</summary>
    [Required, MinLength(2), MaxLength(50)]
    [RegularExpression(@"^[\p{L}\p{N}_.-]+$")]
    public required string Username { get; init; }

    /// <summary>Email used for sign-in.</summary>
    [Required, EmailAddress, MaxLength(320)]
    public required string Email { get; init; }

    /// <summary>Password with at least eight characters.</summary>
    [Required, MinLength(8), MaxLength(100)]
    public required string Password { get; init; }
}