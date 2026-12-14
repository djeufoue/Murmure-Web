using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Murmure.Api.Migrations;

/// <inheritdoc />
public partial class _20261214070259_CallHistory : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CallRecords",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ConversationId = table.Column<string>(
                    type: "nvarchar(450)",
                    maxLength: 450,
                    nullable: false
                ),
                CallerId = table.Column<string>(
                    type: "nvarchar(36)",
                    maxLength: 36,
                    nullable: false
                ),
                CallerVersion = table.Column<int>(type: "int", nullable: false),
                ReceiverVersion = table.Column<int>(type: "int", nullable: false),
                Video = table.Column<bool>(type: "bit", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Outcome = table.Column<string>(
                    type: "nvarchar(12)",
                    maxLength: 12,
                    nullable: false
                ),
                DurationSeconds = table.Column<int>(type: "int", nullable: false),
                SeenAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CallRecords", x => x.Id);
                table.ForeignKey(
                    name: "FK_CallRecords_Conversations_ConversationId",
                    column: x => x.ConversationId,
                    principalTable: "Conversations",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade
                );
            }
        );

        migrationBuilder.CreateIndex(
            name: "IX_CallRecords_ConversationId_CreatedAt_Id",
            table: "CallRecords",
            columns: new[] { "ConversationId", "CreatedAt", "Id" }
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "CallRecords");
    }
}
