using RecipeShare.Application.DTOs;

namespace RecipeShare.Application.Interfaces;

public interface IRegistrationConfirmationSender
{
    Task SendConfirmationAsync(
        RegistrationDto registration,
        CancellationToken cancellationToken);
}
