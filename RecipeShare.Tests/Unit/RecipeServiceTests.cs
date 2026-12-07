using Microsoft.AspNetCore.Http;
using Moq;
using RecipeShare.Application.Authorization;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;
using RecipeShare.Application.Options;
using RecipeShare.Application.Services;
using RecipeShare.Domain.Exceptions;
using RecipeShare.Infrastructure.Storage;
using RecipeShare.Models;
using Xunit;

namespace RecipeShare.Tests.Unit;

public sealed class RecipeServiceTests
{
    private static readonly CurrentActor AuthorActor = new(
        8,
        [
            nameof(Authority.FavoritesManageOwn),
            nameof(Authority.RecipesReadOwn),
            nameof(Authority.RecipesCreate),
            nameof(Authority.RecipesUpdateOwn),
            nameof(Authority.RecipesCoverOwn)
        ]);

    private static readonly CurrentActor OtherAuthorActor = new(
        99,
        [
            nameof(Authority.FavoritesManageOwn),
            nameof(Authority.RecipesCreate),
            nameof(Authority.RecipesUpdateOwn),
            nameof(Authority.RecipesCoverOwn)
        ]);

    private static readonly CurrentActor AdminActor = new(
        1,
        Enum.GetNames<Authority>());

    [Fact]
    public async Task ReadOperations_ForwardArgumentsToRepository()
    {
        var repository = new Mock<IRecipeRepository>();
        IReadOnlyList<CategoryDto> categories = [new CategoryDto(2, "Sides")];
        var query = new RecipeQueryParameters { Page = 2, PageSize = 5 };
        var page = new PagedResult<RecipeDto>([], 2, 5, 0);
        repository.Setup(x => x.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(categories);
        repository.Setup(x => x.GetPagedAsync(
                query,
                8,
                8,
                null,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);
        repository.Setup(x => x.GetCoverImagePathAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync("cover.png");
        var service = CreateService(repository);

        Assert.Same(categories, await service.GetCategoriesAsync(CancellationToken.None));
        Assert.Same(page, await service.GetPagedAsync(query, 8, 8, null, CancellationToken.None));
        Assert.Equal("cover.png", await service.GetCoverImagePathAsync(7, CancellationToken.None));
    }

    [Fact]
    public async Task GetById_WhenRecipeExists_ReturnsRecipe()
    {
        var repository = new Mock<IRecipeRepository>();
        var expected = CreateRecipeDetail();
        repository.Setup(x => x.GetByIdAsync(42, 8, It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);
        var service = CreateService(repository);

        Assert.Same(expected, await service.GetByIdAsync(42, 8, CancellationToken.None));
    }

    [Fact]
    public async Task CreateRecipe_WhenRequestIsValid_ReturnsCreatedRecipe()
    {
        var repository = new Mock<IRecipeRepository>();
        var request = ValidRecipeRequest();
        var expected = CreateRecipeDto();
        repository.Setup(x => x.AddRecipeAsync(
                request,
                8,
                It.IsAny<Coordinates?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);
        var service = CreateService(repository);

        Assert.Same(expected, await service.CreateRecipeAsync(request, AuthorActor, CancellationToken.None));
    }

    [Fact]
    public async Task CreateRecipe_WhenActorLacksAuthority_ThrowsForbiddenWithoutQueryingUsers()
    {
        var repository = new Mock<IRecipeRepository>();
        var userRepository = new Mock<IUserRepository>();
        var service = CreateService(repository, userRepository: userRepository);
        var memberActor = new CurrentActor(8, [nameof(Authority.FavoritesManageOwn)]);

        await Assert.ThrowsAsync<ForbiddenException>(
            () => service.CreateRecipeAsync(ValidRecipeRequest(), memberActor, CancellationToken.None));

        userRepository.Verify(
            x => x.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task CreateRecipe_WhenLocationIsSpecified_GeocodesBeforePersistingCoordinates()
    {
        var repository = new Mock<IRecipeRepository>();
        var geocodingService = new Mock<IGeocodingService>();
        using var cancellationSource = new CancellationTokenSource();
        var request = ValidRecipeRequest() with { Location = "  Test location  " };
        var coordinates = new Coordinates(40.7128, -74.006);
        var expected = CreateRecipeDto();
        geocodingService.Setup(service => service.GeocodeAsync(
                "Test location",
                cancellationSource.Token))
            .ReturnsAsync(coordinates);
        repository.Setup(service => service.AddRecipeAsync(
                request,
                8,
                coordinates,
                cancellationSource.Token))
            .ReturnsAsync(expected);
        var service = CreateService(repository, geocodingService: geocodingService);

        var result = await service.CreateRecipeAsync(request, AuthorActor, cancellationSource.Token);

        Assert.Same(expected, result);
        geocodingService.Verify(
            dependency => dependency.GeocodeAsync("Test location", cancellationSource.Token),
            Times.Once);
        repository.Verify(
            dependency => dependency.AddRecipeAsync(
                request,
                8,
                coordinates,
                cancellationSource.Token),
            Times.Once);
    }

    [Fact]
    public async Task CreateRecipe_WhenCategoryDoesNotExist_ThrowsNotFoundException()
    {
        var repository = new Mock<IRecipeRepository>();
        var request = ValidRecipeRequest();
        repository.Setup(x => x.AddRecipeAsync(
                request,
                8,
                It.IsAny<Coordinates?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((RecipeDto?)null);
        var service = CreateService(repository);

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.CreateRecipeAsync(request, AuthorActor, CancellationToken.None));
    }

    [Fact]
    public async Task CreateRecipe_WhenRequestIsInvalid_ThrowsValidationExceptionWithoutWriting()
    {
        var repository = new Mock<IRecipeRepository>();
        var request = ValidRecipeRequest() with
        {
            Title = " ",
            CookingTimeInMinutes = 0,
            CategoryId = 0
        };
        var service = CreateService(repository);

        var exception = await Assert.ThrowsAsync<ValidationException>(
            () => service.CreateRecipeAsync(request, AuthorActor, CancellationToken.None));

        Assert.Contains(nameof(CreateRecipeRequest.Title), exception.Errors.Keys);
        Assert.Contains(nameof(CreateRecipeRequest.CookingTimeInMinutes), exception.Errors.Keys);
        Assert.Contains(nameof(CreateRecipeRequest.CategoryId), exception.Errors.Keys);
        repository.Verify(x => x.AddRecipeAsync(
            It.IsAny<CreateRecipeRequest>(),
            It.IsAny<int>(),
            It.IsAny<Coordinates?>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateRecipe_WhenRecipeBelongsToAuthor_UpdatesRecipe()
    {
        var repository = new Mock<IRecipeRepository>();
        var request = CreateUpdateRequest();
        var expected = CreateRecipeDto();
        repository.Setup(x => x.GetAuthorIdAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(8);
        repository.Setup(x => x.UpdateRecipeAsync(
                7,
                8,
                request,
                It.IsAny<Coordinates?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);
        var service = CreateService(repository);

        Assert.Same(expected, await service.UpdateRecipeAsync(7, AuthorActor, request, CancellationToken.None));
    }

    [Fact]
    public async Task UpdateRecipe_WhenRecipeIsOwnedByAnotherUser_ThrowsForbiddenWithoutGeocodingOrUpdating()
    {
        var repository = new Mock<IRecipeRepository>();
        var geocodingService = new Mock<IGeocodingService>();
        repository.Setup(x => x.GetAuthorIdAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(8);
        var service = CreateService(repository, geocodingService: geocodingService);
        var request = CreateUpdateRequest() with { Location = "Kyiv" };

        await Assert.ThrowsAsync<ForbiddenException>(
            () => service.UpdateRecipeAsync(7, OtherAuthorActor, request, CancellationToken.None));

        geocodingService.Verify(
            x => x.GeocodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
        repository.Verify(
            x => x.UpdateRecipeAsync(
                It.IsAny<int>(),
                It.IsAny<int>(),
                It.IsAny<UpdateRecipeRequest>(),
                It.IsAny<Coordinates?>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task UpdateRecipe_WhenActorHasUpdateAny_UpdatesAnotherUsersRecipe()
    {
        var repository = new Mock<IRecipeRepository>();
        var request = CreateUpdateRequest();
        var expected = CreateRecipeDto();
        repository.Setup(x => x.GetAuthorIdAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(8);
        repository.Setup(x => x.UpdateRecipeAsync(
                7,
                AdminActor.UserId,
                request,
                It.IsAny<Coordinates?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);
        var service = CreateService(repository);

        Assert.Same(expected, await service.UpdateRecipeAsync(7, AdminActor, request, CancellationToken.None));
    }

    [Fact]
    public async Task UpdateRecipe_WhenRecipeIsMissing_ThrowsNotFoundException()
    {
        var repository = new Mock<IRecipeRepository>();
        var request = CreateUpdateRequest();
        repository.Setup(x => x.GetAuthorIdAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync((int?)null);
        var service = CreateService(repository);

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.UpdateRecipeAsync(7, AuthorActor, request, CancellationToken.None));
    }

    [Fact]
    public async Task DeleteRecipe_RequiresDeleteAnyAuthorityAndDeletesCoverFile()
    {
        var repository = new Mock<IRecipeRepository>();
        var storage = new Mock<ICoverImageStorage>();
        repository.Setup(x => x.DeleteRecipeAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync((true, "old.png"));
        var service = CreateService(repository, storage);

        await Assert.ThrowsAsync<ForbiddenException>(
            () => service.DeleteRecipeAsync(7, AuthorActor, CancellationToken.None));

        await service.DeleteRecipeAsync(7, AdminActor, CancellationToken.None);

        storage.Verify(x => x.DeleteAsync("old.png", CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task GetById_WhenRecipeDoesNotExist_ThrowsNotFoundException()
    {
        var repository = new Mock<IRecipeRepository>();
        repository
            .Setup(x => x.GetByIdAsync(42, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((RecipeDetailDto?)null);
        var service = CreateService(repository);

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.GetByIdAsync(42, null, CancellationToken.None));

        repository.Verify(
            x => x.GetByIdAsync(42, null, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task SetFavorite_WhenRecipeExistsCompletes_AndMissingRecipeThrows()
    {
        var repository = new Mock<IRecipeRepository>();
        repository.Setup(x => x.SetFavoriteAsync(7, 8, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        repository.Setup(x => x.SetFavoriteAsync(9, 8, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var service = CreateService(repository);

        await service.SetFavoriteAsync(7, AuthorActor, true, CancellationToken.None);
        await Assert.ThrowsAsync<NotFoundException>(
            () => service.SetFavoriteAsync(9, AuthorActor, false, CancellationToken.None));
    }

    [Fact]
    public async Task UploadCover_WhenDatabaseUpdateFails_DeletesUploadedFile()
    {
        var repository = new Mock<IRecipeRepository>();
        repository.Setup(x => x.GetAuthorIdAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        repository
            .Setup(x => x.UpdateCoverImagePathAsync(
                7,
                "cover.png",
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Database update failed."));
        var storage = new Mock<ICoverImageStorage>();
        storage
            .Setup(x => x.SaveAsync(It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("cover.png");
        var service = CreateService(repository, storage);
        var file = CreatePngFile();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.UploadCoverImageAsync(7, AdminActor, file.Object, CancellationToken.None));

        storage.Verify(
            x => x.DeleteAsync("cover.png", CancellationToken.None),
            Times.Once);
    }

    [Fact]
    public async Task UploadCover_WhenSuccessfulDeletesPreviousImage()
    {
        var repository = new Mock<IRecipeRepository>();
        repository.Setup(x => x.GetAuthorIdAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(8);
        repository.Setup(x => x.UpdateCoverImagePathAsync(
                7,
                "new.png",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((true, "old.png"));
        var storage = new Mock<ICoverImageStorage>();
        storage.Setup(x => x.SaveAsync(It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("new.png");
        var service = CreateService(repository, storage);
        var file = CreatePngFile();

        await service.UploadCoverImageAsync(7, AuthorActor, file.Object, CancellationToken.None);

        storage.Verify(x => x.DeleteAsync("old.png", CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task UploadCover_WhenRecipeIsMissingOrOwnedByAnother_RejectsBeforeSavingFile()
    {
        var repository = new Mock<IRecipeRepository>();
        repository.Setup(x => x.GetAuthorIdAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync((int?)null);
        repository.Setup(x => x.GetAuthorIdAsync(8, It.IsAny<CancellationToken>()))
            .ReturnsAsync(8);
        var storage = new Mock<ICoverImageStorage>();
        var service = CreateService(repository, storage);

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.UploadCoverImageAsync(7, AuthorActor, CreatePngFile().Object, CancellationToken.None));
        await Assert.ThrowsAsync<ForbiddenException>(
            () => service.UploadCoverImageAsync(8, OtherAuthorActor, CreatePngFile().Object, CancellationToken.None));

        storage.Verify(
            x => x.SaveAsync(It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task UploadCover_WhenFileIsInvalid_RejectsBeforeSavingOrQueryingRepository()
    {
        var repository = new Mock<IRecipeRepository>();
        var storage = new Mock<ICoverImageStorage>();
        var service = CreateService(repository, storage);
        var invalidFile = new Mock<IFormFile>();
        invalidFile.SetupGet(value => value.Length).Returns(4);
        invalidFile.SetupGet(value => value.FileName).Returns("cover.gif");
        invalidFile.SetupGet(value => value.ContentType).Returns("image/gif");

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.UploadCoverImageAsync(999, AuthorActor, invalidFile.Object, CancellationToken.None));

        storage.Verify(
            x => x.SaveAsync(It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()),
            Times.Never);
        repository.Verify(
            x => x.GetAuthorIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private static CreateRecipeRequest ValidRecipeRequest() => new()
    {
        Title = "Test recipe",
        Description = "Recipe description",
        Ingredients = "Ingredients",
        Instructions = "Instructions",
        CookingTimeInMinutes = 30,
        CategoryId = 2
    };

    private static UpdateRecipeRequest CreateUpdateRequest() => new()
    {
        Title = "Updated recipe",
        Description = "Recipe description",
        Ingredients = "Ingredients",
        Instructions = "Instructions",
        CookingTimeInMinutes = 30,
        CategoryId = 2
    };

    private static RecipeDto CreateRecipeDto() => new(
        7,
        "Test recipe",
        "Recipe description",
        "Ingredients",
        "Instructions",
        30,
        2,
        "Sides",
        "Test author",
        0,
        false,
        null,
        null,
        null);

    private static RecipeDetailDto CreateRecipeDetail() => new(
        7,
        "Test recipe",
        "Recipe description",
        "Ingredients",
        "Instructions",
        30,
        2,
        "Sides",
        "Test author",
        0,
        false,
        null,
        null,
        null);

    private static Mock<IFormFile> CreatePngFile()
    {
        var file = new Mock<IFormFile>();
        file.SetupGet(value => value.Length).Returns(8);
        file.SetupGet(value => value.FileName).Returns("cover.png");
        file.SetupGet(value => value.ContentType).Returns("image/png");
        file.Setup(value => value.OpenReadStream())
            .Returns(() => new MemoryStream([137, 80, 78, 71, 13, 10, 26, 10]));
        return file;
    }

    private static RecipeService CreateService(
        Mock<IRecipeRepository> repository,
        Mock<ICoverImageStorage>? storage = null,
        Mock<IGeocodingService>? geocodingService = null,
        Mock<IUserRepository>? userRepository = null)
    {
        userRepository ??= CreateExistingUserRepositoryMock();
        return new RecipeService(
            repository.Object,
            userRepository.Object,
            geocodingService?.Object ?? Mock.Of<IGeocodingService>(),
            storage?.Object ?? Mock.Of<ICoverImageStorage>(),
            new CoverImageUploadValidator(
                Microsoft.Extensions.Options.Options.Create(new FileStorageOptions())));
    }

    private static Mock<IUserRepository> CreateExistingUserRepositoryMock()
    {
        var mock = new Mock<IUserRepository>();
        mock.Setup(x => x.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int id, CancellationToken _) => new User { Id = id, Username = "TestUser" });
        return mock;
    }
}
