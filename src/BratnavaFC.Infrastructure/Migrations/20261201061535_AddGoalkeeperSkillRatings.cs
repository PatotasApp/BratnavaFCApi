using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BratnavaFC.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddGoalkeeperSkillRatings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(name: "FootworkRating", table: "Players", type: "integer", nullable: true);
            migrationBuilder.AddColumn<int>(name: "ReflexRating", table: "Players", type: "integer", nullable: true);
            migrationBuilder.AddColumn<int>(name: "PositioningRating", table: "Players", type: "integer", nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "FootworkRating", table: "Players");
            migrationBuilder.DropColumn(name: "ReflexRating", table: "Players");
            migrationBuilder.DropColumn(name: "PositioningRating", table: "Players");
        }
    }
}
