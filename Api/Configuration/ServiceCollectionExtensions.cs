using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Features;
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
        services.AddHsts(options =>
        {
            options.MaxAge = TimeSpan.FromDays(365);
            options.IncludeSubDomains = true;
        });

        services.AddRecipeShareAuthentication(configuration, environment);
        AddRecipeShareOptions(services, configuration);
        AddRecipeShareCors(services, configuration);
        AddGeocodingServices(services, configuration);
        AddPersistenceServices(services);
        AddApplicationServices(services);

        return services;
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

        services.AddOptions<RequestLimitsOptions>()
            .Bind(configuration.GetSection(RequestLimitsOptions.SectionName))
            .Validate(
                options => options.MaxJsonBodyBytes is >= 1024 and <= 104_857_600,
                "RequestLimits:MaxJsonBodyBytes must be between 1024 and 104857600 bytes.")
            .ValidateOnStart();

        services.AddOptions<CorsOptions>()
            .Bind(configuration.GetSection(CorsOptions.SectionName))
            .Validate(
                options => options.AllowedOrigins.All(origin =>
                    !string.IsNullOrWhiteSpace(origin) &&
                    origin.Trim() != "*" &&
                    Uri.TryCreate(origin.Trim(), UriKind.Absolute, out var uri) &&
                    (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)),
                "Cors:AllowedOrigins entries must be explicit HTTP or HTTPS origins (wildcards are not allowed).")
            .ValidateOnStart();
    }

    private static void AddRecipeShareCors(
        IServiceCollection services,
        IConfiguration configuration)
    {
        var corsSettings = configuration.GetSection(CorsOptions.SectionName).Get<CorsOptions>() ?? new CorsOptions();
        var origins = corsSettings.AllowedOrigins
            .Where(origin => !string.IsNullOrWhiteSpace(origin))
            .Select(origin => origin.Trim().TrimEnd('/'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        services.AddCors(options =>
        {
            options.AddPolicy(CorsOptions.PolicyName, policy =>
            {
                if (origins.Length == 0)
                {
                    return;
                }

                policy.WithOrigins(origins)
                    .WithMethods("GET", "POST", "PUT", "DELETE", "OPTIONS")
                    .WithHeaders("Authorization", "Content-Type", "X-XSRF-TOKEN");

                if (corsSettings.AllowCredentials)
                {
                    policy.AllowCredentials();
                }
            });
        });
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
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
    }

    private static void AddApplicationServices(IServiceCollection services)
    {
        services.AddScoped<AuthService>();
        services.AddScoped<UserRoleService>();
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
