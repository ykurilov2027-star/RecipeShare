namespace RecipeShare.Application.DTOs;

public sealed record OAuthUserProfile(
    string ProviderUserId,
    string Email,
    bool EmailVerified,
    string? DisplayName);
