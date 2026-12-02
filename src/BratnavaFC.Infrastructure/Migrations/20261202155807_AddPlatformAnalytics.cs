using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BratnavaFC.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPlatformAnalytics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PlatformAccountDeletions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformAccountDeletions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PlatformAnalyticsCoverage",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformAnalyticsCoverage", x => x.Id);
                });

            migrationBuilder.Sql("INSERT INTO \"PlatformAnalyticsCoverage\" (\"Id\", \"StartedAt\") VALUES (1, CURRENT_TIMESTAMP)");

            migrationBuilder.CreateTable(
                name: "PlatformUserActivity",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    LastSeenAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformUserActivity", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_PlatformUserActivity_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformAccountDeletions_DeletedAt",
                table: "PlatformAccountDeletions",
                column: "DeletedAt");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformUserActivity_LastSeenAt",
                table: "PlatformUserActivity",
                column: "LastSeenAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PlatformAccountDeletions");

            migrationBuilder.DropTable(
                name: "PlatformAnalyticsCoverage");

            migrationBuilder.DropTable(
                name: "PlatformUserActivity");
        }
    }
}
