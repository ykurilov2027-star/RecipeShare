using Microsoft.OpenApi;

namespace RecipeShare.Api.Configuration;

public static class ApiDocumentationExtensions
{
    public static IServiceCollection AddRecipeShareDocumentation(
        this IServiceCollection services,
        string applicationName)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "RecipeShare API",
                Version = "v1",
                Description = "API for website accounts, recipes, and favorites."
            });

            var xmlFile = $"{applicationName}.xml";
            var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
            options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);

            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Paste the access token returned by POST /auth/login."
            });
            options.OperationFilter<BearerSecurityOperationFilter>();
        });

        return services;
    }
}
