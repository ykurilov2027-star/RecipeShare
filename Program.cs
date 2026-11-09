using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using RecipeShare.Models;
using Microsoft.Extensions.Options;
using RecipeShare.Application.Interfaces;
using RecipeShare.Application.Services;
using RecipeShare.Api.Middleware;
using RecipeShare.Data;
using RecipeShare.Infrastructure.Persistence.Repositories;
using RecipeShare.Infrastructure.Storage;
using RecipeShare.Options;
using RecipeShare.Application.Options;
using RecipeShare.Api.BackgroundTasks;
using RecipeShare.Infrastructure.Geocoding;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "RecipeShare API",
        Version = "v1",
        Description = "API for website accounts, recipes, and favorites."
    });

    var xmlFile = $"{builder.Environment.ApplicationName}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
});
builder.Services.AddProblemDetails();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "RecipeShare.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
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
builder.Services.AddAuthorization();
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

builder.Services.AddOptions<FileStorageOptions>()
    .Bind(builder.Configuration.GetSection(FileStorageOptions.SectionName))
    .Validate(
        options => !string.IsNullOrWhiteSpace(options.UploadPath),
        "FileStorage:UploadPath must not be empty.")
    .Validate(
        options => options.MaxFileSizeMb is > 0 and <= 100,
        "FileStorage:MaxFileSizeMb must be between 1 and 100.")
    .ValidateOnStart();
builder.Services.AddOptions<FormOptions>()
    .Configure<IOptions<FileStorageOptions>>((formOptions, storageOptions) =>
        formOptions.MultipartBodyLengthLimit =
            (long)storageOptions.Value.MaxFileSizeMb * 1024 * 1024);

builder.Services.AddOptions<DatabaseOptions>()
    .Configure(options =>
        options.ConnectionString =
            builder.Configuration.GetConnectionString("DefaultConnection") ?? string.Empty)
    .Validate(
        options => !string.IsNullOrWhiteSpace(options.ConnectionString),
        "ConnectionStrings:DefaultConnection must not be empty.")
    .ValidateOnStart();

builder.Services.AddOptions<GeocodingOptions>()
    .Bind(builder.Configuration.GetSection(GeocodingOptions.SectionName))
    .Validate(
        options => Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp),
        "Geoapify:BaseUrl must be an absolute HTTP or HTTPS URL.")
    .Validate(options => !string.IsNullOrWhiteSpace(options.ApiKey), "Geoapify:ApiKey must not be empty.")
    .Validate(options => options.TimeoutSeconds is > 0 and <= 60, "Geoapify:TimeoutSeconds must be between 1 and 60.")
    .Validate(options => options.CacheDurationMinutes > 0, "Geoapify:CacheDurationMinutes must be positive.")
    .Validate(options => options.NegativeCacheDurationMinutes > 0, "Geoapify:NegativeCacheDurationMinutes must be positive.")
    .Validate(options => options.CacheSize > 0, "Geoapify:CacheSize must be positive.")
    .ValidateOnStart();

builder.Services.AddMemoryCache(options =>
    options.SizeLimit =
        builder.Configuration.GetValue<int?>("Geoapify:CacheSize") ??
        new GeocodingOptions().CacheSize);
builder.Services.AddHttpClient<IGeocodingService, GeoapifyGeocodingService>((serviceProvider, client) =>
{
    var options = serviceProvider.GetRequiredService<IOptions<GeocodingOptions>>().Value;
    client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
});

builder.Services.AddDbContext<AppDbContext>((serviceProvider, options) =>
    options.UseSqlite(
        serviceProvider.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString));
builder.Services.AddScoped<IRecipeRepository, RecipeRepository>();
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<RecipeService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddSingleton<IBackgroundTaskQueue, BackgroundTaskQueue>();
builder.Services.AddSingleton<IJobStatusStore, InMemoryJobStatusStore>();
builder.Services.AddSingleton<IRegistrationConfirmationSender, LoggingRegistrationConfirmationSender>();
builder.Services.AddHostedService<BackgroundTaskWorker>();
builder.Services.AddScoped<ICoverImageStorage, LocalCoverImageStorage>();
builder.Services.AddScoped<CoverImageUploadValidator>();

var app = builder.Build();

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseStatusCodePages();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "RecipeShare API v1"));
}

app.UseAuthorization();
app.MapControllers();
app.MapFallback(
    "/api/{**path}",
    () => Results.Problem(statusCode: StatusCodes.Status404NotFound));
app.MapFallbackToFile("{*path:nonfile}", "index.html");

app.Run();

public partial class Program;
