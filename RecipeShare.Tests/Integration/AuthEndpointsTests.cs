using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;
using RecipeShare.Application.Services;
using RecipeShare.Data;
using RecipeShare.Models;
using Xunit;

namespace RecipeShare.Tests.Integration;

public sealed class AuthEndpointsTests(SqliteApiTestFactory factory)
    : IClassFixture<SqliteApiTestFactory>, IAsyncLifetime
{
    private const string TestSecret = "test-only-signing-secret-with-at-least-64-bytes-for-hs256-and-hs512-tests";
    private const string TestIssuer = "recipeshare";

    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        await factory.ResetDatabaseAsync();
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Register_CreatesNormalizedBcryptUserWithMemberRole_AndRejectsDuplicates()
    {
        var response = await _client.PostAsJsonAsync("/auth/register", new
        {
            username = "student14",
            email = "STUDENT14@example.com",
            password = "DemoPassword14",
            displayName = "  Оксана Коваль  ",
            roles = new[] { "Admin" }
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var rawJson = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("passwordHash", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("accessToken", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("refreshToken", rawJson, StringComparison.OrdinalIgnoreCase);

        var profile = JsonSerializer.Deserialize<AuthUserDto>(
            rawJson,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(profile);
        Assert.Equal("student14", profile.Username);
        Assert.Equal("student14@example.com", profile.Email);
        Assert.Equal("Оксана Коваль", profile.DisplayName);
        Assert.Equal(["Member"], profile.Roles);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var savedUser = await dbContext.Users
                .Include(user => user.Roles)
                .SingleAsync(user => user.Id == profile.Id);

            Assert.Equal("student14@example.com", savedUser.Email);
            Assert.StartsWith("$2", savedUser.PasswordHash, StringComparison.Ordinal);
            Assert.Contains("$12$", savedUser.PasswordHash, StringComparison.Ordinal);
            Assert.Equal(60, savedUser.PasswordHash.Length);
            Assert.Single(savedUser.Roles);
        }

        var duplicateResponse = await _client.PostAsJsonAsync("/auth/register", new
        {
            username = "other14",
            email = "student14@example.com",
            password = "DemoPassword14"
        });

        Assert.Equal(HttpStatusCode.Conflict, duplicateResponse.StatusCode);
        Assert.Equal(
            "application/problem+json",
            duplicateResponse.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Register_WithoutDisplayName_UsesUsername_AndRejectsBlankOrTooLongDisplayName()
    {
        var response = await _client.PostAsJsonAsync("/auth/register", new
        {
            username = "taras_cook",
            email = "taras@example.com",
            password = "DemoPassword14"
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var profile = await response.Content.ReadFromJsonAsync<AuthUserDto>();
        Assert.NotNull(profile);
        Assert.Equal("taras_cook", profile.DisplayName);

        var blankDisplayResponse = await _client.PostAsJsonAsync("/auth/register", new
        {
            username = "blank_user",
            email = "blank@example.com",
            password = "DemoPassword14",
            displayName = "   "
        });
        Assert.Equal(HttpStatusCode.BadRequest, blankDisplayResponse.StatusCode);

        var longDisplayResponse = await _client.PostAsJsonAsync("/auth/register", new
        {
            username = "long_user",
            email = "long@example.com",
            password = "DemoPassword14",
            displayName = new string('A', 81)
        });
        Assert.Equal(HttpStatusCode.BadRequest, longDisplayResponse.StatusCode);
    }

    [Fact]
    public async Task Register_ConcurrentRequestsWithSameEmail_CreateOnlyOneAccount()
    {
        var payload1 = new
        {
            username = "race_one",
            email = "race@example.com",
            password = "DemoPassword14"
        };
        var payload2 = new
        {
            username = "race_two",
            email = "RACE@example.com",
            password = "DemoPassword14"
        };

        var responses = await Task.WhenAll(
            _client.PostAsJsonAsync("/auth/register", payload1),
            _client.PostAsJsonAsync("/auth/register", payload2));

        var statuses = responses.Select(r => r.StatusCode).OrderBy(s => (int)s).ToArray();
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], statuses);

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(
            1,
            await dbContext.Users.CountAsync(u => u.NormalizedEmail == "RACE@EXAMPLE.COM"));
    }

    [Fact]
    public async Task Login_WithValidCredentials_IssuesTokenPairStoresHash_AndAllowsProtectedCalls()
    {
        var categoryId = await SeedCategoryAsync("Dinner");
        var registerResponse = await _client.PostAsJsonAsync("/auth/register", new
        {
            username = "student15",
            email = "student15@example.com",
            password = "DemoPassword15",
            displayName = "Олена Коваль"
        });
        Assert.Equal(HttpStatusCode.Created, registerResponse.StatusCode);
        var registered = await registerResponse.Content.ReadFromJsonAsync<AuthUserDto>();
        Assert.NotNull(registered);

        var loginResponse = await _client.PostAsJsonAsync("/auth/login", new
        {
            email = "STUDENT15@example.com",
            password = "DemoPassword15"
        });

        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        Assert.True(loginResponse.Headers.CacheControl?.NoStore);
        var tokenResponse = await loginResponse.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(tokenResponse);
        Assert.Equal(900, tokenResponse.ExpiresIn);
        Assert.False(string.IsNullOrWhiteSpace(tokenResponse.AccessToken));
        Assert.Equal(44, tokenResponse.RefreshToken.Length);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var storedRefresh = await dbContext.RefreshTokens.SingleAsync(t => t.UserId == registered.Id);
            Assert.False(storedRefresh.IsRevoked);
            Assert.Equal(64, storedRefresh.TokenHash.Length);
            Assert.NotEqual(tokenResponse.RefreshToken, storedRefresh.TokenHash);
            var expectedHash = Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(tokenResponse.RefreshToken)));
            Assert.Equal(expectedHash, storedRefresh.TokenHash);
            Assert.Equal(TimeSpan.FromDays(30), storedRefresh.ExpiresAt - storedRefresh.CreatedAt);
        }

        // Opaque refresh token cannot be used as a Bearer access token.
        using var refreshAsBearerClient = CreateClientWithBearer(tokenResponse.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await refreshAsBearerClient.GetAsync("/auth/me")).StatusCode);

        var parsedJwt = new JwtSecurityTokenHandler { MapInboundClaims = false }
            .ReadJwtToken(tokenResponse.AccessToken);
        Assert.Equal(TestIssuer, parsedJwt.Issuer);
        Assert.Equal(registered.Id.ToString(), parsedJwt.Subject);
        Assert.Equal("student15@example.com", parsedJwt.Claims.First(c => c.Type == "email").Value);
        Assert.Equal(["Member"], parsedJwt.Claims.Where(c => c.Type == "role").Select(c => c.Value));
        Assert.Equal(
            ["FavoritesManageOwn", "RecipesReadOwn"],
            parsedJwt.Claims.Where(c => c.Type == "authority").Select(c => c.Value).OrderBy(a => a).ToArray());
        Assert.Empty(parsedJwt.Audiences);

        using var authedClient = CreateClientWithBearer(tokenResponse.AccessToken);

        var meResponse = await authedClient.GetAsync("/auth/me");
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
        var currentUser = await meResponse.Content.ReadFromJsonAsync<CurrentUserDto>();
        Assert.NotNull(currentUser);
        Assert.Equal(registered.Id.ToString(), currentUser.Id);
        Assert.Equal("student15@example.com", currentUser.Email);
        Assert.Equal(["Member"], currentUser.Roles);
        Assert.Equal(["FavoritesManageOwn", "RecipesReadOwn"], currentUser.Authorities.OrderBy(a => a).ToArray());

        // Member without Author role cannot create recipes (403 Forbidden).
        var memberCreateResponse = await authedClient.PostAsJsonAsync("/api/recipes", new CreateRecipeRequest
        {
            Title = "Blocked Soup",
            Description = "Should fail for plain Member.",
            Ingredients = "Water",
            Instructions = "Boil.",
            CookingTimeInMinutes = 10,
            CategoryId = categoryId
        });
        Assert.Equal(HttpStatusCode.Forbidden, memberCreateResponse.StatusCode);

        // Grant Author role and refresh to receive updated authorities in Bearer token.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userRepository = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            await userRepository.SetRoleAsync(registered.Id, UserRole.Author, true);
        }

        var refreshedResponse = await _client.PostAsJsonAsync("/auth/refresh", new
        {
            refreshToken = tokenResponse.RefreshToken
        });
        Assert.Equal(HttpStatusCode.OK, refreshedResponse.StatusCode);
        var refreshedPair = await refreshedResponse.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(refreshedPair);

        using var authorClient = CreateClientWithBearer(refreshedPair.AccessToken);
        var createRecipeResponse = await authorClient.PostAsJsonAsync("/api/recipes", new CreateRecipeRequest
        {
            Title = "JWT Soup",
            Description = "Created via Bearer token.",
            Ingredients = "Water, herbs",
            Instructions = "Boil and serve.",
            CookingTimeInMinutes = 25,
            CategoryId = categoryId
        });
        Assert.Equal(HttpStatusCode.Created, createRecipeResponse.StatusCode);
        var createdRecipe = await createRecipeResponse.Content.ReadFromJsonAsync<RecipeDto>();
        Assert.NotNull(createdRecipe);
        Assert.Equal("student15", createdRecipe.AuthorUsername);

        var favoriteResponse = await authedClient.PostAsync(
            $"/api/recipes/{createdRecipe.Id}/favorite",
            null);
        Assert.Equal(HttpStatusCode.NoContent, favoriteResponse.StatusCode);

        // Public endpoints remain accessible without Authorization header.
        var publicList = await _client.GetAsync("/api/recipes");
        var publicDetail = await _client.GetAsync($"/api/recipes/{createdRecipe.Id}");
        Assert.Equal(HttpStatusCode.OK, publicList.StatusCode);
        Assert.Equal(HttpStatusCode.OK, publicDetail.StatusCode);
    }

    [Fact]
    public async Task Refresh_RotatesTokenPair_UsesCurrentDbRoles_AndRejectsReusedToken()
    {
        var registered = await RegisterAsync("student16", "student16@example.com", "DemoPassword16");
        var firstPair = await LoginAsync("student16@example.com", "DemoPassword16");

        // Update user's roles in DB after login; refresh must read the updated roles.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = await dbContext.Users
                .Include(u => u.Roles)
                .SingleAsync(u => u.Id == registered.Id);
            user.Roles.Add(new UserRoleAssignment { UserId = user.Id, Role = UserRole.Author });
            await dbContext.SaveChangesAsync();
        }

        // Refresh works without Authorization header even when access token is absent or expired.
        var refreshResponse = await _client.PostAsJsonAsync("/auth/refresh", new
        {
            refreshToken = firstPair.RefreshToken
        });
        Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);
        Assert.True(refreshResponse.Headers.CacheControl?.NoStore);
        var secondPair = await refreshResponse.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(secondPair);
        Assert.Equal(900, secondPair.ExpiresIn);
        Assert.NotEqual(firstPair.RefreshToken, secondPair.RefreshToken);
        Assert.NotEqual(firstPair.AccessToken, secondPair.AccessToken);

        // New access token has updated DB roles and authorities; old access token keeps its original snapshot until expiry.
        using var newClient = CreateClientWithBearer(secondPair.AccessToken);
        var newMe = await (await newClient.GetAsync("/auth/me")).Content.ReadFromJsonAsync<CurrentUserDto>();
        Assert.NotNull(newMe);
        Assert.Equal(["Author", "Member"], newMe.Roles.OrderBy(r => r).ToArray());
        Assert.Equal(
            ["FavoritesManageOwn", "RecipesCoverOwn", "RecipesCreate", "RecipesReadOwn", "RecipesUpdateOwn"],
            newMe.Authorities.OrderBy(a => a).ToArray());

        using var oldClient = CreateClientWithBearer(firstPair.AccessToken);
        var oldMeResponse = await oldClient.GetAsync("/auth/me");
        Assert.Equal(HttpStatusCode.OK, oldMeResponse.StatusCode);
        var oldMe = await oldMeResponse.Content.ReadFromJsonAsync<CurrentUserDto>();
        Assert.Equal(["Member"], oldMe!.Roles);
        Assert.Equal(["FavoritesManageOwn", "RecipesReadOwn"], oldMe.Authorities.OrderBy(a => a).ToArray());

        // Reusing rotated R1 fails with 401 and detail message.
        var replayResponse = await _client.PostAsJsonAsync("/auth/refresh", new
        {
            refreshToken = firstPair.RefreshToken
        });
        Assert.Equal(HttpStatusCode.Unauthorized, replayResponse.StatusCode);
        Assert.Equal("application/problem+json", replayResponse.Content.Headers.ContentType?.MediaType);
        using var problem = await JsonDocument.ParseAsync(await replayResponse.Content.ReadAsStreamAsync());
        Assert.Equal("Invalid or expired refresh token.", problem.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Refresh_WithMalformedUnknownOrExpiredToken_ReturnsExpectedStatus()
    {
        var registered = await RegisterAsync("exp_user", "exp@example.com", "DemoPassword16");
        var pair = await LoginAsync("exp@example.com", "DemoPassword16");

        // Force expiration in DB while keeping IsRevoked = false.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var stored = await dbContext.RefreshTokens.SingleAsync(t => t.UserId == registered.Id);
            stored.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            await dbContext.SaveChangesAsync();
        }

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await _client.PostAsJsonAsync("/auth/refresh", new { refreshToken = pair.RefreshToken })).StatusCode);

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await _client.PostAsJsonAsync("/auth/refresh", new { refreshToken = "nonexistent-token" })).StatusCode);

        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await _client.PostAsJsonAsync("/auth/refresh", new { refreshToken = "" })).StatusCode);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await _client.PostAsJsonAsync("/auth/refresh", new { refreshToken = "   " })).StatusCode);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await _client.PostAsJsonAsync("/auth/refresh", new { refreshToken = new string('x', 257) })).StatusCode);
    }

    [Fact]
    public async Task Refresh_ConcurrentRequestsWithSameToken_IssueOnlyOneReplacementPair()
    {
        var registered = await RegisterAsync("race_refresh", "racerefresh@example.com", "DemoPassword16");
        var initialPair = await LoginAsync("racerefresh@example.com", "DemoPassword16");

        var responses = await Task.WhenAll(
            _client.PostAsJsonAsync("/auth/refresh", new { refreshToken = initialPair.RefreshToken }),
            _client.PostAsJsonAsync("/auth/refresh", new { refreshToken = initialPair.RefreshToken }));

        var statuses = responses.Select(r => r.StatusCode).OrderBy(s => (int)s).ToArray();
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Unauthorized], statuses);

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tokens = await dbContext.RefreshTokens
            .Where(t => t.UserId == registered.Id)
            .ToListAsync();

        Assert.Equal(2, tokens.Count);
        Assert.Equal(1, tokens.Count(t => !t.IsRevoked));
        Assert.Equal(1, tokens.Count(t => t.IsRevoked));
    }

    [Fact]
    public async Task Logout_RevokesOnlyOwnedSessionIdempotently_AndLeavesOtherSessionsActive()
    {
        await RegisterAsync("owner_user", "owner@example.com", "DemoPassword16");
        await RegisterAsync("other_user", "other@example.com", "DemoPassword16");

        var session1 = await LoginAsync("owner@example.com", "DemoPassword16");
        var session2 = await LoginAsync("owner@example.com", "DemoPassword16");
        var otherSession = await LoginAsync("other@example.com", "DemoPassword16");

        // Logout without Bearer returns 401 and leaves session1 active.
        var unauthLogout = await _client.PostAsJsonAsync("/auth/logout", new { refreshToken = session1.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, unauthLogout.StatusCode);

        // Logout by another user with owner's refresh token returns 204 without revoking owner's token.
        using var otherClient = CreateClientWithBearer(otherSession.AccessToken);
        var crossUserLogout = await otherClient.PostAsJsonAsync("/auth/logout", new { refreshToken = session1.RefreshToken });
        Assert.Equal(HttpStatusCode.NoContent, crossUserLogout.StatusCode);

        // Owner logs out session1 -> 204; repeated logout -> 204 (idempotent).
        using var ownerClient1 = CreateClientWithBearer(session1.AccessToken);
        var logout1 = await ownerClient1.PostAsJsonAsync("/auth/logout", new { refreshToken = session1.RefreshToken });
        var logout2 = await ownerClient1.PostAsJsonAsync("/auth/logout", new { refreshToken = session1.RefreshToken });
        Assert.Equal(HttpStatusCode.NoContent, logout1.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, logout2.StatusCode);

        // Refreshing revoked session1 fails with 401.
        var refreshRevoked = await _client.PostAsJsonAsync("/auth/refresh", new { refreshToken = session1.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, refreshRevoked.StatusCode);

        // Access token of session1 still works until its exp.
        Assert.Equal(HttpStatusCode.OK, (await ownerClient1.GetAsync("/auth/me")).StatusCode);

        // Independent session2 still refreshes normally.
        var refreshSession2 = await _client.PostAsJsonAsync("/auth/refresh", new { refreshToken = session2.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, refreshSession2.StatusCode);
    }

    [Fact]
    public async Task Login_WithWrongPasswordOrUnknownEmail_ReturnsIdentical401WithoutToken()
    {
        await _client.PostAsJsonAsync("/auth/register", new
        {
            username = "login_user",
            email = "login@example.com",
            password = "DemoPassword14"
        });

        var wrongPasswordResponse = await _client.PostAsJsonAsync("/auth/login", new
        {
            email = "login@example.com",
            password = "WrongPassword14"
        });
        var unknownEmailResponse = await _client.PostAsJsonAsync("/auth/login", new
        {
            email = "unknown@example.com",
            password = "DemoPassword14"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPasswordResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmailResponse.StatusCode);

        var wrongRaw = await wrongPasswordResponse.Content.ReadAsStringAsync();
        var unknownRaw = await unknownEmailResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain("accessToken", wrongRaw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("refreshToken", wrongRaw, StringComparison.OrdinalIgnoreCase);

        using var wrongDoc = JsonDocument.Parse(wrongRaw);
        using var unknownDoc = JsonDocument.Parse(unknownRaw);
        Assert.Equal(
            wrongDoc.RootElement.GetProperty("title").GetString(),
            unknownDoc.RootElement.GetProperty("title").GetString());
        Assert.Equal(
            wrongDoc.RootElement.GetProperty("detail").GetString(),
            unknownDoc.RootElement.GetProperty("detail").GetString());
        Assert.Equal("Invalid email or password.", wrongDoc.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task ProtectedEndpoints_WithoutTokenOrWithInvalidToken_Return401WithBearerChallengeAndDoNotWrite()
    {
        var categoryId = await SeedCategoryAsync("Soups");

        foreach (var headerValue in new[] { null, "not-a-token" })
        {
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });
            if (headerValue is not null)
            {
                client.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", headerValue);
            }

            var meResponse = await client.GetAsync("/auth/me");
            var createResponse = await client.PostAsJsonAsync("/api/recipes", new CreateRecipeRequest
            {
                Title = "Unauthorized soup",
                Description = "Should not persist.",
                Ingredients = "None",
                Instructions = "None",
                CookingTimeInMinutes = 10,
                CategoryId = categoryId
            });
            var favResponse = await client.PostAsync("/api/recipes/1/favorite", null);

            foreach (var response in new[] { meResponse, createResponse, favResponse })
            {
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
                Assert.Contains(
                    response.Headers.WwwAuthenticate,
                    h => string.Equals(h.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase));
            }
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(0, await dbContext.Recipes.CountAsync());
    }

    [Fact]
    public async Task ProtectedEndpoints_WithExpiredFutureOrTamperedTokens_Return401()
    {
        var now = DateTime.UtcNow;

        var expired = CreateJwt(
            secret: TestSecret,
            issuer: TestIssuer,
            notBefore: now.AddMinutes(-20),
            expires: now.AddMinutes(-5));

        var notYetValid = CreateJwt(
            secret: TestSecret,
            issuer: TestIssuer,
            notBefore: now.AddMinutes(5),
            expires: now.AddMinutes(20));

        var wrongKey = CreateJwt(
            secret: "another-signing-secret-with-at-least-32-bytes-here",
            issuer: TestIssuer,
            notBefore: now.AddMinutes(-1),
            expires: now.AddMinutes(10));

        var wrongIssuer = CreateJwt(
            secret: TestSecret,
            issuer: "wrong-issuer",
            notBefore: now.AddMinutes(-1),
            expires: now.AddMinutes(10));

        var wrongAlgorithm = CreateJwt(
            secret: TestSecret,
            issuer: TestIssuer,
            notBefore: now.AddMinutes(-1),
            expires: now.AddMinutes(10),
            algorithm: SecurityAlgorithms.HmacSha512);

        var unsignedHeader = Base64UrlEncoder.Encode("""{"alg":"none","typ":"JWT"}""");
        var unsignedPayload = Base64UrlEncoder.Encode(
            $$"""{"sub":"1","email":"u@e.com","iss":"{{TestIssuer}}","exp":{{DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds()}}}""");
        var unsignedToken = $"{unsignedHeader}.{unsignedPayload}.";

        var noExpToken = CreateJwtWithoutExpiration(TestSecret, TestIssuer);

        var validToken = CreateJwt(
            secret: TestSecret,
            issuer: TestIssuer,
            notBefore: now.AddMinutes(-1),
            expires: now.AddMinutes(10));
        var parts = validToken.Split('.');
        var originalPayloadJson = Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(parts[1]));
        var tamperedPayloadJson = originalPayloadJson.Replace("Member", "Admin", StringComparison.Ordinal);
        var tamperedToken = $"{parts[0]}.{Base64UrlEncoder.Encode(tamperedPayloadJson)}.{parts[2]}";

        foreach (var badToken in new[]
        {
            expired,
            notYetValid,
            wrongKey,
            wrongIssuer,
            wrongAlgorithm,
            unsignedToken,
            noExpToken,
            tamperedToken
        })
        {
            using var client = CreateClientWithBearer(badToken);

            var meResponse = await client.GetAsync("/auth/me");
            var recipeResponse = await client.PostAsJsonAsync("/api/recipes", new
            {
                title = "Blocked",
                description = "Blocked",
                ingredients = "Blocked",
                instructions = "Blocked",
                cookingTimeInMinutes = 10,
                categoryId = 1
            });

            Assert.Equal(HttpStatusCode.Unauthorized, meResponse.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, recipeResponse.StatusCode);
        }
    }

    [Fact]
    public void Startup_WithShortJwtSecret_ThrowsOptionsValidationException()
    {
        using var invalidFactory = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Jwt:Secret", "too-short"));

        Assert.Throws<OptionsValidationException>(() => invalidFactory.CreateClient());
    }

    [Theory]
    [InlineData("short")]
    [InlineData("eventhub14")]
    [InlineData("EVENTHUB14")]
    [InlineData("EventHub")]
    [InlineData("Event14!")]
    [InlineData("ПодіяAb14")]
    [InlineData("Event Hub14")]
    public async Task RegisterAndLogin_WithInvalidPasswordFormat_ReturnBadRequest(string badPassword)
    {
        var registerResponse = await _client.PostAsJsonAsync("/auth/register", new
        {
            username = "bad_pw_user",
            email = "badpw@example.com",
            password = badPassword
        });
        Assert.Equal(HttpStatusCode.BadRequest, registerResponse.StatusCode);

        var loginResponse = await _client.PostAsJsonAsync("/auth/login", new
        {
            email = "badpw@example.com",
            password = badPassword
        });
        Assert.Equal(HttpStatusCode.BadRequest, loginResponse.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await dbContext.Users.AnyAsync(u => u.NormalizedEmail == "BADPW@EXAMPLE.COM"));
    }

    [Fact]
    public async Task SwaggerSchema_MarksProtectedOperationsWithBearer_AndLeavesPublicOperationsOpen()
    {
        using var devFactory = factory.WithWebHostBuilder(builder =>
            builder.UseEnvironment("Development"));
        using var devClient = devFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        var swaggerResponse = await devClient.GetAsync("/swagger/v1/swagger.json");
        Assert.Equal(HttpStatusCode.OK, swaggerResponse.StatusCode);
        var swaggerJson = await swaggerResponse.Content.ReadAsStringAsync();

        Assert.Contains("AuthUserDto", swaggerJson, StringComparison.Ordinal);
        Assert.Contains("TokenResponse", swaggerJson, StringComparison.Ordinal);
        Assert.Contains("CurrentUserDto", swaggerJson, StringComparison.Ordinal);
        Assert.DoesNotContain("passwordHash", swaggerJson, StringComparison.OrdinalIgnoreCase);

        using var doc = JsonDocument.Parse(swaggerJson);
        var tokenProps = doc.RootElement
            .GetProperty("components")
            .GetProperty("schemas")
            .GetProperty("TokenResponse")
            .GetProperty("properties");
        Assert.True(tokenProps.TryGetProperty("accessToken", out _));
        Assert.True(tokenProps.TryGetProperty("refreshToken", out _));
        Assert.True(tokenProps.TryGetProperty("expiresIn", out _));

        var currentUserProps = doc.RootElement
            .GetProperty("components")
            .GetProperty("schemas")
            .GetProperty("CurrentUserDto")
            .GetProperty("properties");
        Assert.True(currentUserProps.TryGetProperty("authorities", out _));

        var paths = doc.RootElement.GetProperty("paths");

        Assert.True(paths.GetProperty("/auth/me").GetProperty("get").TryGetProperty("security", out _));
        Assert.True(paths.GetProperty("/auth/logout").GetProperty("post").TryGetProperty("security", out _));
        Assert.True(paths.GetProperty("/api/recipes").GetProperty("post").TryGetProperty("security", out _));
        Assert.True(paths.GetProperty("/api/recipes/{id}").GetProperty("delete").TryGetProperty("security", out _));
        Assert.True(paths.GetProperty("/api/recipes/{id}/favorite").GetProperty("post").TryGetProperty("security", out _));
        Assert.True(paths.GetProperty("/users/{userId}/roles/{role}").GetProperty("put").TryGetProperty("security", out _));
        Assert.True(paths.GetProperty("/users/{userId}/roles/{role}").GetProperty("delete").TryGetProperty("security", out _));

        Assert.False(paths.GetProperty("/auth/register").GetProperty("post").TryGetProperty("security", out _));
        Assert.False(paths.GetProperty("/auth/login").GetProperty("post").TryGetProperty("security", out _));
        Assert.False(paths.GetProperty("/auth/refresh").GetProperty("post").TryGetProperty("security", out _));
        Assert.False(paths.GetProperty("/api/recipes").GetProperty("get").TryGetProperty("security", out _));
    }

    private HttpClient CreateClientWithBearer(string token)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private async Task<AuthUserDto> RegisterAsync(string username, string email, string password)
    {
        var response = await _client.PostAsJsonAsync("/auth/register", new
        {
            username,
            email,
            password
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthUserDto>())!;
    }

    private async Task<TokenResponse> LoginAsync(string email, string password)
    {
        var response = await _client.PostAsJsonAsync("/auth/login", new
        {
            email,
            password
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TokenResponse>())!;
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

    private static string CreateJwt(
        string secret,
        string issuer,
        DateTime notBefore,
        DateTime expires,
        string algorithm = SecurityAlgorithms.HmacSha256)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var claims = new Claim[]
        {
            new(JwtRegisteredClaimNames.Sub, "1"),
            new(JwtRegisteredClaimNames.Email, "student15@example.com"),
            new("role", "Member")
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            claims: claims,
            notBefore: notBefore,
            expires: expires,
            signingCredentials: new SigningCredentials(key, algorithm));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string CreateJwtWithoutExpiration(string secret, string issuer)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, "1")]),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
        };
        var handler = new JwtSecurityTokenHandler
        {
            SetDefaultTimesOnTokenCreation = false
        };
        return handler.WriteToken(handler.CreateToken(descriptor));
    }
}
