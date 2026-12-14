using BratnavaFC.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BratnavaFC.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261210150000_RecordQuickGoalTimes")]
public sealed class RecordQuickGoalTimes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>(name: "QuickGoalsData", table: "Matches", type: "text", nullable: false, defaultValue: "[]");

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "QuickGoalsData", table: "Matches");
}
