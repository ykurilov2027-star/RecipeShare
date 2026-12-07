using Microsoft.EntityFrameworkCore;
using RecipeShare.Api.Configuration;

var builder = WebApplication.CreateBuilder(args);

if (builder.Configuration.GetValue<bool>("PerformanceSeed:Enabled"))
{
    builder.Logging.AddFilter(
        DbLoggerCategory.Database.Command.Name,
        LogLevel.Warning);
}

builder.Services.AddRecipeShareServices(builder.Configuration, builder.Environment);

var app = builder.Build();

if (await app.SeedPerformanceDataIfRequestedAsync() ||
    await app.GrantAdminIfRequestedAsync())
{
    return;
}

app.UseRecipeSharePipeline();
app.Run();

public partial class Program;
