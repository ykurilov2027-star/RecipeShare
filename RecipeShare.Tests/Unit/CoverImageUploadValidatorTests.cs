using Microsoft.AspNetCore.Http;
using Moq;
using RecipeShare.Application.Services;
using RecipeShare.Application.Options;
using RecipeShare.Infrastructure.Storage;
using Xunit;

namespace RecipeShare.Tests.Unit;

public sealed class CoverImageUploadValidatorTests
{
    [Fact]
    public async Task Validate_WhenFileExceedsConfiguredLimit_ThrowsArgumentException()
    {
        var validator = new CoverImageUploadValidator(
            Microsoft.Extensions.Options.Options.Create(new FileStorageOptions { MaxFileSizeMb = 1 }));
        var file = CreateFile(1024 * 1024 + 1, "cover.png", "image/png");

        await Assert.ThrowsAsync<ArgumentException>(
            () => validator.ValidateAsync(file.Object, CancellationToken.None));
    }

    [Fact]
    public async Task Validate_WhenMimeTypeDoesNotMatchExtension_ThrowsArgumentException()
    {
        var validator = new CoverImageUploadValidator(
            Microsoft.Extensions.Options.Options.Create(new FileStorageOptions()));
        var file = CreateFile(10, "cover.png", "image/jpeg");

        await Assert.ThrowsAsync<ArgumentException>(
            () => validator.ValidateAsync(file.Object, CancellationToken.None));
    }

    [Fact]
    public async Task ValidateAsync_WhenImageSignatureDoesNotMatchExtension_ThrowsArgumentException()
    {
        var validator = new CoverImageUploadValidator(
            Microsoft.Extensions.Options.Options.Create(new FileStorageOptions()));
        var file = CreateFile(8, "cover.png", "image/png", [1, 2, 3, 4, 5, 6, 7, 8]);

        await Assert.ThrowsAsync<ArgumentException>(
            () => validator.ValidateAsync(file.Object, CancellationToken.None));
    }

    [Fact]
    public async Task ValidateAsync_WhenPngSignatureIsValid_CompletesSuccessfully()
    {
        var validator = new CoverImageUploadValidator(
            Microsoft.Extensions.Options.Options.Create(new FileStorageOptions()));
        var file = CreateFile(
            8,
            "cover.png",
            "image/png",
            [137, 80, 78, 71, 13, 10, 26, 10]);

        await validator.ValidateAsync(file.Object, CancellationToken.None);
    }

    [Fact]
    public async Task ValidateAsync_WhenJpegSignatureIsValid_CompletesSuccessfully()
    {
        var validator = new CoverImageUploadValidator(
            Microsoft.Extensions.Options.Options.Create(new FileStorageOptions()));
        var file = CreateFile(
            4,
            "cover.jpg",
            "image/jpeg",
            [0xff, 0xd8, 0xff, 0xe0]);

        await validator.ValidateAsync(file.Object, CancellationToken.None);
    }

    private static Mock<IFormFile> CreateFile(
        long size,
        string fileName,
        string contentType,
        byte[]? content = null)
    {
        var file = new Mock<IFormFile>();
        file.SetupGet(value => value.Length).Returns(size);
        file.SetupGet(value => value.FileName).Returns(fileName);
        file.SetupGet(value => value.ContentType).Returns(contentType);
        file.Setup(value => value.OpenReadStream())
            .Returns(() => new MemoryStream(content ?? []));
        return file;
    }
}
