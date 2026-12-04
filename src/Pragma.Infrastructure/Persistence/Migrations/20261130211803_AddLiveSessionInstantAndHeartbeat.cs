using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pragma.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLiveSessionInstantAndHeartbeat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LiveSessions_CohortId",
                table: "LiveSessions");

            migrationBuilder.AddColumn<DateTime>(
                name: "EndedAtUtc",
                table: "LiveSessions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsInstant",
                table: "LiveSessions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastHeartbeatUtc",
                table: "LiveSessions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StartedAtUtc",
                table: "LiveSessions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_LiveSessions_CohortId_ActiveLive",
                table: "LiveSessions",
                column: "CohortId",
                unique: true,
                filter: "[Status] = 2 AND [IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LiveSessions_CohortId_ActiveLive",
                table: "LiveSessions");

            migrationBuilder.DropColumn(
                name: "EndedAtUtc",
                table: "LiveSessions");

            migrationBuilder.DropColumn(
                name: "IsInstant",
                table: "LiveSessions");

            migrationBuilder.DropColumn(
                name: "LastHeartbeatUtc",
                table: "LiveSessions");

            migrationBuilder.DropColumn(
                name: "StartedAtUtc",
                table: "LiveSessions");

            migrationBuilder.CreateIndex(
                name: "IX_LiveSessions_CohortId",
                table: "LiveSessions",
                column: "CohortId");
        }
    }
}
