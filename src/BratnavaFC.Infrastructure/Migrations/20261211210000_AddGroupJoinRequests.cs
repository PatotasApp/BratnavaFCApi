using System;
using BratnavaFC.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace BratnavaFC.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261211210000_AddGroupJoinRequests")]
public partial class AddGroupJoinRequests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GroupJoinRequests",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                Status = table.Column<short>(type: "smallint", nullable: false),
                ApprovedAs = table.Column<short>(type: "smallint", nullable: true),
                DecidedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                CreateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GroupJoinRequests", x => x.Id);
                table.ForeignKey("FK_GroupJoinRequests_Groups_GroupId", x => x.GroupId, "Groups", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_GroupJoinRequests_Users_UserId", x => x.UserId, "Users", "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_GroupJoinRequests_GroupId_UserId", "GroupJoinRequests", new[] { "GroupId", "UserId" }, unique: true, filter: "\"Status\" = 1");
        migrationBuilder.CreateIndex("IX_GroupJoinRequests_UserId_Status", "GroupJoinRequests", new[] { "UserId", "Status" });
    }
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("GroupJoinRequests");
}
