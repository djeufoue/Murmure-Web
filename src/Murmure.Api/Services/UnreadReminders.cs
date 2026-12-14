using Microsoft.EntityFrameworkCore;

namespace Murmure.Api.Services;

public sealed class UnreadReminders(
    IServiceScopeFactory scopes,
    VerificationEmail email,
    ILogger<UnreadReminders> logger
) : BackgroundService
{
    public static IQueryable<Account> Due(
        IQueryable<Account> accounts,
        IQueryable<Conversation> conversations,
        IQueryable<ChatMessage> messages,
        DateTimeOffset now
    )
    {
        return accounts.Where(account =>
            account.ReminderEnabled
            && (
                from conversation in conversations
                join message in messages on conversation.Id equals message.ConversationId
                where
                    conversation.Status == "Accepted"
                    && (
                        (conversation.A == account.Id && conversation.B == message.SenderId)
                        || (conversation.B == account.Id && conversation.A == message.SenderId)
                    )
                    && message.RecipientVersion == account.KeyVersion
                    && message.DeletedAt == null
                    && message.ReadAt == null
                    && (
                        account.ReminderThrough == null
                        || message.CreatedAt > account.ReminderThrough
                    )
                    && message.CreatedAt.AddHours(account.ReminderHours) <= now
                select message.Id
            ).Any()
        );
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (email.IsDemo)
        {
            return;
        }
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var now = Security.UtcNow;
                var due = Due(database.Accounts, database.Conversations, database.Messages, now);
                var recipients = await due.Select(x => new { x.Id, x.Email })
                    .ToListAsync(stoppingToken);
                foreach (var recipient in recipients)
                {
                    // Recheck receipts, blocks and preferences atomically. One notice covers the current batch.
                    var through = Security.UtcNow;
                    var claimed = await due.Where(x =>
                            x.Id == recipient.Id && x.Email == recipient.Email
                        )
                        .ExecuteUpdateAsync(
                            update => update.SetProperty(x => x.ReminderThrough, through),
                            stoppingToken
                        );
                    if (claimed == 1)
                    {
                        try
                        {
                            // Read the latest saved wording only for the account that claimed this batch.
                            var reminder = await database
                                .Accounts.Where(x =>
                                    x.Id == recipient.Id
                                    && x.Email == recipient.Email
                                    && x.ReminderEnabled
                                    && x.ReminderThrough == through
                                )
                                .Select(x => new { x.ReminderSubject, x.ReminderBody })
                                .SingleOrDefaultAsync(stoppingToken);

                            if (reminder is not null)
                            {
                                await email.SendReminderAsync(
                                    recipient.Email,
                                    reminder.ReminderSubject,
                                    reminder.ReminderBody,
                                    stoppingToken
                                );
                            }
                        }
                        catch (Exception) when (!stoppingToken.IsCancellationRequested)
                        {
                            logger.LogWarning(
                                "Envoi du rappel impossible. Lot déjà réservé, pas de renvoi automatique."
                            );
                        }
                    }
                }
            }
            catch (Exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Vérification des rappels indisponible.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
