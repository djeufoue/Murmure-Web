using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Murmure.Api.Migrations;

/// <inheritdoc />
public partial class _20261212201725_RemindersAndAttachments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "AttachmentBytes",
            table: "Messages",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<bool>(
            name: "ReminderEnabled",
            table: "Accounts",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "ReminderHours",
            table: "Accounts",
            type: "int",
            nullable: false,
            defaultValue: 2);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "ReminderThrough",
            table: "Accounts",
            type: "datetimeoffset",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "AttachmentBytes",
            table: "Messages");

        migrationBuilder.DropColumn(
            name: "ReminderEnabled",
            table: "Accounts");

        migrationBuilder.DropColumn(
            name: "ReminderHours",
            table: "Accounts");

        migrationBuilder.DropColumn(
            name: "ReminderThrough",
            table: "Accounts");
    }
}
