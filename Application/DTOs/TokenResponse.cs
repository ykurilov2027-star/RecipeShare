namespace RecipeShare.Application.DTOs;

/// <summary>Pair of short-lived JWT access token and single-use opaque refresh token.</summary>
/// <param name="AccessToken">Signed JWT access token.</param>
/// <param name="RefreshToken">Opaque single-use refresh token.</param>
/// <param name="ExpiresIn">Access token lifetime in seconds.</param>
public sealed record TokenResponse(string AccessToken, string RefreshToken, int ExpiresIn);
