using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RecipeShare.Models;

namespace RecipeShare.Data.Configurations;

public sealed class RecipeConfiguration : IEntityTypeConfiguration<Recipe>
{
    public void Configure(EntityTypeBuilder<Recipe> builder)
    {
        builder.Property(recipe => recipe.CoverImagePath)
            .HasMaxLength(255);
        builder.Property(recipe => recipe.Location)
            .HasMaxLength(500);
        builder.Property(recipe => recipe.Latitude)
            .HasPrecision(10, 7);
        builder.Property(recipe => recipe.Longitude)
            .HasPrecision(10, 7);
        builder.HasOne(recipe => recipe.Author)
            .WithMany(user => user.Recipes)
            .HasForeignKey(recipe => recipe.AuthorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(recipe => new
        {
            recipe.CategoryId,
            recipe.Title,
            recipe.Id
        });
        builder.HasIndex(recipe => new
        {
            recipe.CategoryId,
            recipe.CookingTimeInMinutes,
            recipe.Id
        });
        builder.HasIndex(recipe => new
        {
            recipe.Title,
            recipe.Id
        });
        builder.HasIndex(recipe => new
        {
            recipe.CookingTimeInMinutes,
            recipe.Id
        });
    }
}
