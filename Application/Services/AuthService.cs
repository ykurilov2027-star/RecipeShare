using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;
using RecipeShare.Domain.Exceptions;
using RecipeShare.Models;

namespace RecipeShare.Application.Services;

public sealed class AuthService(
    IUserRepository userRepository,
    IJwtTokenService jwtTokenService)
{
    public const int BcryptWorkFactor = 12;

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

        return jwtTokenService.GenerateAccessToken(user);
    }

    internal static bool IsBcryptHash(string? hash) =>
        !string.IsNullOrEmpty(hash) &&
        hash.StartsWith("$2", StringComparison.Ordinal);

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
