using System.ComponentModel.DataAnnotations;

namespace RecipeShare.Application.DTOs;

/// <summary>Credentials for signing in with a username or email.</summary>
public sealed record SignInRequest
{
    /// <summary>Account username or email address.</summary>
    [Required, MaxLength(320)]
    public required string Login { get; init; }

    /// <summary>Account password.</summary>
    [Required, MaxLength(100)]
    public required string Password { get; init; }
}