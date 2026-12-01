using Moq;
using Microsoft.AspNetCore.Http;
using RecipeShare.Application.Interfaces;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Services;
using RecipeShare.Application.Options;
using RecipeShare.Domain.Exceptions;
using RecipeShare.Infrastructure.Storage;
using Xunit;

namespace RecipeShare.Tests.Unit;

public sealed class RecipeServiceTests
{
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

        Assert.Same(expected, await service.CreateRecipeAsync(request, 8, CancellationToken.None));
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

        var result = await service.CreateRecipeAsync(request, 8, cancellationSource.Token);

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
            () => service.CreateRecipeAsync(request, 8, CancellationToken.None));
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
            () => service.CreateRecipeAsync(request, 8, CancellationToken.None));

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
        repository.Setup(x => x.UpdateRecipeAsync(
                7,
                8,
                request,
                It.IsAny<Coordinates?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);
        var service = CreateService(repository);

        Assert.Same(expected, await service.UpdateRecipeAsync(7, 8, request, CancellationToken.None));
    }

    [Fact]
    public async Task UpdateRecipe_WhenRecipeIsMissingOrOwnedBySomeoneElse_ThrowsNotFoundException()
    {
        var repository = new Mock<IRecipeRepository>();
        var request = CreateUpdateRequest();
        repository.Setup(x => x.UpdateRecipeAsync(
                7,
                8,
                request,
                It.IsAny<Coordinates?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((RecipeDto?)null);
        var service = CreateService(repository);

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.UpdateRecipeAsync(7, 8, request, CancellationToken.None));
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

        await service.SetFavoriteAsync(7, 8, true, CancellationToken.None);
        await Assert.ThrowsAsync<NotFoundException>(
            () => service.SetFavoriteAsync(9, 8, false, CancellationToken.None));
    }

    [Fact]
    public async Task UploadCover_WhenDatabaseUpdateFails_DeletesUploadedFile()
    {
        var repository = new Mock<IRecipeRepository>();
        repository
            .Setup(x => x.UpdateCoverImagePathAsync(
                7,
                1,
                "cover.png",
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Database update failed."));
        var storage = new Mock<ICoverImageStorage>();
        storage
            .Setup(x => x.SaveAsync(It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("cover.png");
        var service = new RecipeService(
            repository.Object,
            Mock.Of<IGeocodingService>(),
            storage.Object,
            new CoverImageUploadValidator(
                Microsoft.Extensions.Options.Options.Create(new FileStorageOptions())));
        var file = new Mock<IFormFile>();
        file.SetupGet(value => value.Length).Returns(10);
        file.SetupGet(value => value.FileName).Returns("cover.png");
        file.SetupGet(value => value.ContentType).Returns("image/png");
        file.Setup(value => value.OpenReadStream())
            .Returns(() => new MemoryStream([137, 80, 78, 71, 13, 10, 26, 10]));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.UploadCoverImageAsync(7, 1, file.Object, CancellationToken.None));

        storage.Verify(
            x => x.DeleteAsync("cover.png", CancellationToken.None),
            Times.Once);
    }

    [Fact]
    public async Task UploadCover_WhenSuccessfulDeletesPreviousImage()
    {
        var repository = new Mock<IRecipeRepository>();
        repository.Setup(x => x.UpdateCoverImagePathAsync(
                7,
                8,
                "new.png",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((true, "old.png"));
        var storage = new Mock<ICoverImageStorage>();
        storage.Setup(x => x.SaveAsync(It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("new.png");
        var service = CreateService(repository, storage);
        var file = CreatePngFile();

        await service.UploadCoverImageAsync(7, 8, file.Object, CancellationToken.None);

        storage.Verify(x => x.DeleteAsync("old.png", CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task UploadCover_WhenRecipeIsMissingDeletesNewImage()
    {
        var repository = new Mock<IRecipeRepository>();
        repository.Setup(x => x.UpdateCoverImagePathAsync(
                7,
                8,
                "new.png",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((false, (string?)null));
        var storage = new Mock<ICoverImageStorage>();
        storage.Setup(x => x.SaveAsync(It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("new.png");
        var service = CreateService(repository, storage);

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.UploadCoverImageAsync(7, 8, CreatePngFile().Object, CancellationToken.None));

        storage.Verify(x => x.DeleteAsync("new.png", CancellationToken.None), Times.Once);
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
            () => service.UploadCoverImageAsync(999, 8, invalidFile.Object, CancellationToken.None));

        storage.Verify(
            x => x.SaveAsync(It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()),
            Times.Never);
        repository.Verify(
            x => x.UpdateCoverImagePathAsync(
                It.IsAny<int>(),
                It.IsAny<int>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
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
        Mock<IGeocodingService>? geocodingService = null) =>
        new(
            repository.Object,
            geocodingService?.Object ?? Mock.Of<IGeocodingService>(),
            storage?.Object ?? Mock.Of<ICoverImageStorage>(),
            new CoverImageUploadValidator(
                Microsoft.Extensions.Options.Options.Create(new FileStorageOptions())));
}
