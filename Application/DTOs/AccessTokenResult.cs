namespace RecipeShare.Application.DTOs;

/// <summary>Internal JWT access token result produced by the token service.</summary>
/// <param name="AccessToken">Signed JWT access token.</param>
/// <param name="ExpiresIn">Token lifetime in seconds.</param>
public sealed record AccessTokenResult(string AccessToken, int ExpiresIn);
