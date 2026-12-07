using System.Security.Claims;
using Moq;
using RecipeShare.Api.Authorization;
using RecipeShare.Application.Authorization;
using RecipeShare.Application.Interfaces;
using RecipeShare.Application.Services;
using RecipeShare.Domain.Exceptions;
using RecipeShare.Models;
using Xunit;

namespace RecipeShare.Tests.Unit;

public sealed class RoleAuthoritiesTests
{
    [Fact]
    public void ForRole_ReturnsExpectedAuthorities_AndFailsClosedForUnknownRole()
    {
        var member = RoleAuthorities.ForRole(UserRole.Member);
        Assert.Equal([Authority.FavoritesManageOwn, Authority.RecipesReadOwn], member);

        var author = RoleAuthorities.ForRole(UserRole.Author);
        Assert.Equal(
            [Authority.RecipesCreate, Authority.RecipesUpdateOwn, Authority.RecipesCoverOwn],
            author);

        var admin = RoleAuthorities.ForRole(UserRole.Admin);
        Assert.Equal(Enum.GetValues<Authority>().Length, admin.Count);
        Assert.Contains(Authority.UsersRolesManage, admin);
        Assert.Contains(Authority.RecipesDeleteAny, admin);

        var unknown = RoleAuthorities.ForRole((UserRole)999);
        Assert.Empty(unknown);
    }

    [Fact]
    public void CurrentActor_HasAndRequire_ValidateAuthoritiesCorrectly()
    {
        var actor = new CurrentActor(42, [nameof(Authority.RecipesCreate)]);

        Assert.True(actor.Has(Authority.RecipesCreate));
        Assert.False(actor.Has(Authority.UsersRolesManage));

        actor.Require(Authority.RecipesCreate);
        Assert.Throws<ForbiddenException>(() => actor.Require(Authority.UsersRolesManage));
    }

    [Fact]
    public void CurrentActor_RequireOwnerOrAny_EnforcesOwnershipAndAnyPrivilege()
    {
        var owner = new CurrentActor(10, [nameof(Authority.RecipesUpdateOwn)]);
        var other = new CurrentActor(11, [nameof(Authority.RecipesUpdateOwn)]);
        var admin = new CurrentActor(99, [nameof(Authority.RecipesUpdateAny)]);
        var unauthorized = new CurrentActor(10, [nameof(Authority.RecipesReadOwn)]);

        owner.RequireOwnerOrAny(10, Authority.RecipesUpdateOwn, Authority.RecipesUpdateAny);
        admin.RequireOwnerOrAny(10, Authority.RecipesUpdateOwn, Authority.RecipesUpdateAny);
        admin.RequireOwnerOrAny(null, Authority.RecipesUpdateOwn, Authority.RecipesUpdateAny);

        Assert.Throws<ForbiddenException>(() =>
            other.RequireOwnerOrAny(10, Authority.RecipesUpdateOwn, Authority.RecipesUpdateAny));

        Assert.Throws<ForbiddenException>(() =>
            owner.RequireOwnerOrAny(null, Authority.RecipesUpdateOwn, Authority.RecipesUpdateAny));

        Assert.Throws<ForbiddenException>(() =>
            unauthorized.RequireOwnerOrAny(10, Authority.RecipesUpdateOwn, Authority.RecipesUpdateAny));
    }

    [Fact]
    public void ToActor_ExtractsUserIdAndAuthorities_OrThrowsInvalidCredentials()
    {
        var subPrincipal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("sub", "15"),
            new Claim("authority", nameof(Authority.RecipesCreate)),
            new Claim("authority", nameof(Authority.FavoritesManageOwn))
        ],
        authenticationType: "Bearer"));

        var subActor = subPrincipal.ToActor();
        Assert.Equal(15, subActor.UserId);
        Assert.True(subActor.Has(Authority.RecipesCreate));
        Assert.True(subActor.Has(Authority.FavoritesManageOwn));

        var nameIdPrincipal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, "22"),
            new Claim("authority", nameof(Authority.RecipesReadOwn))
        ],
        authenticationType: "Cookies"));

        var nameIdActor = nameIdPrincipal.ToActor();
        Assert.Equal(22, nameIdActor.UserId);
        Assert.True(nameIdActor.Has(Authority.RecipesReadOwn));

        var anonymous = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "15")]));
        Assert.Throws<InvalidCredentialsException>(() => anonymous.ToActor());

        var invalidSub = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("sub", "not-an-int")],
            authenticationType: "Bearer"));
        Assert.Throws<InvalidCredentialsException>(() => invalidSub.ToActor());
    }

    [Fact]
    public async Task UserRoleService_SetAuthorAsync_EnforcesAuthorityChecksExistenceAndDelegatesToRepository()
    {
        var repo = new Mock<IUserRepository>();
        var service = new UserRoleService(repo.Object);

        var plainAuthor = new CurrentActor(1, [nameof(Authority.RecipesCreate)]);
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            service.SetAuthorAsync(2, true, plainAuthor));
        repo.VerifyNoOtherCalls();

        var admin = new CurrentActor(99, [nameof(Authority.UsersRolesManage)]);
        repo.Setup(r => r.GetByIdAsync(404, It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.SetAuthorAsync(404, true, admin));

        var targetUser = new User
        {
            Id = 5,
            Username = "member5",
            Email = "member5@example.com",
            NormalizedEmail = "MEMBER5@EXAMPLE.COM",
            PasswordHash = "hash"
        };
        repo.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(targetUser);
        repo.Setup(r => r.SetRoleAsync(5, UserRole.Author, true, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        await service.SetAuthorAsync(5, true, admin);

        repo.Verify(r => r.SetRoleAsync(5, UserRole.Author, true, It.IsAny<CancellationToken>()), Times.Once);
    }
}
