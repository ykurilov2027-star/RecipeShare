using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;

namespace RecipeShare.Api.BackgroundTasks;

public sealed class LoggingRegistrationConfirmationSender(
    ILogger<LoggingRegistrationConfirmationSender> logger)
    : IRegistrationConfirmationSender
{
    public async Task SendConfirmationAsync(
        RegistrationDto registration,
        CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        logger.LogInformation(
            "Registration confirmation sent to {Email} for account {UserId}.",
            registration.Email,
            registration.Id);
    }
}
