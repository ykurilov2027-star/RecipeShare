using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RecipeShare.Migrations
{
    /// <inheritdoc />
    public partial class AddRecipeQueryIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Recipes_CategoryId",
                table: "Recipes");

            migrationBuilder.CreateIndex(
                name: "IX_Recipes_CategoryId_CookingTimeInMinutes_Id",
                table: "Recipes",
                columns: new[] { "CategoryId", "CookingTimeInMinutes", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Recipes_CategoryId_Title_Id",
                table: "Recipes",
                columns: new[] { "CategoryId", "Title", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Recipes_CookingTimeInMinutes_Id",
                table: "Recipes",
                columns: new[] { "CookingTimeInMinutes", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Recipes_Title_Id",
                table: "Recipes",
                columns: new[] { "Title", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Recipes_CategoryId_CookingTimeInMinutes_Id",
                table: "Recipes");

            migrationBuilder.DropIndex(
                name: "IX_Recipes_CategoryId_Title_Id",
                table: "Recipes");

            migrationBuilder.DropIndex(
                name: "IX_Recipes_CookingTimeInMinutes_Id",
                table: "Recipes");

            migrationBuilder.DropIndex(
                name: "IX_Recipes_Title_Id",
                table: "Recipes");

            migrationBuilder.CreateIndex(
                name: "IX_Recipes_CategoryId",
                table: "Recipes",
                column: "CategoryId");
        }
    }
}
