using System.Security.Cryptography;
using System.Text;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;
using RecipeShare.Domain.Exceptions;
using RecipeShare.Models;

namespace RecipeShare.Application.Services;

public sealed class AuthService(
    IUserRepository userRepository,
    IJwtTokenService jwtTokenService,
    IRefreshTokenRepository refreshTokenRepository)
{
    public const int BcryptWorkFactor = 12;
    private const int RefreshTokenLifetimeDays = 30;

    private static readonly string DummyPasswordHash =
        BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString("N"), workFactor: BcryptWorkFactor);

    public async Task<AuthUserDto> RegisterAsync(
        RegisterRequest request,
        CancellationToken cancellationToken = default)
    {
        var username = request.Username.Trim();
        var email = request.Email.Trim().ToLowerInvariant();
        var normalizedUsername = username.ToUpperInvariant();
        var normalizedEmail = email.ToUpperInvariant();

        if (await userRepository.IdentityExistsAsync(
            normalizedUsername,
            normalizedEmail,
            cancellationToken))
        {
            throw new ConflictException("An account with this email or username already exists.");
        }

        var passwordHash = BCrypt.Net.BCrypt.HashPassword(
            request.Password,
            workFactor: BcryptWorkFactor);

        var user = new User
        {
            Username = username,
            NormalizedUsername = normalizedUsername,
            Email = email,
            NormalizedEmail = normalizedEmail,
            DisplayName = NormalizeDisplayName(request.DisplayName),
            PasswordHash = passwordHash,
            CreatedAt = DateTimeOffset.UtcNow,
            Roles = [new UserRoleAssignment { Role = UserRole.Member }]
        };

        await userRepository.AddAsync(user, cancellationToken);
        return ToDto(user);
    }

    public async Task<TokenResponse> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = request.Email.Trim().ToUpperInvariant();
        var user = await userRepository.GetByNormalizedEmailAsync(
            normalizedEmail,
            cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        var hashToVerify = IsBcryptHash(user?.PasswordHash)
            ? user!.PasswordHash
            : DummyPasswordHash;

        var passwordMatches = BCrypt.Net.BCrypt.Verify(request.Password, hashToVerify);

        cancellationToken.ThrowIfCancellationRequested();

        if (user is null || !IsBcryptHash(user.PasswordHash) || !passwordMatches)
        {
            throw new InvalidCredentialsException();
        }

        return await IssueTokensAsync(user, cancellationToken);
    }

    public async Task<TokenResponse> IssueTokensAsync(
        User user,
        CancellationToken cancellationToken = default)
    {
        var (rawToken, storedToken) = CreateRefreshToken(user.Id);
        var response = CreateTokenResponse(user, rawToken);
        await refreshTokenRepository.AddAsync(storedToken, cancellationToken);
        return response;
    }

    public async Task<TokenResponse> RefreshAsync(
        RefreshTokenRequest request,
        CancellationToken cancellationToken = default)
    {
        var storedToken = await refreshTokenRepository.GetByHashAsync(
            HashToken(request.RefreshToken),
            cancellationToken);
        var now = DateTimeOffset.UtcNow;

        if (storedToken is null || storedToken.IsRevoked || storedToken.ExpiresAt <= now)
        {
            throw new InvalidRefreshTokenException();
        }

        var (rawToken, replacement) = CreateRefreshToken(storedToken.UserId);
        var response = CreateTokenResponse(storedToken.User, rawToken);
        storedToken.IsRevoked = true;
        await refreshTokenRepository.AddAsync(replacement, cancellationToken);
        return response;
    }

    public Task LogoutAsync(
        int userId,
        RefreshTokenRequest request,
        CancellationToken cancellationToken = default) =>
        refreshTokenRepository.RevokeAsync(
            HashToken(request.RefreshToken),
            userId,
            cancellationToken);

    internal static bool IsBcryptHash(string? hash) =>
        !string.IsNullOrEmpty(hash) &&
        hash.StartsWith("$2", StringComparison.Ordinal);

    internal static string HashToken(string rawToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));

    private TokenResponse CreateTokenResponse(User user, string refreshToken)
    {
        var access = jwtTokenService.GenerateAccessToken(user);
        return new TokenResponse(access.AccessToken, refreshToken, access.ExpiresIn);
    }

    private static (string RawToken, RefreshToken StoredToken) CreateRefreshToken(int userId)
    {
        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var now = DateTimeOffset.UtcNow;
        return (rawToken, new RefreshToken
        {
            TokenHash = HashToken(rawToken),
            UserId = userId,
            CreatedAt = now,
            ExpiresAt = now.AddDays(RefreshTokenLifetimeDays)
        });
    }

    private static string? NormalizeDisplayName(string? displayName) =>
        string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim();

    private static AuthUserDto ToDto(User user) =>
        new(
            user.Id,
            user.Username,
            user.Email,
            user.DisplayName ?? user.Username,
            user.Roles
                .Select(assignment => assignment.Role.ToString())
                .OrderBy(role => role, StringComparer.Ordinal)
                .ToArray());
}
