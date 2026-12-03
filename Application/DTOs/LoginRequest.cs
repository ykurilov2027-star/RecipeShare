using System.ComponentModel.DataAnnotations;
using RecipeShare.Application.Validation;

namespace RecipeShare.Application.DTOs;

/// <summary>Credentials used to verify an existing account.</summary>
public sealed class LoginRequest
{
    /// <summary>Account email address.</summary>
    [Required, EmailAddress, MaxLength(320)]
    public string Email { get; init; } = string.Empty;

    /// <summary>Account password.</summary>
    [Required, Password]
    public string Password { get; init; } = string.Empty;
}
