using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UbbEvents.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KluczeZdjec : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddForeignKey(
                name: "FK_Editions_StoredImages_ImageId",
                table: "Editions",
                column: "ImageId",
                principalTable: "StoredImages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_EducationPaths_StoredImages_ImageId",
                table: "EducationPaths",
                column: "ImageId",
                principalTable: "StoredImages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MainEvents_StoredImages_ImageId",
                table: "MainEvents",
                column: "ImageId",
                principalTable: "StoredImages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Offers_StoredImages_ImageId",
                table: "Offers",
                column: "ImageId",
                principalTable: "StoredImages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Editions_StoredImages_ImageId",
                table: "Editions");

            migrationBuilder.DropForeignKey(
                name: "FK_EducationPaths_StoredImages_ImageId",
                table: "EducationPaths");

            migrationBuilder.DropForeignKey(
                name: "FK_MainEvents_StoredImages_ImageId",
                table: "MainEvents");

            migrationBuilder.DropForeignKey(
                name: "FK_Offers_StoredImages_ImageId",
                table: "Offers");
        }
    }
}
