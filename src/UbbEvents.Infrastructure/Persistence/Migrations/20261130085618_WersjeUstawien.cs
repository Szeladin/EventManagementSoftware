using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UbbEvents.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WersjeUstawien : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "EmailTemplates",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "AppSettings",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "EmailTemplates");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "AppSettings");
        }
    }
}
