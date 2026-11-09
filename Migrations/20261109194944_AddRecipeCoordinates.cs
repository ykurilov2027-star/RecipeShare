using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RecipeShare.Migrations
{
    /// <inheritdoc />
    public partial class AddRecipeCoordinates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            var floatingPointType = migrationBuilder.ActiveProvider.Contains(
                "Npgsql",
                StringComparison.Ordinal)
                ? "double precision"
                : "REAL";

            migrationBuilder.AddColumn<double>(
                name: "Latitude",
                table: "Recipes",
                type: floatingPointType,
                precision: 10,
                scale: 7,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Location",
                table: "Recipes",
                type: "TEXT",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Longitude",
                table: "Recipes",
                type: floatingPointType,
                precision: 10,
                scale: 7,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Latitude",
                table: "Recipes");

            migrationBuilder.DropColumn(
                name: "Location",
                table: "Recipes");

            migrationBuilder.DropColumn(
                name: "Longitude",
                table: "Recipes");

        }
    }
}
