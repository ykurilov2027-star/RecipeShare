using Microsoft.AspNetCore.Identity;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;
using RecipeShare.Domain.Exceptions;
using RecipeShare.Models;

namespace RecipeShare.Application.Services;

public sealed class UserService(
    IUserRepository userRepository,
    IPasswordHasher<User> passwordHasher,
    IBackgroundTaskQueue backgroundTaskQueue,
    IJobStatusStore jobStatusStore,
    IRegistrationConfirmationSender confirmationSender)
{
    public async Task<CreateRegistrationResponse> RegisterAsync(
        RegisterUserRequest request,
        CancellationToken cancellationToken)
    {
        var username = request.Username.Trim();
        var email = request.Email.Trim();
        var normalizedUsername = username.ToUpperInvariant();
        var normalizedEmail = email.ToUpperInvariant();
        if (await userRepository.IdentityExistsAsync(
            normalizedUsername,
            normalizedEmail,
            cancellationToken))
        {
            throw new ConflictException("That username or email is already registered.");
        }

        var user = new User
        {
            Username = username,
            NormalizedUsername = normalizedUsername,
            Email = email,
            NormalizedEmail = normalizedEmail
        };
        user.PasswordHash = passwordHasher.HashPassword(user, request.Password);
        await userRepository.AddAsync(user, cancellationToken);

        var registration = new RegistrationDto(user.Id, user.Username, user.Email);
        var jobId = Guid.NewGuid();
        jobStatusStore.SetStatus(jobId, BackgroundJobStatus.Pending);
        await backgroundTaskQueue.QueueAsync(
            async jobCancellationToken =>
            {
                jobStatusStore.SetStatus(jobId, BackgroundJobStatus.Processing);
                try
                {
                    await confirmationSender.SendConfirmationAsync(
                        registration,
                        jobCancellationToken);
                    jobStatusStore.SetStatus(jobId, BackgroundJobStatus.Done);
                }
                catch (OperationCanceledException)
                {
                    jobStatusStore.SetStatus(jobId, BackgroundJobStatus.Cancelled);
                    throw;
                }
                catch
                {
                    jobStatusStore.SetStatus(jobId, BackgroundJobStatus.Failed);
                    throw;
                }
            },
            cancellationToken);

        return new CreateRegistrationResponse(registration, jobId);
    }

    public async Task<User?> AuthenticateAsync(
        SignInRequest request,
        CancellationToken cancellationToken)
    {
        var normalizedLogin = request.Login.Trim().ToUpperInvariant();
        var user = await userRepository.GetByNormalizedLoginAsync(normalizedLogin, cancellationToken);
        if (user is null)
        {
            return null;
        }

        PasswordVerificationResult verificationResult;
        try
        {
            verificationResult = passwordHasher.VerifyHashedPassword(
                user,
                user.PasswordHash,
                request.Password);
        }
        catch (FormatException)
        {
            return null;
        }

        if (verificationResult == PasswordVerificationResult.Failed)
        {
            return null;
        }

        return user;
    }

    public Task<User?> GetByIdAsync(int id, CancellationToken cancellationToken) =>
        userRepository.GetByIdAsync(id, cancellationToken);
}