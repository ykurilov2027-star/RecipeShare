namespace RecipeShare.Application.DTOs;

/// <summary>Short-lived JWT access token issued after credential verification.</summary>
/// <param name="AccessToken">Signed JWT access token.</param>
/// <param name="ExpiresIn">Token lifetime in seconds.</param>
public sealed record TokenResponse(string AccessToken, int ExpiresIn);
