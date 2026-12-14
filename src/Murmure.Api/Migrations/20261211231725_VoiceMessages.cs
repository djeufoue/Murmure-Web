using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Murmure.Api.Migrations;

/// <inheritdoc />
public partial class _20261211231725_VoiceMessages : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "AudioBytes",
            table: "Messages",
            type: "int",
            nullable: false,
            defaultValue: 0
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "AudioBytes", table: "Messages");
    }
}
