using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RecipeShare.Migrations
{
    /// <inheritdoc />
    public partial class AddRefreshTokens : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            var isNpgsql = migrationBuilder.ActiveProvider.Contains(
                "Npgsql",
                StringComparison.Ordinal);

            migrationBuilder.CreateTable(
                name: "RefreshTokens",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: isNpgsql ? "uuid" : "TEXT", nullable: false),
                    TokenHash = table.Column<string>(type: isNpgsql ? "character varying(64)" : "TEXT", maxLength: 64, nullable: false),
                    UserId = table.Column<int>(type: isNpgsql ? "integer" : "INTEGER", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: isNpgsql ? "timestamp with time zone" : "TEXT", nullable: false),
                    IsRevoked = table.Column<bool>(type: isNpgsql ? "boolean" : "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: isNpgsql ? "timestamp with time zone" : "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RefreshTokens", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RefreshTokens_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_TokenHash",
                table: "RefreshTokens",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_UserId",
                table: "RefreshTokens",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RefreshTokens");
        }
    }
}
