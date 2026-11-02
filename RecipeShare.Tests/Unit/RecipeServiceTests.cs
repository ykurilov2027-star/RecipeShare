using Moq;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;
using RecipeShare.Application.Services;
using RecipeShare.Domain.Exceptions;
using Xunit;

namespace RecipeShare.Tests.Unit;

public sealed class RecipeServiceTests
{
    [Fact]
    public async Task GetById_WhenRecipeDoesNotExist_ThrowsNotFoundException()
    {
        var repository = new Mock<IRecipeRepository>();
        repository
            .Setup(x => x.GetByIdAsync(42, It.IsAny<CancellationToken>()))
            .ReturnsAsync((RecipeDetailDto?)null);
        var service = new RecipeService(repository.Object);

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.GetByIdAsync(42, CancellationToken.None));

        repository.Verify(
            x => x.GetByIdAsync(42, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task AddRegistration_WhenEmailAlreadyExists_ThrowsConflictException()
    {
        var repository = new Mock<IRecipeRepository>();
        repository
            .Setup(x => x.RegistrationExistsAsync(
                7,
                "attendee@example.test",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var service = new RecipeService(repository.Object);
        var request = new CreateRegistrationRequest
        {
            AttendeeName = "Test attendee",
            AttendeeEmail = "attendee@example.test"
        };

        await Assert.ThrowsAsync<ConflictException>(
            () => service.AddRegistrationAsync(7, request, CancellationToken.None));

        repository.Verify(
            x => x.AddRegistrationAsync(7, request, It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
