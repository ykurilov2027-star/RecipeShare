using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;
using RecipeShare.Application.Options;
using RecipeShare.Data;
using RecipeShare.Models;
using Xunit;

namespace RecipeShare.Tests.Integration;

public sealed class AuthorizationEndpointsTests(SqliteApiTestFactory factory)
    : IClassFixture<SqliteApiTestFactory>, IAsyncLifetime
{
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
    public async Task GrantAdmin_GrantsAdminRoleToExistingUser_AndThrowsForMissingUser()
    {
        var user = await RegisterAsync("admin_candidate", "admin-candidate@example.com", "AdminPass17");

        using (var missingFactory = factory.WithWebHostBuilder(builder =>
                   builder.UseSetting("GrantAdmin", "nobody@example.com")))
        {
            var ex = Assert.Throws<InvalidOperationException>(() => missingFactory.CreateClient());
            Assert.Contains("nobody@example.com", ex.Message, StringComparison.Ordinal);
        }

        // When GrantAdmin matches a user, Program.cs exits early after persisting the Admin role.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var grantFactory = factory.WithWebHostBuilder(builder =>
                builder.UseSetting("GrantAdmin", "  Admin-Candidate@Example.COM "));
            _ = Assert.ThrowsAny<Exception>(() => grantFactory.CreateClient());
        }

        var login = await LoginAsync("admin-candidate@example.com", "AdminPass17");
        using var adminClient = CreateClientWithBearer(login.AccessToken);
        var me = await (await adminClient.GetAsync("/auth/me")).Content.ReadFromJsonAsync<CurrentUserDto>();

        Assert.NotNull(me);
        Assert.Equal(user.Id.ToString(), me.Id);
        Assert.Equal(["Admin", "Member"], me.Roles.OrderBy(r => r).ToArray());
        Assert.Contains(nameof(Authority.UsersRolesManage), me.Authorities);
        Assert.Contains(nameof(Authority.RecipesDeleteAny), me.Authorities);
        Assert.Contains(nameof(Authority.RecipesUpdateAny), me.Authorities);
    }

    [Fact]
    public async Task UserRolesEndpoints_RequireUsersRolesManage_SupportOnlyAuthor_AndAreIdempotent()
    {
        var adminUser = await RegisterAsync("admin17", "admin17@example.com", "AdminPass17");
        var memberUser = await RegisterAsync("member17", "member17@example.com", "MemberPass17");
        await SetRoleInDbAsync(adminUser.Id, UserRole.Admin, true);

        var adminTokens = await LoginAsync("admin17@example.com", "AdminPass17");
        var memberTokens = await LoginAsync("member17@example.com", "MemberPass17");

        using var adminClient = CreateClientWithBearer(adminTokens.AccessToken);
        using var memberClient = CreateClientWithBearer(memberTokens.AccessToken);

        // Anonymous -> 401; non-admin -> 403.
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _client.PutAsync($"/users/{memberUser.Id}/roles/Author", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await memberClient.PutAsync($"/users/{memberUser.Id}/roles/Author", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await memberClient.DeleteAsync($"/users/{memberUser.Id}/roles/Author")).StatusCode);

        // Unsupported role -> 400 ProblemDetails.
        var badRoleResponse = await adminClient.PutAsync($"/users/{memberUser.Id}/roles/Admin", null);
        Assert.Equal(HttpStatusCode.BadRequest, badRoleResponse.StatusCode);
        var badMemberRoleResponse = await adminClient.DeleteAsync($"/users/{memberUser.Id}/roles/Member");
        Assert.Equal(HttpStatusCode.BadRequest, badMemberRoleResponse.StatusCode);

        // Unknown user -> 404.
        Assert.Equal(HttpStatusCode.NotFound,
            (await adminClient.PutAsync("/users/999999/roles/Author", null)).StatusCode);

        // Grant Author twice -> idempotent 204 No Content.
        Assert.Equal(HttpStatusCode.NoContent,
            (await adminClient.PutAsync($"/users/{memberUser.Id}/roles/Author", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await adminClient.PutAsync($"/users/{memberUser.Id}/roles/Author", null)).StatusCode);

        // Revoke Author twice -> idempotent 204 No Content.
        Assert.Equal(HttpStatusCode.NoContent,
            (await adminClient.DeleteAsync($"/users/{memberUser.Id}/roles/Author")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await adminClient.DeleteAsync($"/users/{memberUser.Id}/roles/Author")).StatusCode);
    }

    [Fact]
    public async Task RecipeAuthorities_AndOwnershipChecks_ProtectMutationsAndExternalSideEffects()
    {
        var geocoder = new CountingGeocodingService();
        using var trackedFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IGeocodingService>();
                services.AddSingleton<IGeocodingService>(geocoder);
            }));
        using var client = trackedFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        var admin = await RegisterAsync(client, "root17", "root17@example.com", "AdminPass17");
        var author1 = await RegisterAsync(client, "cook1", "cook1@example.com", "CookOne17");
        var author2 = await RegisterAsync(client, "cook2", "cook2@example.com", "CookTwo17");
        await SetRoleInDbAsync(trackedFactory.Services, admin.Id, UserRole.Admin, true);
        await SetRoleInDbAsync(trackedFactory.Services, author2.Id, UserRole.Author, true);

        var adminPair = await LoginAsync(client, "root17@example.com", "AdminPass17");
        var author1Pair = await LoginAsync(client, "cook1@example.com", "CookOne17");
        var author2Pair = await LoginAsync(client, "cook2@example.com", "CookTwo17");

        using var adminClient = CreateClientWithBearer(trackedFactory, adminPair.AccessToken);
        using var author1OldClient = CreateClientWithBearer(trackedFactory, author1Pair.AccessToken);
        using var author2Client = CreateClientWithBearer(trackedFactory, author2Pair.AccessToken);

        var categoryId = await SeedCategoryAsync(trackedFactory.Services, "Dinner");

        // Plain Member cannot create a recipe.
        Assert.Equal(HttpStatusCode.Forbidden,
            (await author1OldClient.PostAsJsonAsync("/api/recipes", new CreateRecipeRequest
            {
                Title = "Denied Stew",
                Description = "Member cannot create.",
                Ingredients = "Salt",
                Instructions = "Wait",
                CookingTimeInMinutes = 10,
                CategoryId = categoryId
            })).StatusCode);

        // Admin grants Author role to author1.
        Assert.Equal(HttpStatusCode.NoContent,
            (await adminClient.PutAsync($"/users/{author1.Id}/roles/Author", null)).StatusCode);

        // Old JWT still carries the pre-grant snapshot -> still 403 until refreshed.
        Assert.Equal(HttpStatusCode.Forbidden,
            (await author1OldClient.PostAsJsonAsync("/api/recipes", new CreateRecipeRequest
            {
                Title = "Stale Token Stew",
                Description = "Old token still lacks RecipesCreate.",
                Ingredients = "Salt",
                Instructions = "Wait",
                CookingTimeInMinutes = 10,
                CategoryId = categoryId
            })).StatusCode);

        var author1Refreshed = await RefreshAsync(client, author1Pair.RefreshToken);
        using var author1Client = CreateClientWithBearer(trackedFactory, author1Refreshed.AccessToken);

        // Refreshed JWT can create recipe with geocoding.
        var createResponse = await author1Client.PostAsJsonAsync("/api/recipes", new CreateRecipeRequest
        {
            Title = "Owner Risotto",
            Description = "Creamy dish.",
            Ingredients = "Rice, broth",
            Instructions = "Stir gently.",
            CookingTimeInMinutes = 35,
            CategoryId = categoryId,
            Location = "Kyiv"
        });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var recipe = await createResponse.Content.ReadFromJsonAsync<RecipeDto>();
        Assert.NotNull(recipe);
        var callsAfterCreate = geocoder.CallCount;

        // Non-owner Author2 receives 403 on PUT BEFORE calling external geocoder or touching DB.
        var nonOwnerUpdate = await author2Client.PutAsJsonAsync($"/api/recipes/{recipe.Id}", new UpdateRecipeRequest
        {
            Title = "Hijacked Risotto",
            Description = "Should fail.",
            Ingredients = "Nothing",
            Instructions = "None",
            CookingTimeInMinutes = 5,
            CategoryId = categoryId,
            Location = "Lviv"
        });
        Assert.Equal(HttpStatusCode.Forbidden, nonOwnerUpdate.StatusCode);
        Assert.Equal(callsAfterCreate, geocoder.CallCount);

        var stillOriginal = await (await client.GetAsync($"/api/recipes/{recipe.Id}"))
            .Content.ReadFromJsonAsync<RecipeDetailDto>();
        Assert.Equal("Owner Risotto", stillOriginal!.Title);

        // Missing recipe returns 404 even for non-owner before mutating storage.
        Assert.Equal(HttpStatusCode.NotFound,
            (await author2Client.PutAsJsonAsync("/api/recipes/999999", new UpdateRecipeRequest
            {
                Title = "Missing",
                Description = "Missing.",
                Ingredients = "A",
                Instructions = "B",
                CookingTimeInMinutes = 5,
                CategoryId = categoryId
            })).StatusCode);

        // Non-owner Author2 cannot upload cover and must not create any file on disk.
        var uploadPath = trackedFactory.Services.GetRequiredService<IOptions<FileStorageOptions>>().Value.UploadPath;
        var filesBeforeBlockedUpload = Directory.Exists(uploadPath)
            ? Directory.GetFiles(uploadPath).Length
            : 0;

        using (var forbiddenCover = CreatePngContent())
        {
            Assert.Equal(HttpStatusCode.Forbidden,
                (await author2Client.PostAsync($"/api/recipes/{recipe.Id}/cover", forbiddenCover)).StatusCode);
        }

        using (var missingCover = CreatePngContent())
        {
            Assert.Equal(HttpStatusCode.NotFound,
                (await author2Client.PostAsync("/api/recipes/999999/cover", missingCover)).StatusCode);
        }

        var filesAfterBlockedUpload = Directory.Exists(uploadPath)
            ? Directory.GetFiles(uploadPath).Length
            : 0;
        Assert.Equal(filesBeforeBlockedUpload, filesAfterBlockedUpload);

        // Owner uploads cover (204); file exists on disk.
        using (var ownerCover = CreatePngContent())
        {
            Assert.Equal(HttpStatusCode.NoContent,
                (await author1Client.PostAsync($"/api/recipes/{recipe.Id}/cover", ownerCover)).StatusCode);
        }
        Assert.Single(Directory.GetFiles(uploadPath));

        // Admin can update and replace cover of another user's recipe (*Any privileges).
        var adminUpdate = await adminClient.PutAsJsonAsync($"/api/recipes/{recipe.Id}", new UpdateRecipeRequest
        {
            Title = "Moderated Risotto",
            Description = "Edited by admin.",
            Ingredients = "Rice, broth, parmesan",
            Instructions = "Stir gently and garnish.",
            CookingTimeInMinutes = 35,
            CategoryId = categoryId
        });
        Assert.Equal(HttpStatusCode.OK, adminUpdate.StatusCode);

        // Owner cannot delete own recipe (DELETE requires RecipesDeleteAny).
        Assert.Equal(HttpStatusCode.Forbidden,
            (await author1Client.DeleteAsync($"/api/recipes/{recipe.Id}")).StatusCode);

        // Admin can delete any recipe; cover file on disk is cleaned up too.
        Assert.Equal(HttpStatusCode.NoContent,
            (await adminClient.DeleteAsync($"/api/recipes/{recipe.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/recipes/{recipe.Id}")).StatusCode);
        Assert.Empty(Directory.GetFiles(uploadPath));
    }

    [Fact]
    public async Task FavoriteAndMine_HandleDeletedUserAndRoleSnapshotCleanly()
    {
        var owner = await RegisterAsync("owner17", "owner17@example.com", "OwnerPass17");
        var reader = await RegisterAsync("reader17", "reader17@example.com", "ReaderPass17");
        await SetRoleInDbAsync(owner.Id, UserRole.Author, true);

        var ownerTokens = await LoginAsync("owner17@example.com", "OwnerPass17");
        var readerTokens = await LoginAsync("reader17@example.com", "ReaderPass17");

        using var ownerClient = CreateClientWithBearer(ownerTokens.AccessToken);
        using var readerClient = CreateClientWithBearer(readerTokens.AccessToken);

        var categoryId = await SeedCategoryAsync(factory.Services, "Beverages");
        var created = await (await ownerClient.PostAsJsonAsync("/api/recipes", new CreateRecipeRequest
        {
            Title = "Quick Tea",
            Description = "Simple tea.",
            Ingredients = "Tea, water",
            Instructions = "Steep.",
            CookingTimeInMinutes = 5,
            CategoryId = categoryId
        })).Content.ReadFromJsonAsync<RecipeDto>();

        // Plain Member has FavoritesManageOwn & RecipesReadOwn.
        Assert.Equal(HttpStatusCode.NoContent,
            (await readerClient.PostAsync($"/api/recipes/{created!.Id}/favorite", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await readerClient.GetAsync("/api/recipes/mine")).StatusCode);

        // Delete reader from DB -> Bearer token now resolves to 404 NotFound cleanly instead of 500 FK failure.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await dbContext.Users.Where(u => u.Id == reader.Id).ExecuteDeleteAsync();
        }

        var deletedUserFavorite = await readerClient.PostAsync($"/api/recipes/{created.Id}/favorite", null);
        Assert.Equal(HttpStatusCode.NotFound, deletedUserFavorite.StatusCode);
    }

    private async Task SetRoleInDbAsync(int userId, UserRole role, bool granted) =>
        await SetRoleInDbAsync(factory.Services, userId, role, granted);

    private static async Task SetRoleInDbAsync(IServiceProvider services, int userId, UserRole role, bool granted)
    {
        await using var scope = services.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        await repo.SetRoleAsync(userId, role, granted);
    }

    private HttpClient CreateClientWithBearer(string token) =>
        CreateClientWithBearer(factory, token);

    private static HttpClient CreateClientWithBearer(WebApplicationFactory<Program> appFactory, string token)
    {
        var client = appFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private Task<AuthUserDto> RegisterAsync(string username, string email, string password) =>
        RegisterAsync(_client, username, email, password);

    private static async Task<AuthUserDto> RegisterAsync(HttpClient client, string username, string email, string password)
    {
        var response = await client.PostAsJsonAsync("/auth/register", new { username, email, password });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthUserDto>())!;
    }

    private Task<TokenResponse> LoginAsync(string email, string password) =>
        LoginAsync(_client, email, password);

    private static async Task<TokenResponse> LoginAsync(HttpClient client, string email, string password)
    {
        var response = await client.PostAsJsonAsync("/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TokenResponse>())!;
    }

    private static async Task<TokenResponse> RefreshAsync(HttpClient client, string refreshToken)
    {
        var response = await client.PostAsJsonAsync("/auth/refresh", new { refreshToken });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TokenResponse>())!;
    }

    private static async Task<int> SeedCategoryAsync(IServiceProvider services, string name)
    {
        await using var scope = services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var category = new Category { Name = name };
        dbContext.Categories.Add(category);
        await dbContext.SaveChangesAsync();
        return category.Id;
    }

    private static MultipartFormDataContent CreatePngContent()
    {
        var form = new MultipartFormDataContent();
        var image = new ByteArrayContent([137, 80, 78, 71, 13, 10, 26, 10]);
        image.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(image, "file", "cover.png");
        return form;
    }

    private sealed class CountingGeocodingService : IGeocodingService
    {
        public int CallCount { get; private set; }

        public Task<Coordinates?> GeocodeAsync(string address, CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Task.FromResult<Coordinates?>(new Coordinates(50.45, 30.52));
        }
    }
}
