using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using RecipeShare.Application.Interfaces;
using RecipeShare.Application.Services;
using RecipeShare.Api.Middleware;
using RecipeShare.Data;
using RecipeShare.Infrastructure.Persistence.Repositories;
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
        Description = "API for browsing recipes and managing recipe registrations."
    });

    var xmlFile = $"{builder.Environment.ApplicationName}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
});
builder.Services.AddProblemDetails();

builder.Services.AddDbContext<AppDbContext>(options =>
{
    var configuredConnectionString = builder.Configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("Не налаштовано рядок підключення DefaultConnection.");
    options.UseSqlite(configuredConnectionString);
});
builder.Services.AddScoped<IRecipeRepository, RecipeRepository>();
builder.Services.AddScoped<RecipeService>();

var app = builder.Build();

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "RecipeShare API v1"));
}

app.UseAuthorization();
app.MapControllers();

app.Run();

public partial class Program;
