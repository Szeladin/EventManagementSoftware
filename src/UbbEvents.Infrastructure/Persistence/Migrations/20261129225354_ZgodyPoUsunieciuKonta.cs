using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UbbEvents.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ZgodyPoUsunieciuKonta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Consents_Accounts_UserId",
                table: "Consents");

            migrationBuilder.AlterColumn<string>(
                name: "UserId",
                table: "Consents",
                type: "nvarchar(450)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(450)");

            migrationBuilder.AddForeignKey(
                name: "FK_Consents_Accounts_UserId",
                table: "Consents",
                column: "UserId",
                principalTable: "Accounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Consents_Accounts_UserId",
                table: "Consents");

            migrationBuilder.AlterColumn<string>(
                name: "UserId",
                table: "Consents",
                type: "nvarchar(450)",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(450)",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Consents_Accounts_UserId",
                table: "Consents",
                column: "UserId",
                principalTable: "Accounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
