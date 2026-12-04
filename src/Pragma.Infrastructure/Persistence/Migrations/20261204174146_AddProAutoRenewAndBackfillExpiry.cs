using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pragma.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProAutoRenewAndBackfillExpiry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AutoRenew",
                table: "AspNetUsers",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_AutoRenew_ProExpiresAtUtc",
                table: "AspNetUsers",
                columns: new[] { "AutoRenew", "ProExpiresAtUtc" });

            if (migrationBuilder.IsSqlServer())
            {
                migrationBuilder.Sql(@"
UPDATE [AspNetUsers]
SET [ProExpiresAtUtc] = DATEADD(MONTH, 1, GETUTCDATE()),
    [AutoRenew] = 1
WHERE [IsPro] = 1 AND [ProExpiresAtUtc] IS NULL;

UPDATE [AspNetUsers]
SET [AutoRenew] = 1
WHERE [IsPro] = 1 AND [ProExpiresAtUtc] IS NOT NULL AND [ProExpiresAtUtc] > GETUTCDATE();");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_AutoRenew_ProExpiresAtUtc",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "AutoRenew",
                table: "AspNetUsers");
        }
    }
}
