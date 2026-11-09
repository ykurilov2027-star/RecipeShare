using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;

namespace RecipeShare.Tests.Integration;

public sealed class ImmediateRegistrationConfirmationSender : IRegistrationConfirmationSender
{
    public Task SendConfirmationAsync(
        RegistrationDto registration,
        CancellationToken cancellationToken) =>
        Task.CompletedTask;
}
