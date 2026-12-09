using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Web;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;
using RecipeShare.Data;
using RecipeShare.Infrastructure.Authentication;
using RecipeShare.Models;
using Xunit;

namespace RecipeShare.Tests.Integration;

public sealed class SecurityAndOAuthTests(SqliteApiTestFactory factory)
    : IClassFixture<SqliteApiTestFactory>, IAsyncLifetime
{
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
        await factory.ResetDatabaseAsync();
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task SecurityHeaders_AndHstsInProduction_AreAppliedProperly()
    {
        var apiResponse = await _client.GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, apiResponse.StatusCode);
        Assert.Equal("nosniff", apiResponse.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", apiResponse.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", apiResponse.Headers.GetValues("Referrer-Policy").Single());
        Assert.Equal("none", apiResponse.Headers.GetValues("X-Permitted-Cross-Domain-Policies").Single());
        Assert.True(apiResponse.Headers.TryGetValues("Permissions-Policy", out _));
        var apiCsp = apiResponse.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("default-src 'none'", apiCsp, StringComparison.Ordinal);

        var spaResponse = await _client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, spaResponse.StatusCode);
        var spaCsp = spaResponse.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("default-src 'self'", spaCsp, StringComparison.Ordinal);

        using var prodFactory = factory.WithWebHostBuilder(builder =>
            builder.UseEnvironment("Production"));
        using var prodClient = prodFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://api.recipeshare.example")
        });
        var prodResponse = await prodClient.GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, prodResponse.StatusCode);
        Assert.True(prodResponse.Headers.TryGetValues("Strict-Transport-Security", out var hsts));
        Assert.Contains("max-age=", hsts.Single(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CorsPolicy_AllowsConfiguredOrigin_BlocksOthers_AndRejectsWildcardOnStartup()
    {
        using (var wildcardFactory = factory.WithWebHostBuilder(builder =>
                   builder.UseSetting("Cors:AllowedOrigins:0", "*")))
        {
            Assert.Throws<OptionsValidationException>(() => wildcardFactory.CreateClient());
        }

        using var corsFactory = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Cors:AllowedOrigins:0", "https://spa.example.com"));
        using var corsClient = corsFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        using var allowedPreflight = new HttpRequestMessage(HttpMethod.Options, "/api/categories");
        allowedPreflight.Headers.Add("Origin", "https://spa.example.com");
        allowedPreflight.Headers.Add("Access-Control-Request-Method", "GET");
        var allowedPreflightResponse = await corsClient.SendAsync(allowedPreflight);
        Assert.Equal(HttpStatusCode.NoContent, allowedPreflightResponse.StatusCode);
        Assert.Equal(
            "https://spa.example.com",
            allowedPreflightResponse.Headers.GetValues("Access-Control-Allow-Origin").Single());

        using var blockedRequest = new HttpRequestMessage(HttpMethod.Get, "/api/categories");
        blockedRequest.Headers.Add("Origin", "https://evil.example.com");
        var blockedResponse = await corsClient.SendAsync(blockedRequest);
        Assert.Equal(HttpStatusCode.OK, blockedResponse.StatusCode);
        Assert.False(blockedResponse.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task CsrfProtection_BlocksCrossSiteCookieRequests_ValidatesAntiforgery_AndExemptsBearerJwt()
    {
        var categoryId = await SeedCategoryAsync("Soup");
        var password = "SecurePassword17";

        var regResponse = await _client.PostAsJsonAsync("/api/registrations", new RegisterUserRequest
        {
            Username = "cookie_user",
            Email = "cookie@example.com",
            Password = password
        });
        Assert.Equal(HttpStatusCode.Created, regResponse.StatusCode);
        var createdUser = await regResponse.Content.ReadFromJsonAsync<CreateRegistrationResponse>();

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            await users.SetRoleAsync(createdUser!.Registration.Id, UserRole.Author, true);
        }

        // Refresh cookie claims with Author role.
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync("/api/registrations/login", new SignInRequest
        {
            Login = "cookie@example.com",
            Password = password
        })).StatusCode);

        var recipePayload = new CreateRecipeRequest
        {
            Title = "Borscht",
            Description = "Classic beet soup.",
            Ingredients = "Beets, cabbage",
            Instructions = "Simmer and serve.",
            CookingTimeInMinutes = 60,
            CategoryId = categoryId
        };

        // Cross-site Sec-Fetch-Site on cookie auth -> 403.
        using (var crossSiteReq = new HttpRequestMessage(HttpMethod.Post, "/api/recipes")
        {
            Content = JsonContent.Create(recipePayload)
        })
        {
            crossSiteReq.Headers.Add("Sec-Fetch-Site", "cross-site");
            var crossSiteRes = await _client.SendAsync(crossSiteReq);
            Assert.Equal(HttpStatusCode.Forbidden, crossSiteRes.StatusCode);
        }

        // Untrusted Origin on cookie auth -> 403.
        using (var badOriginReq = new HttpRequestMessage(HttpMethod.Post, "/api/recipes")
        {
            Content = JsonContent.Create(recipePayload)
        })
        {
            badOriginReq.Headers.Add("Origin", "https://evil.example.com");
            var badOriginRes = await _client.SendAsync(badOriginReq);
            Assert.Equal(HttpStatusCode.Forbidden, badOriginRes.StatusCode);
        }

        // Same-origin browser Origin without X-XSRF-TOKEN -> 403.
        using (var missingCsrfReq = new HttpRequestMessage(HttpMethod.Post, "/api/recipes")
        {
            Content = JsonContent.Create(recipePayload)
        })
        {
            missingCsrfReq.Headers.Add("Origin", "https://localhost");
            var missingCsrfRes = await _client.SendAsync(missingCsrfReq);
            Assert.Equal(HttpStatusCode.Forbidden, missingCsrfRes.StatusCode);
        }

        // Obtain anti-forgery token from /api/security/csrf and send valid same-origin request -> 201 Created.
        var csrfRes = await _client.GetAsync("/api/security/csrf");
        Assert.Equal(HttpStatusCode.OK, csrfRes.StatusCode);
        using var csrfJson = JsonDocument.Parse(await csrfRes.Content.ReadAsStringAsync());
        var csrfToken = csrfJson.RootElement.GetProperty("token").GetString()!;

        using (var validBrowserReq = new HttpRequestMessage(HttpMethod.Post, "/api/recipes")
        {
            Content = JsonContent.Create(recipePayload)
        })
        {
            validBrowserReq.Headers.Add("Origin", "https://localhost");
            validBrowserReq.Headers.Add("X-XSRF-TOKEN", csrfToken);
            var validBrowserRes = await _client.SendAsync(validBrowserReq);
            Assert.Equal(HttpStatusCode.Created, validBrowserRes.StatusCode);
        }

        // Bearer JWT request is CSRF-exempt even when Origin / Sec-Fetch-Site headers are present.
        using var bearerClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        var loginRes = await bearerClient.PostAsJsonAsync("/auth/login", new
        {
            email = "cookie@example.com",
            password
        });
        loginRes.EnsureSuccessStatusCode();
        var tokenPair = await loginRes.Content.ReadFromJsonAsync<TokenResponse>();

        using var bearerReq = new HttpRequestMessage(HttpMethod.Post, "/api/recipes")
        {
            Content = JsonContent.Create(recipePayload)
        };
        bearerReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenPair!.AccessToken);
        bearerReq.Headers.Add("Origin", "https://evil.example.com");
        bearerReq.Headers.Add("Sec-Fetch-Site", "cross-site");
        var bearerRes = await bearerClient.SendAsync(bearerReq);
        Assert.Equal(HttpStatusCode.Created, bearerRes.StatusCode);
    }

    [Fact]
    public async Task RequestLimits_Return413ForOversizedJson_AndMassAssignmentDoesNotElevateRoles()
    {
        using var tightLimitFactory = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("RequestLimits:MaxJsonBodyBytes", "1024"));
        using var tightClient = tightLimitFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        var oversizedJson = $$"""{"username":"big","email":"big@example.com","password":"ValidPass17","displayName":"{{new string('a', 1500)}}"}""";
        var oversizedResponse = await tightClient.PostAsync(
            "/auth/register",
            new StringContent(oversizedJson, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, oversizedResponse.StatusCode);
        Assert.Equal("application/problem+json", oversizedResponse.Content.Headers.ContentType?.MediaType);

        // Sending "roles": ["Admin"] on registration must not grant Admin role.
        var massAssignPayload = """{"username":"normal17","email":"normal17@example.com","password":"ValidPass17","roles":["Admin","Author"]}""";
        var registerResponse = await _client.PostAsync(
            "/auth/register",
            new StringContent(massAssignPayload, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Created, registerResponse.StatusCode);
        var registered = await registerResponse.Content.ReadFromJsonAsync<AuthUserDto>();
        Assert.Equal(["Member"], registered!.Roles);
    }

    [Fact]
    public async Task JwtKeyRotation_AcceptsPreviousSecret_WhileSigningNewTokensWithActiveSecret()
    {
        const string oldSecret = "previous-signing-secret-with-at-least-32-utf8-bytes";
        const string newSecret = "current-rotated-signing-secret-at-least-32-bytes";
        const string unknownSecret = "untrusted-attacker-signing-secret-over-32-bytes";

        using var oldKeyFactory = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Jwt:Secret", oldSecret));
        using var oldKeyClient = oldKeyFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        Assert.Equal(HttpStatusCode.Created, (await oldKeyClient.PostAsJsonAsync("/auth/register", new
        {
            username = "rotator",
            email = "rotator@example.com",
            password = "RotatePass17"
        })).StatusCode);

        var oldLogin = await (await oldKeyClient.PostAsJsonAsync("/auth/login", new
        {
            email = "rotator@example.com",
            password = "RotatePass17"
        })).Content.ReadFromJsonAsync<TokenResponse>();

        // Rotate active secret to newSecret while keeping oldSecret in Jwt:PreviousSecrets.
        using var rotatedFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Jwt:Secret", newSecret);
            builder.UseSetting("Jwt:PreviousSecrets:0", oldSecret);
        });
        using var rotatedClient = rotatedFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        using var reqWithOldToken = new HttpRequestMessage(HttpMethod.Get, "/auth/me");
        reqWithOldToken.Headers.Authorization = new AuthenticationHeaderValue("Bearer", oldLogin!.AccessToken);
        var oldTokenMe = await rotatedClient.SendAsync(reqWithOldToken);
        Assert.Equal(HttpStatusCode.OK, oldTokenMe.StatusCode);

        var newLogin = await (await rotatedClient.PostAsJsonAsync("/auth/login", new
        {
            email = "rotator@example.com",
            password = "RotatePass17"
        })).Content.ReadFromJsonAsync<TokenResponse>();

        using var reqWithNewToken = new HttpRequestMessage(HttpMethod.Get, "/auth/me");
        reqWithNewToken.Headers.Authorization = new AuthenticationHeaderValue("Bearer", newLogin!.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await rotatedClient.SendAsync(reqWithNewToken)).StatusCode);

        // An unrelated key is still rejected.
        using var unknownFactory = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Jwt:Secret", unknownSecret));
        using var unknownClient = unknownFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        var forgedLogin = await (await unknownClient.PostAsJsonAsync("/auth/login", new
        {
            email = "rotator@example.com",
            password = "RotatePass17"
        })).Content.ReadFromJsonAsync<TokenResponse>();

        using var reqWithForged = new HttpRequestMessage(HttpMethod.Get, "/auth/me");
        reqWithForged.Headers.Authorization = new AuthenticationHeaderValue("Bearer", forgedLogin!.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await rotatedClient.SendAsync(reqWithForged)).StatusCode);
    }

    [Fact]
    public async Task ExternalOAuthFlow_IssuesTokens_LinksVerifiedEmail_AndEnforcesSingleUseState()
    {
        var capturedVerifiers = new List<string>();
        var stubClient = new FakeOAuthProviderClient(capturedVerifiers);

        using var oauthFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("OAuth:Providers:GitHub:Enabled", "true");
            builder.UseSetting("OAuth:Providers:GitHub:ClientId", "gh-client-id");
            builder.UseSetting("OAuth:Providers:GitHub:ClientSecret", "gh-client-secret");
            builder.UseSetting("OAuth:Providers:GitHub:AuthorizationEndpoint", "https://github.example.com/login/oauth/authorize");
            builder.UseSetting("OAuth:Providers:GitHub:TokenEndpoint", "https://github.example.com/login/oauth/access_token");
            builder.UseSetting("OAuth:Providers:GitHub:UserInfoEndpoint", "https://api.github.example.com/user");
            builder.UseSetting("OAuth:Providers:GitHub:Scopes:0", "read:user");
            builder.UseSetting("OAuth:Providers:GitHub:Scopes:1", "user:email");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IOAuthProviderClient>();
                services.AddSingleton<IOAuthProviderClient>(stubClient);
            });
        });

        using var client = oauthFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

        // Unknown provider -> 404.
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync("/auth/external/UnknownProvider/login")).StatusCode);

        // Begin authorization -> 302 redirect with PKCE + state.
        var loginRedirect = await client.GetAsync("/auth/external/GitHub/login");
        Assert.Equal(HttpStatusCode.Found, loginRedirect.StatusCode);
        var location = loginRedirect.Headers.Location!;
        Assert.Equal("github.example.com", location.Host);
        var query = HttpUtility.ParseQueryString(location.Query);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("gh-client-id", query["client_id"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        var state = query["state"];
        Assert.False(string.IsNullOrWhiteSpace(state));

        // Provider error or tampered state -> 401.
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync($"/auth/external/GitHub/callback?error=access_denied&state={Uri.EscapeDataString(state!)}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync("/auth/external/GitHub/callback?code=abc&state=tampered-state")).StatusCode);

        // Start a fresh flow and complete callback cleanly.
        var loginRedirect2 = await client.GetAsync("/auth/external/GitHub/login");
        var state2 = HttpUtility.ParseQueryString(loginRedirect2.Headers.Location!.Query)["state"]!;

        var callbackResponse = await client.GetAsync(
            $"/auth/external/GitHub/callback?code=valid-code&state={Uri.EscapeDataString(state2)}");
        Assert.Equal(HttpStatusCode.OK, callbackResponse.StatusCode);
        Assert.True(callbackResponse.Headers.CacheControl?.NoStore);
        var tokens = await callbackResponse.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(tokens);
        Assert.Single(capturedVerifiers);

        // Replaying the same state fails closed (single-use).
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync($"/auth/external/GitHub/callback?code=valid-code&state={Uri.EscapeDataString(state2)}")).StatusCode);

        // Issued Bearer token works for protected endpoints.
        using var authedReq = new HttpRequestMessage(HttpMethod.Get, "/auth/me");
        authedReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        var meRes = await client.SendAsync(authedReq);
        Assert.Equal(HttpStatusCode.OK, meRes.StatusCode);
        var me = await meRes.Content.ReadFromJsonAsync<CurrentUserDto>();
        Assert.Equal("oauth-user@example.com", me!.Email);
        Assert.Equal(["Member"], me.Roles);

        // Subsequent OAuth login for same external account reuses the same local user.
        var loginRedirect3 = await client.GetAsync("/auth/external/GitHub/login");
        var state3 = HttpUtility.ParseQueryString(loginRedirect3.Headers.Location!.Query)["state"]!;
        var secondCallback = await client.GetAsync(
            $"/auth/external/GitHub/callback?code=valid-code-2&state={Uri.EscapeDataString(state3)}");
        Assert.Equal(HttpStatusCode.OK, secondCallback.StatusCode);

        await using var scope = oauthFactory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(1, await dbContext.Users.CountAsync(u => u.NormalizedEmail == "OAUTH-USER@EXAMPLE.COM"));
        Assert.Equal(1, await dbContext.ExternalLogins.CountAsync());
    }

    private async Task<int> SeedCategoryAsync(string name)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var category = new Category { Name = name };
        dbContext.Categories.Add(category);
        await dbContext.SaveChangesAsync();
        return category.Id;
    }

    private sealed class FakeOAuthProviderClient(List<string> capturedVerifiers) : IOAuthProviderClient
    {
        public Task<OAuthUserProfile> ExchangeCodeAsync(
            Application.Options.OAuthProviderOptions providerSettings,
            string code,
            string redirectUri,
            string codeVerifier,
            CancellationToken cancellationToken = default)
        {
            capturedVerifiers.Add(codeVerifier);
            return Task.FromResult(new OAuthUserProfile(
                "gh-user-777",
                "oauth-user@example.com",
                true,
                "GitHub Chef"));
        }
    }
}
