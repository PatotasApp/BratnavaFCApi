using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BratnavaFC.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PreserveQuickMatchGoals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "QuickTeamAGoals",
                table: "Matches",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "QuickTeamBGoals",
                table: "Matches",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Antes desta migration os gols rápidos existiam apenas no placar total.
            // Recupera a parcela sem autor subtraindo os gols detalhados, para que
            // editar/adicionar um gol depois do deploy não apague o placar já registrado.
            migrationBuilder.Sql("""
                UPDATE "Matches" AS m
                SET
                    "QuickTeamAGoals" = GREATEST(
                        COALESCE(m."TeamAGoals", 0) - (
                            SELECT COUNT(*)::integer
                            FROM "Goals" AS g
                            INNER JOIN "MatchPlayers" AS mp
                                ON mp."Id" = g."ScorerMatchPlayerId"
                            WHERE g."MatchId" = m."Id"
                              AND ((NOT g."IsOwnGoal" AND mp."Team" = 1)
                                OR (g."IsOwnGoal" AND mp."Team" = 2))
                        ), 0),
                    "QuickTeamBGoals" = GREATEST(
                        COALESCE(m."TeamBGoals", 0) - (
                            SELECT COUNT(*)::integer
                            FROM "Goals" AS g
                            INNER JOIN "MatchPlayers" AS mp
                                ON mp."Id" = g."ScorerMatchPlayerId"
                            WHERE g."MatchId" = m."Id"
                              AND ((NOT g."IsOwnGoal" AND mp."Team" = 2)
                                OR (g."IsOwnGoal" AND mp."Team" = 1))
                        ), 0);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "QuickTeamAGoals",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "QuickTeamBGoals",
                table: "Matches");
        }
    }
}
