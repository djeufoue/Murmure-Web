using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Murmure.Api.Migrations;

/// <inheritdoc />
public partial class _20261212210832_PasswordLogin : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Purpose",
            table: "Challenges",
            type: "nvarchar(16)",
            maxLength: 16,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "FailedLogins",
            table: "Accounts",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "LoginBlockedUntil",
            table: "Accounts",
            type: "datetimeoffset",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PasswordHash",
            table: "Accounts",
            type: "nvarchar(512)",
            maxLength: 512,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Purpose",
            table: "Challenges");

        migrationBuilder.DropColumn(
            name: "FailedLogins",
            table: "Accounts");

        migrationBuilder.DropColumn(
            name: "LoginBlockedUntil",
            table: "Accounts");

        migrationBuilder.DropColumn(
            name: "PasswordHash",
            table: "Accounts");
    }
}
