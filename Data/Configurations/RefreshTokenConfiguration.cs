using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RecipeShare.Models;

namespace RecipeShare.Data.Configurations;

public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens");
        builder.HasKey(token => token.Id);
        builder.Property(token => token.Id).ValueGeneratedNever();
        builder.Property(token => token.TokenHash)
            .IsRequired()
            .HasMaxLength(64);
        builder.Property(token => token.IsRevoked)
            .IsConcurrencyToken();
        builder.Property(token => token.CreatedAt)
            .IsRequired();
        builder.Property(token => token.ExpiresAt)
            .IsRequired();
        builder.HasIndex(token => token.TokenHash)
            .IsUnique();
        builder.HasOne(token => token.User)
            .WithMany()
            .HasForeignKey(token => token.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
