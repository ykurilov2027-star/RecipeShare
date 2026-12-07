using System.ComponentModel.DataAnnotations;
using RecipeShare.Application.Validation;

namespace RecipeShare.Application.DTOs;

/// <summary>Request payload carrying an opaque refresh token for rotation or logout.</summary>
public sealed class RefreshTokenRequest
{
    /// <summary>Opaque refresh token issued during login or a prior refresh.</summary>
    [Required, NotWhiteSpace, MaxLength(256)]
    public string RefreshToken { get; init; } = string.Empty;
}
