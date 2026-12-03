using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Moq;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;
using RecipeShare.Application.Services;
using RecipeShare.Domain.Exceptions;
using RecipeShare.Infrastructure.Authentication;
using RecipeShare.Models;
using Xunit;

namespace RecipeShare.Tests.Unit;

public sealed class AuthServiceTests
{
    private const string TestSecret = "unit-test-signing-secret-with-at-least-32-bytes";

    [Fact]
    public async Task RegisterAsync_NormalizesProfileHashesWithBcryptAndAssignsMemberRole()
    {
        var repository = new Mock<IUserRepository>();
        var tokenService = new Mock<IJwtTokenService>();
        User? persistedUser = null;
        repository
            .Setup(x => x.IdentityExistsAsync("OKSANA", "OKSANA@EXAMPLE.COM", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        repository
            .Setup(x => x.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
            .Callback<User, CancellationToken>((user, _) => persistedUser = user)
            .Returns(Task.CompletedTask);

        var service = new AuthService(repository.Object, tokenService.Object);
        var dto = await service.RegisterAsync(new RegisterRequest
        {
            Username = "oksana",
            Email = "  Oksana@Example.COM ",
            Password = "DemoPassword14",
            DisplayName = "  Оксана Коваль  "
        });

        Assert.NotNull(persistedUser);
        Assert.Equal("oksana", persistedUser.Username);
        Assert.Equal("OKSANA", persistedUser.NormalizedUsername);
        Assert.Equal("oksana@example.com", persistedUser.Email);
        Assert.Equal("OKSANA@EXAMPLE.COM", persistedUser.NormalizedEmail);
        Assert.Equal("Оксана Коваль", persistedUser.DisplayName);
        Assert.NotEqual("DemoPassword14", persistedUser.PasswordHash);
        Assert.StartsWith("$2", persistedUser.PasswordHash, StringComparison.Ordinal);
        Assert.Contains("$12$", persistedUser.PasswordHash, StringComparison.Ordinal);
        Assert.Equal(60, persistedUser.PasswordHash.Length);
        Assert.True(BCrypt.Net.BCrypt.Verify("DemoPassword14", persistedUser.PasswordHash));
        Assert.Single(persistedUser.Roles);
        Assert.Equal(UserRole.Member, persistedUser.Roles.Single().Role);

        Assert.Equal("oksana", dto.Username);
        Assert.Equal("oksana@example.com", dto.Email);
        Assert.Equal("Оксана Коваль", dto.DisplayName);
        Assert.Equal(["Member"], dto.Roles);
        tokenService.Verify(x => x.GenerateAccessToken(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task RegisterAsync_WhenDisplayNameOmitted_FallsBackToUsernameInDto()
    {
        var repository = new Mock<IUserRepository>();
        repository
            .Setup(x => x.IdentityExistsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        repository
            .Setup(x => x.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var service = new AuthService(repository.Object, Mock.Of<IJwtTokenService>());
        var dto = await service.RegisterAsync(new RegisterRequest
        {
            Username = "chef_taras",
            Email = "taras@example.com",
            Password = "DemoPassword14",
            DisplayName = null
        });

        Assert.Equal("chef_taras", dto.DisplayName);
    }

    [Fact]
    public async Task RegisterAsync_WhenIdentityAlreadyExists_ThrowsConflictException()
    {
        var repository = new Mock<IUserRepository>();
        repository
            .Setup(x => x.IdentityExistsAsync("OKSANA", "OKSANA@EXAMPLE.COM", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var service = new AuthService(repository.Object, Mock.Of<IJwtTokenService>());

        await Assert.ThrowsAsync<ConflictException>(() => service.RegisterAsync(new RegisterRequest
        {
            Username = "oksana",
            Email = "oksana@example.com",
            Password = "DemoPassword14"
        }));

        repository.Verify(
            x => x.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task LoginAsync_WithValidCredentials_IssuesSignedJwtWithExpectedClaims()
    {
        var hash = BCrypt.Net.BCrypt.HashPassword("DemoPassword14", workFactor: 12);
        var user = new User
        {
            Id = 7,
            Username = "oksana",
            NormalizedUsername = "OKSANA",
            Email = "oksana@example.com",
            NormalizedEmail = "OKSANA@EXAMPLE.COM",
            DisplayName = "Oksana",
            PasswordHash = hash,
            Roles =
            [
                new UserRoleAssignment { UserId = 7, Role = UserRole.Member },
                new UserRoleAssignment { UserId = 7, Role = UserRole.Author },
                new UserRoleAssignment { UserId = 7, Role = UserRole.Author }
            ]
        };
        var repository = new Mock<IUserRepository>();
        repository
            .Setup(x => x.GetByNormalizedEmailAsync("OKSANA@EXAMPLE.COM", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var tokenService = new JwtTokenService(
            Microsoft.Extensions.Options.Options.Create(new JwtOptions
            {
                Secret = TestSecret,
                Issuer = "recipeshare",
                ExpiryMinutes = 15
            }));

        var service = new AuthService(repository.Object, tokenService);
        var response = await service.LoginAsync(new LoginRequest
        {
            Email = "  OKSANA@example.com ",
            Password = "DemoPassword14"
        });

        Assert.Equal(900, response.ExpiresIn);
        Assert.False(string.IsNullOrWhiteSpace(response.AccessToken));

        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var principal = handler.ValidateToken(
            response.AccessToken,
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = "recipeshare",
                ValidateAudience = false,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestSecret)),
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ClockSkew = TimeSpan.Zero,
                NameClaimType = "sub",
                RoleClaimType = "role"
            },
            out var securityToken);

        var jwt = Assert.IsType<JwtSecurityToken>(securityToken);
        Assert.Equal("7", principal.FindFirst("sub")?.Value);
        Assert.Equal("oksana@example.com", principal.FindFirst("email")?.Value);
        Assert.Equal(["Member", "Author"], principal.FindAll("role").Select(c => c.Value));
        Assert.Empty(jwt.Audiences);
        Assert.DoesNotContain("Password", response.AccessToken, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LoginAsync_WithUnknownEmailOrWrongPassword_ThrowsSameInvalidCredentialsWithoutIssuingToken()
    {
        var hash = BCrypt.Net.BCrypt.HashPassword("DemoPassword14", workFactor: 12);
        var user = new User
        {
            Id = 7,
            Username = "oksana",
            Email = "oksana@example.com",
            PasswordHash = hash
        };
        var repository = new Mock<IUserRepository>();
        var tokenService = new Mock<IJwtTokenService>();
        repository
            .Setup(x => x.GetByNormalizedEmailAsync("MISSING@EXAMPLE.COM", It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);
        repository
            .Setup(x => x.GetByNormalizedEmailAsync("OKSANA@EXAMPLE.COM", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var service = new AuthService(repository.Object, tokenService.Object);

        var unknownError = await Assert.ThrowsAsync<InvalidCredentialsException>(() => service.LoginAsync(new LoginRequest
        {
            Email = "missing@example.com",
            Password = "DemoPassword14"
        }));
        var wrongPasswordError = await Assert.ThrowsAsync<InvalidCredentialsException>(() => service.LoginAsync(new LoginRequest
        {
            Email = "oksana@example.com",
            Password = "WrongPassword14"
        }));

        Assert.Equal(unknownError.Message, wrongPasswordError.Message);
        tokenService.Verify(x => x.GenerateAccessToken(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task LoginAsync_WhenStoredHashIsEmptyOrLegacy_ThrowsInvalidCredentialsWithoutCrashing()
    {
        var user = new User
        {
            Id = 1,
            Username = "RecipeShare",
            Email = "legacy@recipeshare.local",
            PasswordHash = string.Empty
        };
        var repository = new Mock<IUserRepository>();
        repository
            .Setup(x => x.GetByNormalizedEmailAsync("LEGACY@RECIPESHARE.LOCAL", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var service = new AuthService(repository.Object, Mock.Of<IJwtTokenService>());

        await Assert.ThrowsAsync<InvalidCredentialsException>(() => service.LoginAsync(new LoginRequest
        {
            Email = "legacy@recipeshare.local",
            Password = "DemoPassword14"
        }));
    }
}
