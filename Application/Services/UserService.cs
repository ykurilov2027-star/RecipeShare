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
    private static readonly string DummyPasswordHash =
        BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString("N"), workFactor: AuthService.BcryptWorkFactor);

    public async Task<CreateRegistrationResponse> RegisterAsync(
        RegisterUserRequest request,
        CancellationToken cancellationToken)
    {
        var username = request.Username.Trim();
        var email = request.Email.Trim().ToLowerInvariant();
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
            NormalizedEmail = normalizedEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(
                request.Password,
                workFactor: AuthService.BcryptWorkFactor),
            CreatedAt = DateTimeOffset.UtcNow,
            Roles = [new UserRoleAssignment { Role = UserRole.Member }]
        };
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
            BCrypt.Net.BCrypt.Verify(request.Password, DummyPasswordHash);
            return null;
        }

        if (AuthService.IsBcryptHash(user.PasswordHash))
        {
            return BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash)
                ? user
                : null;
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

        return verificationResult == PasswordVerificationResult.Failed ? null : user;
    }

    public Task<User?> GetByIdAsync(int id, CancellationToken cancellationToken) =>
        userRepository.GetByIdAsync(id, cancellationToken);
}