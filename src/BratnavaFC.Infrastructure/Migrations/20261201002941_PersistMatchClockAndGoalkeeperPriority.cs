using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BratnavaFC.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PersistMatchClockAndGoalkeeperPriority : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "GameClockDurationSeconds",
                table: "Matches",
                type: "integer",
                nullable: false,
                defaultValue: 3600);

            migrationBuilder.AddColumn<int>(
                name: "GameClockElapsedSeconds",
                table: "Matches",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "GameClockRunningSinceUtc",
                table: "Matches",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PrioritizeGoalkeepers",
                table: "GroupSettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GameClockDurationSeconds",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "GameClockElapsedSeconds",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "GameClockRunningSinceUtc",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "PrioritizeGoalkeepers",
                table: "GroupSettings");
        }
    }
}
