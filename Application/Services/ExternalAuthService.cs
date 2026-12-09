using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;
using RecipeShare.Application.Options;
using RecipeShare.Domain.Exceptions;
using RecipeShare.Models;

namespace RecipeShare.Application.Services;

public sealed class ExternalAuthService(
    IOptions<OAuthOptions> options,
    IOAuthProviderClient providerClient,
    IUserRepository userRepository,
    AuthService authService,
    IMemoryCache cache)
{
    private const string ExternalAuthPasswordMarker = "!EXTERNAL_AUTH_ONLY!";
    private static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(5);

    private sealed record PendingOAuthState(
        string Provider,
        string CodeVerifier,
        string RedirectUri);

    public string BeginAuthorization(string provider, string redirectUri)
    {
        var (canonicalProvider, settings) = ResolveProvider(provider);

        var state = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        var codeVerifier = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        var codeChallenge = Base64UrlEncoder.Encode(
            SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));

        cache.Set(
            StateCacheKey(state),
            new PendingOAuthState(canonicalProvider, codeVerifier, redirectUri),
            new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = StateLifetime,
                Size = 1
            });

        var query = new Dictionary<string, string>
        {
            ["response_type"] = "code",
            ["client_id"] = settings.ClientId,
            ["redirect_uri"] = redirectUri,
            ["scope"] = string.Join(' ', settings.Scopes),
            ["state"] = state,
            ["code_challenge"] = codeChallenge,
            ["code_challenge_method"] = "S256"
        };

        var queryString = string.Join(
            '&',
            query
                .Where(pair => !string.IsNullOrEmpty(pair.Value))
                .Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"));

        var separator = settings.AuthorizationEndpoint.Contains('?', StringComparison.Ordinal) ? '&' : '?';
        return $"{settings.AuthorizationEndpoint}{separator}{queryString}";
    }

    public async Task<TokenResponse> CompleteCallbackAsync(
        string provider,
        string? code,
        string? state,
        string? error,
        string redirectUri,
        CancellationToken cancellationToken = default)
    {
        var (canonicalProvider, settings) = ResolveProvider(provider);

        if (!string.IsNullOrWhiteSpace(error) ||
            string.IsNullOrWhiteSpace(code) ||
            string.IsNullOrWhiteSpace(state))
        {
            throw new InvalidCredentialsException("External authentication failed or was denied.");
        }

        var cacheKey = StateCacheKey(state);
        if (!cache.TryGetValue(cacheKey, out PendingOAuthState? pendingState) ||
            pendingState is null)
        {
            throw new InvalidCredentialsException("Invalid or expired OAuth state.");
        }

        // Single-use state prevents authorization-code replay and login CSRF.
        cache.Remove(cacheKey);

        if (!string.Equals(pendingState.Provider, canonicalProvider, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(pendingState.RedirectUri, redirectUri, StringComparison.Ordinal))
        {
            throw new InvalidCredentialsException("Invalid or expired OAuth state.");
        }

        var profile = await providerClient.ExchangeCodeAsync(
            settings,
            code,
            redirectUri,
            pendingState.CodeVerifier,
            cancellationToken);

        if (!profile.EmailVerified || string.IsNullOrWhiteSpace(profile.Email))
        {
            throw new InvalidCredentialsException("External provider did not supply a verified email.");
        }

        var user = await ResolveOrProvisionUserAsync(canonicalProvider, profile, cancellationToken);
        return await authService.IssueTokensAsync(user, cancellationToken);
    }

    private async Task<User> ResolveOrProvisionUserAsync(
        string provider,
        OAuthUserProfile profile,
        CancellationToken cancellationToken)
    {
        var existingByExternal = await userRepository.GetByExternalLoginAsync(
            provider,
            profile.ProviderUserId,
            cancellationToken);
        if (existingByExternal is not null)
        {
            return existingByExternal;
        }

        var email = profile.Email.Trim().ToLowerInvariant();
        var normalizedEmail = email.ToUpperInvariant();
        var existingByEmail = await userRepository.GetByNormalizedEmailAsync(
            normalizedEmail,
            cancellationToken);

        if (existingByEmail is not null)
        {
            await userRepository.LinkExternalLoginAsync(
                existingByEmail.Id,
                provider,
                profile.ProviderUserId,
                cancellationToken);
            return existingByEmail;
        }

        var username = await GenerateUniqueUsernameAsync(
            profile.DisplayName,
            email,
            normalizedEmail,
            cancellationToken);

        var newUser = new User
        {
            Username = username,
            NormalizedUsername = username.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = normalizedEmail,
            DisplayName = string.IsNullOrWhiteSpace(profile.DisplayName)
                ? null
                : profile.DisplayName.Trim()[..Math.Min(profile.DisplayName.Trim().Length, 80)],
            PasswordHash = ExternalAuthPasswordMarker,
            CreatedAt = DateTimeOffset.UtcNow,
            Roles = [new UserRoleAssignment { Role = UserRole.Member }],
            ExternalLogins =
            [
                new ExternalLogin
                {
                    Provider = provider,
                    ProviderUserId = profile.ProviderUserId,
                    CreatedAt = DateTimeOffset.UtcNow
                }
            ]
        };

        await userRepository.AddAsync(newUser, cancellationToken);
        return newUser;
    }

    private async Task<string> GenerateUniqueUsernameAsync(
        string? displayName,
        string email,
        string normalizedEmail,
        CancellationToken cancellationToken)
    {
        var rawBase = !string.IsNullOrWhiteSpace(displayName)
            ? displayName.Trim()
            : email.Split('@')[0];

        var sanitized = new string(rawBase
            .Where(ch => char.IsLetterOrDigit(ch) || ch is '_' or '.' or '-')
            .Take(38)
            .ToArray());

        if (sanitized.Length < 2)
        {
            sanitized = "user";
        }

        var candidate = sanitized;
        if (!await userRepository.IdentityExistsAsync(
                candidate.ToUpperInvariant(),
                normalizedEmail,
                cancellationToken))
        {
            return candidate;
        }

        var suffix = Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();
        return $"{sanitized}_{suffix}";
    }

    private (string CanonicalName, OAuthProviderOptions Settings) ResolveProvider(string provider)
    {
        var key = provider.Trim();
        var match = options.Value.Providers.FirstOrDefault(pair =>
            string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase));

        if (string.IsNullOrEmpty(match.Key) || !match.Value.Enabled)
        {
            throw new NotFoundException($"OAuth provider '{provider}' is not enabled.");
        }

        return (match.Key, match.Value);
    }

    private static string StateCacheKey(string state) => $"oauth:state:{state}";
}
