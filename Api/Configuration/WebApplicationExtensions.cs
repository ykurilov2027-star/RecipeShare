using RecipeShare.Api.Middleware;
using RecipeShare.Application.Interfaces;
using RecipeShare.Infrastructure.Persistence;
using RecipeShare.Models;
using RecipeShare.Options;

namespace RecipeShare.Api.Configuration;

public static class WebApplicationExtensions
{
    public static async Task<bool> GrantAdminIfRequestedAsync(this WebApplication app)
    {
        var email = app.Configuration["GrantAdmin"];
        if (string.IsNullOrWhiteSpace(email))
        {
            return false;
        }

        var normalizedEmail = email.Trim().ToUpperInvariant();
        using var scope = app.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var user = await users.GetByNormalizedEmailAsync(normalizedEmail);
        if (user is null)
        {
            throw new InvalidOperationException(
                $"Cannot grant Admin role: account '{email.Trim()}' was not found.");
        }

        await users.SetRoleAsync(user.Id, UserRole.Admin, granted: true);
        return true;
    }

    public static async Task<bool> SeedPerformanceDataIfRequestedAsync(this WebApplication app)
    {
        if (!app.Configuration.GetValue<bool>("PerformanceSeed:Enabled"))
        {
            return false;
        }

        if (!app.Environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                "Performance data can be seeded only in the Development environment.");
        }

        using var scope = app.Services.CreateScope();
        var seeder = scope.ServiceProvider.GetRequiredService<PerformanceDataSeeder>();
        var recipeCount = app.Configuration.GetValue("PerformanceSeed:RecipeCount", 100_000);
        var batchSize = app.Configuration.GetValue("PerformanceSeed:BatchSize", 2_000);
        var reset = app.Configuration.GetValue<bool>("PerformanceSeed:Reset");

        await seeder.SeedAsync(recipeCount, batchSize, reset);
        return true;
    }

    public static WebApplication UseRecipeSharePipeline(this WebApplication app)
    {
        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseMiddleware<RequestBodySizeMiddleware>();
        app.UseMiddleware<ExceptionHandlingMiddleware>();
        app.UseStatusCodePages();

        if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing"))
        {
            app.UseHsts();
            app.UseHttpsRedirection();
        }

        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.UseRouting();
        app.UseCors(CorsOptions.PolicyName);
        app.UseAuthentication();
        app.UseMiddleware<CsrfProtectionMiddleware>();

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

        return app;
    }
}
