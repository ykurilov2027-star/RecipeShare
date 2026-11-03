using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RecipeShare.Migrations
{
    /// <inheritdoc />
    public partial class EnforceUniqueRecipeRegistrationEmail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            if (!migrationBuilder.ActiveProvider.Contains("Npgsql", StringComparison.Ordinal))
            {
                migrationBuilder.AlterColumn<string>(
                    name: "AttendeeEmail",
                    table: "Registrations",
                    type: "TEXT",
                    maxLength: 320,
                    nullable: false,
                    collation: "NOCASE",
                    oldClrType: typeof(string),
                    oldType: "TEXT",
                    oldMaxLength: 320);
            }

            migrationBuilder.CreateIndex(
                name: "IX_Registrations_RecipeId_AttendeeEmail",
                table: "Registrations",
                columns: new[] { "RecipeId", "AttendeeEmail" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Registrations_RecipeId_AttendeeEmail",
                table: "Registrations");

            if (!migrationBuilder.ActiveProvider.Contains("Npgsql", StringComparison.Ordinal))
            {
                migrationBuilder.AlterColumn<string>(
                    name: "AttendeeEmail",
                    table: "Registrations",
                    type: "TEXT",
                    maxLength: 320,
                    nullable: false,
                    oldClrType: typeof(string),
                    oldType: "TEXT",
                    oldMaxLength: 320,
                    oldCollation: "NOCASE");
            }
        }
    }
}
