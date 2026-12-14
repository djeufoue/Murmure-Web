using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Murmure.Api.Migrations;

/// <inheritdoc />
public partial class _20261211233357_MessageReactionsAndPlayed : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "PlayedAt",
            table: "Messages",
            type: "datetimeoffset",
            nullable: true
        );

        migrationBuilder.CreateTable(
            name: "MessageReactions",
            columns: table => new
            {
                MessageId = table.Column<string>(
                    type: "nvarchar(450)",
                    maxLength: 450,
                    nullable: false
                ),
                UserId = table.Column<string>(type: "nvarchar(36)", maxLength: 36, nullable: false),
                Ciphertext = table.Column<string>(type: "nvarchar(max)", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MessageReactions", x => new { x.MessageId, x.UserId });
                table.ForeignKey(
                    name: "FK_MessageReactions_Messages_MessageId",
                    column: x => x.MessageId,
                    principalTable: "Messages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade
                );
            }
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "MessageReactions");

        migrationBuilder.DropColumn(name: "PlayedAt", table: "Messages");
    }
}
