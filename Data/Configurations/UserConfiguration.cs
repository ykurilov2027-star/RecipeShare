using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RecipeShare.Models;

namespace RecipeShare.Data.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.Property(user => user.Username)
            .HasMaxLength(50)
            .IsRequired();
        builder.Property(user => user.NormalizedUsername)
            .HasMaxLength(50)
            .IsRequired();
        builder.Property(user => user.Email)
            .HasMaxLength(320)
            .IsRequired();
        builder.Property(user => user.NormalizedEmail)
            .HasMaxLength(320)
            .IsRequired();
        builder.Property(user => user.DisplayName)
            .HasMaxLength(80);
        builder.Property(user => user.PasswordHash)
            .HasMaxLength(500)
            .IsRequired();
        builder.Property(user => user.CreatedAt)
            .IsRequired();
        builder.HasIndex(user => user.NormalizedUsername).IsUnique();
        builder.HasIndex(user => user.NormalizedEmail).IsUnique();
        builder.HasMany(user => user.Roles)
            .WithOne()
            .HasForeignKey(assignment => assignment.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}