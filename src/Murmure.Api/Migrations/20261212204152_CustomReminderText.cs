using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Murmure.Api.Migrations;

/// <inheritdoc />
public partial class _20261212204152_CustomReminderText : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ReminderBody",
            table: "Accounts",
            type: "nvarchar(500)",
            maxLength: 500,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "ReminderSubject",
            table: "Accounts",
            type: "nvarchar(100)",
            maxLength: 100,
            nullable: false,
            defaultValue: "Actualités");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ReminderBody",
            table: "Accounts");

        migrationBuilder.DropColumn(
            name: "ReminderSubject",
            table: "Accounts");
    }
}
