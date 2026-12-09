using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BratnavaFC.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EventChargeBreakdown : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "EventId",
                table: "ExtraCharges",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "EventGuestCount",
                table: "ExtraChargePayments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "EventIncludesPlayer",
                table: "ExtraChargePayments",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "EventUnitAmount",
                table: "ExtraChargePayments",
                type: "numeric",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EventId",
                table: "ExtraCharges");

            migrationBuilder.DropColumn(
                name: "EventGuestCount",
                table: "ExtraChargePayments");

            migrationBuilder.DropColumn(
                name: "EventIncludesPlayer",
                table: "ExtraChargePayments");

            migrationBuilder.DropColumn(
                name: "EventUnitAmount",
                table: "ExtraChargePayments");
        }
    }
}
