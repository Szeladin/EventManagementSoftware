using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UbbEvents.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RezerwacjeKonta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE [Reservations] SET [UserId] = NULL
                WHERE [UserId] IS NOT NULL AND [UserId] NOT IN (SELECT [Id] FROM [Accounts]);
                DELETE FROM [WaitlistEntries]
                WHERE [UserId] IS NOT NULL AND [UserId] NOT IN (SELECT [Id] FROM [Accounts]);
                """);

            migrationBuilder.AddForeignKey(
                name: "FK_Reservations_Accounts_UserId",
                table: "Reservations",
                column: "UserId",
                principalTable: "Accounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_WaitlistEntries_Accounts_UserId",
                table: "WaitlistEntries",
                column: "UserId",
                principalTable: "Accounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Reservations_Accounts_UserId",
                table: "Reservations");

            migrationBuilder.DropForeignKey(
                name: "FK_WaitlistEntries_Accounts_UserId",
                table: "WaitlistEntries");
        }
    }
}
