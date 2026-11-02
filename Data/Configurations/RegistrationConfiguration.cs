using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RecipeShare.Models;

namespace RecipeShare.Data.Configurations;

public sealed class RegistrationConfiguration : IEntityTypeConfiguration<Registration>
{
    public void Configure(EntityTypeBuilder<Registration> builder)
    {
        builder.ToTable("Registrations");

        builder.HasKey(registration => registration.Id);

        builder.Property(registration => registration.AttendeeName)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(registration => registration.AttendeeEmail)
            .HasMaxLength(320)
            .UseCollation("NOCASE")
            .IsRequired();

        builder.Property(registration => registration.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(registration => registration.RegisteredAt)
            .IsRequired();

        builder.HasIndex(registration => registration.RecipeId);

        builder.HasIndex(registration => new { registration.RecipeId, registration.AttendeeEmail })
            .IsUnique();

        builder.HasOne(registration => registration.Recipe)
            .WithMany(recipe => recipe.Registrations)
            .HasForeignKey(registration => registration.RecipeId)
            .OnDelete(DeleteBehavior.Cascade)
            .IsRequired();
    }
}
