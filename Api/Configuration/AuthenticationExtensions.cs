using System.Text;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using RecipeShare.Application.Interfaces;
using RecipeShare.Application.Options;
using RecipeShare.Application.Services;
using RecipeShare.Infrastructure.Authentication;
using RecipeShare.Models;

namespace RecipeShare.Api.Configuration;

public static class AuthenticationExtensions
{
    private const string BearerOrCookieScheme = "BearerOrCookie";

    public static IServiceCollection AddRecipeShareAuthentication(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Secret) &&
                    Encoding.UTF8.GetByteCount(options.Secret) >= 32,
                "Jwt:Secret must contain at least 32 UTF-8 bytes. Supply a random secret outside source control.")
            .Validate(
                options => options.PreviousSecrets.All(previous =>
                    !string.IsNullOrWhiteSpace(previous) &&
                    Encoding.UTF8.GetByteCount(previous) >= 32),
                "Each entry in Jwt:PreviousSecrets must contain at least 32 UTF-8 bytes.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Issuer),
                "Jwt:Issuer is required.")
            .Validate(
                options => options.ExpiryMinutes is > 0 and <= 60,
                "Jwt:ExpiryMinutes must be between 1 and 60.")
            .ValidateOnStart();

        services.AddOptions<OAuthOptions>()
            .Bind(configuration.GetSection(OAuthOptions.SectionName))
            .Validate(
                options => options.Providers.Values
                    .Where(provider => provider.Enabled)
                    .All(IsValidOAuthProvider),
                "Enabled OAuth providers require ClientId, ClientSecret, and valid AuthorizationEndpoint, TokenEndpoint, and UserInfoEndpoint URLs.")
            .ValidateOnStart();

        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        services.AddHttpClient<IOAuthProviderClient, OAuthProviderClient>(client =>
            client.Timeout = TimeSpan.FromSeconds(10));
        services.AddScoped<ExternalAuthService>();

        services.AddAntiforgery(options =>
        {
            options.Cookie.Name = "RecipeShare.Antiforgery";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = environment.IsDevelopment()
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;
            options.HeaderName = "X-XSRF-TOKEN";
        });

        services.AddAuthentication(options =>
            {
                options.DefaultScheme = BearerOrCookieScheme;
                options.DefaultAuthenticateScheme = BearerOrCookieScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddPolicyScheme(BearerOrCookieScheme, "JWT Bearer or Cookie", options =>
            {
                options.ForwardDefaultSelector = context =>
                {
                    if (!string.IsNullOrEmpty(context.Request.Headers.Authorization))
                    {
                        return JwtBearerDefaults.AuthenticationScheme;
                    }

                    return context.Request.Cookies.ContainsKey("RecipeShare.Auth")
                        ? CookieAuthenticationDefaults.AuthenticationScheme
                        : JwtBearerDefaults.AuthenticationScheme;
                };
            })
            .AddJwtBearer()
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

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwt) =>
            {
                var settings = jwt.Value;
                var signingKeys = new List<SecurityKey>
                {
                    JwtTokenService.CreateSigningKey(settings.Secret)
                };
                signingKeys.AddRange(settings.PreviousSecrets
                    .Where(secret => !string.IsNullOrWhiteSpace(secret))
                    .Select(JwtTokenService.CreateSigningKey));

                bearer.MapInboundClaims = false;
                bearer.IncludeErrorDetails = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = settings.Issuer,
                    ValidateAudience = false,
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    RequireSignedTokens = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKeys = signingKeys,
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.Zero,
                    NameClaimType = "sub",
                    RoleClaimType = "role"
                };
            });

        services.AddAuthorization(options =>
        {
            foreach (var authority in Enum.GetValues<Authority>())
            {
                options.AddPolicy(
                    authority.ToString(),
                    policy => policy
                        .RequireAuthenticatedUser()
                        .RequireClaim("authority", authority.ToString()));
            }

            options.AddPolicy(
                "RecipesUpdate",
                policy => policy
                    .RequireAuthenticatedUser()
                    .RequireClaim(
                        "authority",
                        nameof(Authority.RecipesUpdateOwn),
                        nameof(Authority.RecipesUpdateAny)));

            options.AddPolicy(
                "RecipesCover",
                policy => policy
                    .RequireAuthenticatedUser()
                    .RequireClaim(
                        "authority",
                        nameof(Authority.RecipesCoverOwn),
                        nameof(Authority.RecipesCoverAny)));
        });
        services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

        return services;
    }

    private static bool IsValidOAuthProvider(OAuthProviderOptions provider) =>
        !string.IsNullOrWhiteSpace(provider.ClientId) &&
        !string.IsNullOrWhiteSpace(provider.ClientSecret) &&
        IsHttpUrl(provider.AuthorizationEndpoint) &&
        IsHttpUrl(provider.TokenEndpoint) &&
        IsHttpUrl(provider.UserInfoEndpoint) &&
        (string.IsNullOrWhiteSpace(provider.EmailsEndpoint) || IsHttpUrl(provider.EmailsEndpoint));

    private static bool IsHttpUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
}
