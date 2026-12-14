using BratnavaFC.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BratnavaFC.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261210180000_RetrospectivePerGroup")]
public sealed class RetrospectivePerGroup : Migration
{
    protected override void Up(MigrationBuilder builder) => builder.AddColumn<bool>(name: "RetrospectiveEnabled", table: "Groups", type: "boolean", nullable: false, defaultValue: false);
    protected override void Down(MigrationBuilder builder) => builder.DropColumn(name: "RetrospectiveEnabled", table: "Groups");
}
