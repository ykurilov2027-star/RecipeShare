using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RecipeShare.Models;

namespace RecipeShare.Data.Configurations;

public sealed class ExternalLoginConfiguration : IEntityTypeConfiguration<ExternalLogin>
{
    public void Configure(EntityTypeBuilder<ExternalLogin> builder)
    {
        builder.ToTable("ExternalLogins");

        builder.HasKey(login => login.Id);

        builder.Property(login => login.Provider)
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(login => login.ProviderUserId)
            .HasMaxLength(200)
            .IsRequired();

        builder.HasIndex(login => new { login.Provider, login.ProviderUserId })
            .IsUnique();

        builder.HasIndex(login => login.UserId);

        builder.HasOne(login => login.User)
            .WithMany(user => user.ExternalLogins)
            .HasForeignKey(login => login.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
