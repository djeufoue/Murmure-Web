using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Murmure.Api.Migrations;

/// <inheritdoc />
public partial class _20261212213824_VaultVersions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "RecipientVersion",
            table: "Messages",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "SenderVersion",
            table: "Messages",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "SessionId",
            table: "Challenges",
            type: "nvarchar(36)",
            maxLength: 36,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "KeyVersion",
            table: "Accounts",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.CreateTable(
            name: "PreviousKeys",
            columns: table => new
            {
                UserId = table.Column<string>(type: "nvarchar(36)", maxLength: 36, nullable: false),
                Version = table.Column<int>(type: "int", nullable: false),
                PublicKey = table.Column<string>(type: "nvarchar(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PreviousKeys", x => new { x.UserId, x.Version });
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PreviousKeys");

        migrationBuilder.DropColumn(
            name: "RecipientVersion",
            table: "Messages");

        migrationBuilder.DropColumn(
            name: "SenderVersion",
            table: "Messages");

        migrationBuilder.DropColumn(
            name: "SessionId",
            table: "Challenges");

        migrationBuilder.DropColumn(
            name: "KeyVersion",
            table: "Accounts");
    }
}
