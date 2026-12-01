using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RecipeShare.Api.BackgroundTasks;
using RecipeShare.Application.Interfaces;
using RecipeShare.Application.Options;
using RecipeShare.Application.Services;
using RecipeShare.Data;
using RecipeShare.Infrastructure.Geocoding;
using RecipeShare.Infrastructure.Persistence;
using RecipeShare.Infrastructure.Persistence.Repositories;
using RecipeShare.Infrastructure.Storage;
using RecipeShare.Models;
using RecipeShare.Options;

namespace RecipeShare.Api.Configuration;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddRecipeShareServices(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.AddControllers()
            .AddJsonOptions(options =>
                options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

        services.AddRecipeShareDocumentation(environment.ApplicationName);
        services.AddProblemDetails();

        AddRecipeShareAuthentication(services, environment);
        AddRecipeShareOptions(services, configuration);
        AddGeocodingServices(services, configuration);
        AddPersistenceServices(services);
        AddApplicationServices(services);

        return services;
    }

    private static void AddRecipeShareAuthentication(
        IServiceCollection services,
        IHostEnvironment environment)
    {
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = "RecipeShare.Auth";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.SecurePolicy = environment.IsDevelopment()
                    ? CookieSecurePolicy.SameAsRequest
                    : CookieSecurePolicy.Always;
                options.ExpireTimeSpan = TimeSpan.FromDays(14);
                options.SlidingExpiration = true;
                options.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                };
                options.Events.OnRedirectToAccessDenied = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                };
            });

        services.AddAuthorization();
        services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
    }

    private static void AddRecipeShareOptions(
        IServiceCollection services,
        IConfiguration configuration)
    {
        var isPerformanceSeed = configuration.GetValue<bool>("PerformanceSeed:Enabled");

        services.AddOptions<FileStorageOptions>()
            .Bind(configuration.GetSection(FileStorageOptions.SectionName))
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.UploadPath),
                "FileStorage:UploadPath must not be empty.")
            .Validate(
                options => options.MaxFileSizeMb is > 0 and <= 100,
                "FileStorage:MaxFileSizeMb must be between 1 and 100.")
            .ValidateOnStart();

        services.AddOptions<FormOptions>()
            .Configure<IOptions<FileStorageOptions>>((formOptions, storageOptions) =>
                formOptions.MultipartBodyLengthLimit =
                    (long)storageOptions.Value.MaxFileSizeMb * 1024 * 1024);

        services.AddOptions<DatabaseOptions>()
            .Configure(options =>
                options.ConnectionString =
                    configuration.GetConnectionString("DefaultConnection") ?? string.Empty)
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.ConnectionString),
                "ConnectionStrings:DefaultConnection must not be empty.")
            .ValidateOnStart();

        services.AddOptions<GeocodingOptions>()
            .Bind(configuration.GetSection(GeocodingOptions.SectionName))
            .Validate(
                options => Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var uri) &&
                    (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp),
                "Geoapify:BaseUrl must be an absolute HTTP or HTTPS URL.")
            .Validate(
                options => isPerformanceSeed || !string.IsNullOrWhiteSpace(options.ApiKey),
                "Geoapify:ApiKey must not be empty.")
            .Validate(
                options => options.TimeoutSeconds is > 0 and <= 60,
                "Geoapify:TimeoutSeconds must be between 1 and 60.")
            .Validate(
                options => options.CacheDurationMinutes > 0,
                "Geoapify:CacheDurationMinutes must be positive.")
            .Validate(
                options => options.NegativeCacheDurationMinutes > 0,
                "Geoapify:NegativeCacheDurationMinutes must be positive.")
            .Validate(
                options => options.CacheSize > 0,
                "Geoapify:CacheSize must be positive.")
            .ValidateOnStart();
    }

    private static void AddGeocodingServices(
        IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddMemoryCache(options =>
            options.SizeLimit =
                configuration.GetValue<int?>("Geoapify:CacheSize") ??
                new GeocodingOptions().CacheSize);

        services.AddHttpClient<IGeocodingService, GeoapifyGeocodingService>((serviceProvider, client) =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<GeocodingOptions>>().Value;
            client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
        });
    }

    private static void AddPersistenceServices(IServiceCollection services)
    {
        services.AddDbContext<AppDbContext>((serviceProvider, options) =>
        {
            var databaseOptions = serviceProvider
                .GetRequiredService<IOptions<DatabaseOptions>>()
                .Value;
            var environment = serviceProvider.GetRequiredService<IHostEnvironment>();
            var configuration = serviceProvider.GetRequiredService<IConfiguration>();

            options.UseSqlite(databaseOptions.ConnectionString);

            if (environment.IsDevelopment()
                && !configuration.GetValue<bool>("PerformanceSeed:Enabled"))
            {
                options.EnableDetailedErrors();
                options.LogTo(
                    Console.WriteLine,
                    [DbLoggerCategory.Database.Command.Name],
                    LogLevel.Information);
            }
        });

        services.AddScoped<PerformanceDataSeeder>();
        services.AddScoped<IRecipeRepository, RecipeRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
    }

    private static void AddApplicationServices(IServiceCollection services)
    {
        services.AddScoped<RecipeService>();
        services.AddScoped<UserService>();
        services.AddSingleton<IBackgroundTaskQueue, BackgroundTaskQueue>();
        services.AddSingleton<IJobStatusStore, InMemoryJobStatusStore>();
        services.AddSingleton<IRegistrationConfirmationSender, LoggingRegistrationConfirmationSender>();
        services.AddHostedService<BackgroundTaskWorker>();
        services.AddScoped<ICoverImageStorage, LocalCoverImageStorage>();
        services.AddScoped<CoverImageUploadValidator>();
    }
}
