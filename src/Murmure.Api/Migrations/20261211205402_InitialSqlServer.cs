using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Murmure.Api.Migrations;

/// <inheritdoc />
public partial class _20261211205402_InitialSqlServer : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Accounts",
            columns: table => new
            {
                Id = table.Column<string>(type: "nvarchar(450)", nullable: false),
                Email = table.Column<string>(
                    type: "nvarchar(254)",
                    maxLength: 254,
                    nullable: false
                ),
                Handle = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                DisplayName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                PublicKey = table.Column<string>(type: "nvarchar(max)", nullable: false),
                KeyBackup = table.Column<string>(type: "nvarchar(max)", nullable: false),
                CreatedAt = table.Column<long>(type: "bigint", nullable: false),
                BackupAt = table.Column<long>(type: "bigint", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Accounts", x => x.Id);
            }
        );

        migrationBuilder.CreateTable(
            name: "Challenges",
            columns: table => new
            {
                Id = table.Column<string>(type: "nvarchar(450)", nullable: false),
                Email = table.Column<string>(type: "nvarchar(max)", nullable: false),
                CodeHash = table.Column<string>(type: "nvarchar(max)", nullable: false),
                CreatedAt = table.Column<long>(type: "bigint", nullable: false),
                ExpiresAt = table.Column<long>(type: "bigint", nullable: false),
                Attempts = table.Column<int>(type: "int", nullable: false),
                Used = table.Column<bool>(type: "bit", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Challenges", x => x.Id);
            }
        );

        migrationBuilder.CreateTable(
            name: "Conversations",
            columns: table => new
            {
                Id = table.Column<string>(type: "nvarchar(450)", nullable: false),
                A = table.Column<string>(type: "nvarchar(max)", nullable: false),
                B = table.Column<string>(type: "nvarchar(max)", nullable: false),
                Pair = table.Column<string>(type: "nvarchar(73)", maxLength: 73, nullable: false),
                CreatedAt = table.Column<long>(type: "bigint", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Conversations", x => x.Id);
            }
        );

        migrationBuilder.CreateTable(
            name: "PairRequests",
            columns: table => new
            {
                Id = table.Column<string>(type: "nvarchar(450)", nullable: false),
                UserId = table.Column<string>(type: "nvarchar(max)", nullable: false),
                SessionId = table.Column<string>(type: "nvarchar(max)", nullable: false),
                PublicKey = table.Column<string>(type: "nvarchar(max)", nullable: false),
                Envelope = table.Column<string>(type: "nvarchar(max)", nullable: false),
                ExpiresAt = table.Column<long>(type: "bigint", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PairRequests", x => x.Id);
            }
        );

        migrationBuilder.CreateTable(
            name: "Sessions",
            columns: table => new
            {
                Id = table.Column<string>(type: "nvarchar(450)", nullable: false),
                UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                TokenHash = table.Column<string>(
                    type: "nvarchar(64)",
                    maxLength: 64,
                    nullable: false
                ),
                Label = table.Column<string>(type: "nvarchar(max)", nullable: false),
                CreatedAt = table.Column<long>(type: "bigint", nullable: false),
                RenewedAt = table.Column<long>(type: "bigint", nullable: false),
                ExpiresAt = table.Column<long>(type: "bigint", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Sessions", x => x.Id);
                table.ForeignKey(
                    name: "FK_Sessions_Accounts_UserId",
                    column: x => x.UserId,
                    principalTable: "Accounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade
                );
            }
        );

        migrationBuilder.CreateTable(
            name: "Messages",
            columns: table => new
            {
                Id = table.Column<string>(type: "nvarchar(450)", nullable: false),
                ConversationId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                SenderId = table.Column<string>(type: "nvarchar(max)", nullable: false),
                Ciphertext = table.Column<string>(type: "nvarchar(max)", nullable: false),
                CreatedAt = table.Column<long>(type: "bigint", nullable: false),
                EditedAt = table.Column<long>(type: "bigint", nullable: true),
                Revision = table.Column<int>(type: "int", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Messages", x => x.Id);
                table.ForeignKey(
                    name: "FK_Messages_Conversations_ConversationId",
                    column: x => x.ConversationId,
                    principalTable: "Conversations",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade
                );
            }
        );

        migrationBuilder.CreateIndex(
            name: "IX_Accounts_Email",
            table: "Accounts",
            column: "Email",
            unique: true
        );

        migrationBuilder.CreateIndex(
            name: "IX_Accounts_Handle",
            table: "Accounts",
            column: "Handle",
            unique: true
        );

        migrationBuilder.CreateIndex(
            name: "IX_Conversations_Pair",
            table: "Conversations",
            column: "Pair",
            unique: true
        );

        migrationBuilder.CreateIndex(
            name: "IX_Messages_ConversationId_CreatedAt",
            table: "Messages",
            columns: new[] { "ConversationId", "CreatedAt" }
        );

        migrationBuilder.CreateIndex(
            name: "IX_Sessions_TokenHash",
            table: "Sessions",
            column: "TokenHash",
            unique: true
        );

        migrationBuilder.CreateIndex(
            name: "IX_Sessions_UserId",
            table: "Sessions",
            column: "UserId"
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "Challenges");

        migrationBuilder.DropTable(name: "Messages");

        migrationBuilder.DropTable(name: "PairRequests");

        migrationBuilder.DropTable(name: "Sessions");

        migrationBuilder.DropTable(name: "Conversations");

        migrationBuilder.DropTable(name: "Accounts");
    }
}
