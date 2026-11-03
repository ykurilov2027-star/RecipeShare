using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RecipeShare.Data;

#nullable disable

namespace RecipeShare.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261102135649_AddRecipeCoverImage")]
public partial class AddRecipeCoverImage : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "CoverImagePath",
            table: "Recipes",
            type: "character varying(255)",
            maxLength: 255,
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "CoverImagePath",
            table: "Recipes");
    }
}
