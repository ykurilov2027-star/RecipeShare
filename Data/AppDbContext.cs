using Microsoft.EntityFrameworkCore;
using RecipeShare.Models;

namespace RecipeShare.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Recipe> Recipes => Set<Recipe>();
}
