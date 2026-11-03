using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RecipeShare.Models;

namespace RecipeShare.Data.Configurations;

public sealed class UserFavoriteRecipeConfiguration : IEntityTypeConfiguration<UserFavoriteRecipe>
{
    public void Configure(EntityTypeBuilder<UserFavoriteRecipe> builder)
    {
        builder.HasKey(favorite => new { favorite.UserId, favorite.RecipeId });
        builder.HasOne(favorite => favorite.User)
            .WithMany(user => user.FavoriteRecipes)
            .HasForeignKey(favorite => favorite.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(favorite => favorite.Recipe)
            .WithMany(recipe => recipe.FavoritedBy)
            .HasForeignKey(favorite => favorite.RecipeId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}