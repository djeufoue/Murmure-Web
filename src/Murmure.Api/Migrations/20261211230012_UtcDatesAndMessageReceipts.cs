using Microsoft.EntityFrameworkCore.Migrations;

namespace Murmure.Api.Migrations;

public partial class _20261211230012_UtcDatesAndMessageReceipts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
DROP INDEX [IX_Messages_ConversationId_CreatedAt] ON [Messages];
ALTER TABLE [Accounts] ADD [CreatedAt_converted] datetimeoffset NULL;
EXEC(N'UPDATE [Accounts] SET [CreatedAt_converted] = DATEADD(second, CAST([CreatedAt] % 86400 AS int), DATEADD(day, CAST([CreatedAt] / 86400 AS int), CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00'')))');
ALTER TABLE [Accounts] DROP COLUMN [CreatedAt];
EXEC sp_rename N'Accounts.CreatedAt_converted', N'CreatedAt', 'COLUMN';
EXEC(N'ALTER TABLE [Accounts] ALTER COLUMN [CreatedAt] datetimeoffset NOT NULL');
ALTER TABLE [Accounts] ADD [BackupAt_converted] datetimeoffset NULL;
EXEC(N'UPDATE [Accounts] SET [BackupAt_converted] = DATEADD(second, CAST([BackupAt] % 86400 AS int), DATEADD(day, CAST([BackupAt] / 86400 AS int), CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00'')))');
ALTER TABLE [Accounts] DROP COLUMN [BackupAt];
EXEC sp_rename N'Accounts.BackupAt_converted', N'BackupAt', 'COLUMN';
EXEC(N'ALTER TABLE [Accounts] ALTER COLUMN [BackupAt] datetimeoffset NOT NULL');
ALTER TABLE [Challenges] ADD [CreatedAt_converted] datetimeoffset NULL;
EXEC(N'UPDATE [Challenges] SET [CreatedAt_converted] = DATEADD(second, CAST([CreatedAt] % 86400 AS int), DATEADD(day, CAST([CreatedAt] / 86400 AS int), CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00'')))');
ALTER TABLE [Challenges] DROP COLUMN [CreatedAt];
EXEC sp_rename N'Challenges.CreatedAt_converted', N'CreatedAt', 'COLUMN';
EXEC(N'ALTER TABLE [Challenges] ALTER COLUMN [CreatedAt] datetimeoffset NOT NULL');
ALTER TABLE [Challenges] ADD [ExpiresAt_converted] datetimeoffset NULL;
EXEC(N'UPDATE [Challenges] SET [ExpiresAt_converted] = DATEADD(second, CAST([ExpiresAt] % 86400 AS int), DATEADD(day, CAST([ExpiresAt] / 86400 AS int), CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00'')))');
ALTER TABLE [Challenges] DROP COLUMN [ExpiresAt];
EXEC sp_rename N'Challenges.ExpiresAt_converted', N'ExpiresAt', 'COLUMN';
EXEC(N'ALTER TABLE [Challenges] ALTER COLUMN [ExpiresAt] datetimeoffset NOT NULL');
ALTER TABLE [Sessions] ADD [CreatedAt_converted] datetimeoffset NULL;
EXEC(N'UPDATE [Sessions] SET [CreatedAt_converted] = DATEADD(second, CAST([CreatedAt] % 86400 AS int), DATEADD(day, CAST([CreatedAt] / 86400 AS int), CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00'')))');
ALTER TABLE [Sessions] DROP COLUMN [CreatedAt];
EXEC sp_rename N'Sessions.CreatedAt_converted', N'CreatedAt', 'COLUMN';
EXEC(N'ALTER TABLE [Sessions] ALTER COLUMN [CreatedAt] datetimeoffset NOT NULL');
ALTER TABLE [Sessions] ADD [RenewedAt_converted] datetimeoffset NULL;
EXEC(N'UPDATE [Sessions] SET [RenewedAt_converted] = DATEADD(second, CAST([RenewedAt] % 86400 AS int), DATEADD(day, CAST([RenewedAt] / 86400 AS int), CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00'')))');
ALTER TABLE [Sessions] DROP COLUMN [RenewedAt];
EXEC sp_rename N'Sessions.RenewedAt_converted', N'RenewedAt', 'COLUMN';
EXEC(N'ALTER TABLE [Sessions] ALTER COLUMN [RenewedAt] datetimeoffset NOT NULL');
ALTER TABLE [Sessions] ADD [ExpiresAt_converted] datetimeoffset NULL;
EXEC(N'UPDATE [Sessions] SET [ExpiresAt_converted] = DATEADD(second, CAST([ExpiresAt] % 86400 AS int), DATEADD(day, CAST([ExpiresAt] / 86400 AS int), CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00'')))');
ALTER TABLE [Sessions] DROP COLUMN [ExpiresAt];
EXEC sp_rename N'Sessions.ExpiresAt_converted', N'ExpiresAt', 'COLUMN';
EXEC(N'ALTER TABLE [Sessions] ALTER COLUMN [ExpiresAt] datetimeoffset NOT NULL');
ALTER TABLE [Conversations] ADD [CreatedAt_converted] datetimeoffset NULL;
EXEC(N'UPDATE [Conversations] SET [CreatedAt_converted] = DATEADD(second, CAST([CreatedAt] % 86400 AS int), DATEADD(day, CAST([CreatedAt] / 86400 AS int), CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00'')))');
ALTER TABLE [Conversations] DROP COLUMN [CreatedAt];
EXEC sp_rename N'Conversations.CreatedAt_converted', N'CreatedAt', 'COLUMN';
EXEC(N'ALTER TABLE [Conversations] ALTER COLUMN [CreatedAt] datetimeoffset NOT NULL');
ALTER TABLE [Messages] ADD [CreatedAt_converted] datetimeoffset NULL;
EXEC(N'UPDATE [Messages] SET [CreatedAt_converted] = DATEADD(millisecond, CAST([CreatedAt] % 1000 AS int), DATEADD(second, CAST([CreatedAt] / 1000 % 86400 AS int), DATEADD(day, CAST([CreatedAt] / 86400000 AS int), CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00''))))');
ALTER TABLE [Messages] DROP COLUMN [CreatedAt];
EXEC sp_rename N'Messages.CreatedAt_converted', N'CreatedAt', 'COLUMN';
EXEC(N'ALTER TABLE [Messages] ALTER COLUMN [CreatedAt] datetimeoffset NOT NULL');
ALTER TABLE [Messages] ADD [EditedAt_converted] datetimeoffset NULL;
EXEC(N'UPDATE [Messages] SET [EditedAt_converted] = DATEADD(millisecond, CAST([EditedAt] % 1000 AS int), DATEADD(second, CAST([EditedAt] / 1000 % 86400 AS int), DATEADD(day, CAST([EditedAt] / 86400000 AS int), CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00''))))');
ALTER TABLE [Messages] DROP COLUMN [EditedAt];
EXEC sp_rename N'Messages.EditedAt_converted', N'EditedAt', 'COLUMN';
ALTER TABLE [PairRequests] ADD [ExpiresAt_converted] datetimeoffset NULL;
EXEC(N'UPDATE [PairRequests] SET [ExpiresAt_converted] = DATEADD(second, CAST([ExpiresAt] % 86400 AS int), DATEADD(day, CAST([ExpiresAt] / 86400 AS int), CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00'')))');
ALTER TABLE [PairRequests] DROP COLUMN [ExpiresAt];
EXEC sp_rename N'PairRequests.ExpiresAt_converted', N'ExpiresAt', 'COLUMN';
EXEC(N'ALTER TABLE [PairRequests] ALTER COLUMN [ExpiresAt] datetimeoffset NOT NULL');
CREATE INDEX [IX_Messages_ConversationId_CreatedAt] ON [Messages] ([ConversationId], [CreatedAt]);
ALTER TABLE [Messages] ADD [DeliveredAt] datetimeoffset NULL, [ReadAt] datetimeoffset NULL;
"""
        );
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
DROP INDEX [IX_Messages_ConversationId_CreatedAt] ON [Messages];
ALTER TABLE [Accounts] ADD [CreatedAt_converted] bigint NULL;
EXEC(N'UPDATE [Accounts] SET [CreatedAt_converted] = DATEDIFF_BIG(second, CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00''), [CreatedAt])');
ALTER TABLE [Accounts] DROP COLUMN [CreatedAt];
EXEC sp_rename N'Accounts.CreatedAt_converted', N'CreatedAt', 'COLUMN';
EXEC(N'ALTER TABLE [Accounts] ALTER COLUMN [CreatedAt] bigint NOT NULL');
ALTER TABLE [Accounts] ADD [BackupAt_converted] bigint NULL;
EXEC(N'UPDATE [Accounts] SET [BackupAt_converted] = DATEDIFF_BIG(second, CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00''), [BackupAt])');
ALTER TABLE [Accounts] DROP COLUMN [BackupAt];
EXEC sp_rename N'Accounts.BackupAt_converted', N'BackupAt', 'COLUMN';
EXEC(N'ALTER TABLE [Accounts] ALTER COLUMN [BackupAt] bigint NOT NULL');
ALTER TABLE [Challenges] ADD [CreatedAt_converted] bigint NULL;
EXEC(N'UPDATE [Challenges] SET [CreatedAt_converted] = DATEDIFF_BIG(second, CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00''), [CreatedAt])');
ALTER TABLE [Challenges] DROP COLUMN [CreatedAt];
EXEC sp_rename N'Challenges.CreatedAt_converted', N'CreatedAt', 'COLUMN';
EXEC(N'ALTER TABLE [Challenges] ALTER COLUMN [CreatedAt] bigint NOT NULL');
ALTER TABLE [Challenges] ADD [ExpiresAt_converted] bigint NULL;
EXEC(N'UPDATE [Challenges] SET [ExpiresAt_converted] = DATEDIFF_BIG(second, CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00''), [ExpiresAt])');
ALTER TABLE [Challenges] DROP COLUMN [ExpiresAt];
EXEC sp_rename N'Challenges.ExpiresAt_converted', N'ExpiresAt', 'COLUMN';
EXEC(N'ALTER TABLE [Challenges] ALTER COLUMN [ExpiresAt] bigint NOT NULL');
ALTER TABLE [Sessions] ADD [CreatedAt_converted] bigint NULL;
EXEC(N'UPDATE [Sessions] SET [CreatedAt_converted] = DATEDIFF_BIG(second, CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00''), [CreatedAt])');
ALTER TABLE [Sessions] DROP COLUMN [CreatedAt];
EXEC sp_rename N'Sessions.CreatedAt_converted', N'CreatedAt', 'COLUMN';
EXEC(N'ALTER TABLE [Sessions] ALTER COLUMN [CreatedAt] bigint NOT NULL');
ALTER TABLE [Sessions] ADD [RenewedAt_converted] bigint NULL;
EXEC(N'UPDATE [Sessions] SET [RenewedAt_converted] = DATEDIFF_BIG(second, CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00''), [RenewedAt])');
ALTER TABLE [Sessions] DROP COLUMN [RenewedAt];
EXEC sp_rename N'Sessions.RenewedAt_converted', N'RenewedAt', 'COLUMN';
EXEC(N'ALTER TABLE [Sessions] ALTER COLUMN [RenewedAt] bigint NOT NULL');
ALTER TABLE [Sessions] ADD [ExpiresAt_converted] bigint NULL;
EXEC(N'UPDATE [Sessions] SET [ExpiresAt_converted] = DATEDIFF_BIG(second, CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00''), [ExpiresAt])');
ALTER TABLE [Sessions] DROP COLUMN [ExpiresAt];
EXEC sp_rename N'Sessions.ExpiresAt_converted', N'ExpiresAt', 'COLUMN';
EXEC(N'ALTER TABLE [Sessions] ALTER COLUMN [ExpiresAt] bigint NOT NULL');
ALTER TABLE [Conversations] ADD [CreatedAt_converted] bigint NULL;
EXEC(N'UPDATE [Conversations] SET [CreatedAt_converted] = DATEDIFF_BIG(second, CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00''), [CreatedAt])');
ALTER TABLE [Conversations] DROP COLUMN [CreatedAt];
EXEC sp_rename N'Conversations.CreatedAt_converted', N'CreatedAt', 'COLUMN';
EXEC(N'ALTER TABLE [Conversations] ALTER COLUMN [CreatedAt] bigint NOT NULL');
ALTER TABLE [Messages] ADD [CreatedAt_converted] bigint NULL;
EXEC(N'UPDATE [Messages] SET [CreatedAt_converted] = DATEDIFF_BIG(millisecond, CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00''), [CreatedAt])');
ALTER TABLE [Messages] DROP COLUMN [CreatedAt];
EXEC sp_rename N'Messages.CreatedAt_converted', N'CreatedAt', 'COLUMN';
EXEC(N'ALTER TABLE [Messages] ALTER COLUMN [CreatedAt] bigint NOT NULL');
ALTER TABLE [Messages] ADD [EditedAt_converted] bigint NULL;
EXEC(N'UPDATE [Messages] SET [EditedAt_converted] = DATEDIFF_BIG(millisecond, CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00''), [EditedAt])');
ALTER TABLE [Messages] DROP COLUMN [EditedAt];
EXEC sp_rename N'Messages.EditedAt_converted', N'EditedAt', 'COLUMN';
ALTER TABLE [PairRequests] ADD [ExpiresAt_converted] bigint NULL;
EXEC(N'UPDATE [PairRequests] SET [ExpiresAt_converted] = DATEDIFF_BIG(second, CONVERT(datetimeoffset, ''1970-01-01T00:00:00+00:00''), [ExpiresAt])');
ALTER TABLE [PairRequests] DROP COLUMN [ExpiresAt];
EXEC sp_rename N'PairRequests.ExpiresAt_converted', N'ExpiresAt', 'COLUMN';
EXEC(N'ALTER TABLE [PairRequests] ALTER COLUMN [ExpiresAt] bigint NOT NULL');
CREATE INDEX [IX_Messages_ConversationId_CreatedAt] ON [Messages] ([ConversationId], [CreatedAt]);
ALTER TABLE [Messages] DROP COLUMN [DeliveredAt], [ReadAt];
"""
        );
    }
}
