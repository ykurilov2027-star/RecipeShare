using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RecipeShare.Models;

namespace RecipeShare.Data.Configurations;

public sealed class UserRoleAssignmentConfiguration
    : IEntityTypeConfiguration<UserRoleAssignment>
{
    public void Configure(EntityTypeBuilder<UserRoleAssignment> builder)
    {
        builder.ToTable("UserRoles");
        builder.HasKey(assignment => new { assignment.UserId, assignment.Role });
        builder.Property(assignment => assignment.Role)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();
    }
}
