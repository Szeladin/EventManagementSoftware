using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UbbEvents.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KontaDomeny : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Consents_AspNetUsers_UserId",
                table: "Consents");

            migrationBuilder.DropForeignKey(
                name: "FK_CoordinatorScopes_AspNetUsers_UserId",
                table: "CoordinatorScopes");

            migrationBuilder.DropForeignKey(
                name: "FK_Offers_AspNetUsers_AuthorId",
                table: "Offers");

            migrationBuilder.CreateTable(
                name: "Accounts",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    FirstName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    LastName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Language = table.Column<string>(type: "nvarchar(2)", maxLength: 2, nullable: false),
                    IsBlocked = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LastLoginAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    InactivityWarnedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Accounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Accounts_AspNetUsers_Id",
                        column: x => x.Id,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Dane osoby przechodzą do Accounts, zanim kolumny znikną z AspNetUsers (R332).
            migrationBuilder.Sql(
                """
                INSERT INTO [Accounts] ([Id], [FirstName], [LastName], [Language], [IsBlocked], [CreatedAt], [LastLoginAt], [InactivityWarnedAt])
                SELECT [Id], [FirstName], [LastName], [PreferredLanguage], [IsBlocked], [CreatedAt], [LastLoginAt], [InactivityWarnedAt]
                FROM [AspNetUsers];
                """);

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "FirstName",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "InactivityWarnedAt",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "IsBlocked",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "LastLoginAt",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "LastName",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "PreferredLanguage",
                table: "AspNetUsers");

            migrationBuilder.AddForeignKey(
                name: "FK_Consents_Accounts_UserId",
                table: "Consents",
                column: "UserId",
                principalTable: "Accounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_CoordinatorScopes_Accounts_UserId",
                table: "CoordinatorScopes",
                column: "UserId",
                principalTable: "Accounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Offers_Accounts_AuthorId",
                table: "Offers",
                column: "AuthorId",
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

            migrationBuilder.DropForeignKey(
                name: "FK_CoordinatorScopes_Accounts_UserId",
                table: "CoordinatorScopes");

            migrationBuilder.DropForeignKey(
                name: "FK_Offers_Accounts_AuthorId",
                table: "Offers");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "AspNetUsers",
                type: "datetimeoffset",
                nullable: false,
                defaultValueSql: "SYSDATETIMEOFFSET()");

            migrationBuilder.AddColumn<string>(
                name: "FirstName",
                table: "AspNetUsers",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "InactivityWarnedAt",
                table: "AspNetUsers",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsBlocked",
                table: "AspNetUsers",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastLoginAt",
                table: "AspNetUsers",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastName",
                table: "AspNetUsers",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "PreferredLanguage",
                table: "AspNetUsers",
                type: "nvarchar(2)",
                maxLength: 2,
                nullable: false,
                defaultValue: "");

            // Wycofanie przenosi dane osoby z powrotem, zanim tabela Accounts zniknie.
            migrationBuilder.Sql(
                """
                UPDATE [u]
                SET [FirstName] = [a].[FirstName], [LastName] = [a].[LastName], [PreferredLanguage] = [a].[Language],
                    [IsBlocked] = [a].[IsBlocked], [CreatedAt] = [a].[CreatedAt], [LastLoginAt] = [a].[LastLoginAt],
                    [InactivityWarnedAt] = [a].[InactivityWarnedAt]
                FROM [AspNetUsers] AS [u]
                INNER JOIN [Accounts] AS [a] ON [a].[Id] = [u].[Id];
                """);

            migrationBuilder.DropTable(
                name: "Accounts");

            migrationBuilder.AddForeignKey(
                name: "FK_Consents_AspNetUsers_UserId",
                table: "Consents",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_CoordinatorScopes_AspNetUsers_UserId",
                table: "CoordinatorScopes",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Offers_AspNetUsers_AuthorId",
                table: "Offers",
                column: "AuthorId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }
    }
}
