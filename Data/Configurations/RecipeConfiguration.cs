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
        builder.HasOne(recipe => recipe.Author)
            .WithMany(user => user.Recipes)
            .HasForeignKey(recipe => recipe.AuthorId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
