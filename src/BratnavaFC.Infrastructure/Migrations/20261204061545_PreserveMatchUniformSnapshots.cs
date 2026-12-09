using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BratnavaFC.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PreserveMatchUniformSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TeamAColorHexSnapshot",
                table: "Matches",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TeamAColorNameSnapshot",
                table: "Matches",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TeamBColorHexSnapshot",
                table: "Matches",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TeamBColorNameSnapshot",
                table: "Matches",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ColorHexSnapshot",
                table: "ChampionshipTeams",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ColorNameSnapshot",
                table: "ChampionshipTeams",
                type: "text",
                nullable: true);

            // Os cadastros atuais são a única referência disponível para jogos anteriores.
            migrationBuilder.Sql("""
                UPDATE "Matches" AS m SET "TeamAColorNameSnapshot" = c."Name", "TeamAColorHexSnapshot" = c."HexValue"
                FROM "TeamColors" AS c WHERE m."TeamAColorId" = c."Id";
                UPDATE "Matches" AS m SET "TeamBColorNameSnapshot" = c."Name", "TeamBColorHexSnapshot" = c."HexValue"
                FROM "TeamColors" AS c WHERE m."TeamBColorId" = c."Id";
                UPDATE "ChampionshipTeams" AS t SET "ColorNameSnapshot" = c."Name", "ColorHexSnapshot" = c."HexValue"
                FROM "TeamColors" AS c WHERE t."ColorId" = c."Id";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TeamAColorHexSnapshot",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "TeamAColorNameSnapshot",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "TeamBColorHexSnapshot",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "TeamBColorNameSnapshot",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "ColorHexSnapshot",
                table: "ChampionshipTeams");

            migrationBuilder.DropColumn(
                name: "ColorNameSnapshot",
                table: "ChampionshipTeams");
        }
    }
}
