using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Murmure.Api.Migrations;

/// <inheritdoc />
public partial class _20261211222301_ConversationConsent : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "BlockedBy",
            table: "Conversations",
            type: "nvarchar(max)",
            nullable: false,
            defaultValue: ""
        );

        migrationBuilder.AddColumn<string>(
            name: "RequestedBy",
            table: "Conversations",
            type: "nvarchar(max)",
            nullable: false,
            defaultValue: ""
        );

        migrationBuilder.AddColumn<string>(
            name: "Status",
            table: "Conversations",
            type: "nvarchar(max)",
            nullable: false,
            defaultValue: ""
        );
        // Existing empty conversations require a fresh request; preserve established histories.
        migrationBuilder.Sql(
            "UPDATE Conversations SET Status = CASE WHEN EXISTS (SELECT 1 FROM Messages WHERE Messages.ConversationId = Conversations.Id) THEN 'Accepted' ELSE 'NotRequested' END"
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "BlockedBy", table: "Conversations");

        migrationBuilder.DropColumn(name: "RequestedBy", table: "Conversations");

        migrationBuilder.DropColumn(name: "Status", table: "Conversations");
    }
}
