using RecipeShare.Application.DTOs;
using RecipeShare.Application.Options;

namespace RecipeShare.Application.Interfaces;

public interface IOAuthProviderClient
{
    Task<OAuthUserProfile> ExchangeCodeAsync(
        OAuthProviderOptions providerSettings,
        string code,
        string redirectUri,
        string codeVerifier,
        CancellationToken cancellationToken = default);
}
