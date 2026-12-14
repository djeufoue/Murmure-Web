using Microsoft.EntityFrameworkCore;
using Murmure.Api.Models;

namespace Murmure.Api.Data;

public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : DbContext(options)
{
    public DbSet<MessageReaction> MessageReactions => Set<MessageReaction>();
    public DbSet<PreviousKey> PreviousKeys => Set<PreviousKey>();

    public IQueryable<ChatMessage> VisibleMessages(string userId) =>
        from message in Messages
        join conversation in Conversations on message.ConversationId equals conversation.Id
        from account in Accounts
        where
            account.Id == userId
            && (conversation.A == userId || conversation.B == userId)
            && (message.SenderId == userId ? message.SenderVersion : message.RecipientVersion)
                == account.KeyVersion
        select message;

    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<LoginChallenge> Challenges => Set<LoginChallenge>();
    public DbSet<DeviceSession> Sessions => Set<DeviceSession>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<CallRecord> CallRecords => Set<CallRecord>();

    public IQueryable<CallRecord> VisibleCalls(string userId) =>
        from record in CallRecords
        join chat in Conversations on record.ConversationId equals chat.Id
        from account in Accounts
        where
            account.Id == userId
            && chat.Status == "Accepted"
            && (chat.A == userId || chat.B == userId)
            && (record.CallerId == userId ? record.CallerVersion : record.ReceiverVersion)
                == account.KeyVersion
        select record;

    public DbSet<ChatMessage> Messages => Set<ChatMessage>();
    public DbSet<PairRequest> PairRequests => Set<PairRequest>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<CallRecord>().Property(c => c.ConversationId).HasMaxLength(450);
        b.Entity<CallRecord>().Property(c => c.CallerId).HasMaxLength(36);
        b.Entity<CallRecord>().Property(c => c.Outcome).HasMaxLength(12);
        b.Entity<CallRecord>()
            .HasOne<Conversation>()
            .WithMany()
            .HasForeignKey(c => c.ConversationId);
        b.Entity<CallRecord>()
            .HasIndex(c => new
            {
                c.ConversationId,
                c.CreatedAt,
                c.Id,
            });
        b.Entity<PreviousKey>().HasKey(key => new { key.UserId, key.Version });
        b.Entity<PreviousKey>().Property(key => key.UserId).HasMaxLength(36);
        b.Entity<Account>().Property(account => account.KeyVersion).IsConcurrencyToken();
        b.Entity<LoginChallenge>().Property(challenge => challenge.SessionId).HasMaxLength(36);
        b.Entity<MessageReaction>().HasKey(reaction => new { reaction.MessageId, reaction.UserId });
        b.Entity<MessageReaction>().Property(reaction => reaction.MessageId).HasMaxLength(450);
        b.Entity<MessageReaction>().Property(reaction => reaction.UserId).HasMaxLength(36);
        b.Entity<ChatMessage>()
            .HasMany(message => message.Reactions)
            .WithOne()
            .HasForeignKey(reaction => reaction.MessageId);
        b.Entity<Account>()
            .Property(x => x.ReminderSubject)
            .HasMaxLength(100)
            .HasDefaultValue(Account.DefaultReminderSubject);
        b.Entity<Account>().Property(x => x.ReminderBody).HasMaxLength(500).HasDefaultValue("");
        b.Entity<Account>().Property(x => x.ReminderHours).HasDefaultValue(2);
        b.Entity<Account>().Property(x => x.PasswordHash).HasMaxLength(512);
        b.Entity<LoginChallenge>().Property(x => x.Purpose).HasMaxLength(16);
        b.Entity<LoginChallenge>().Property(x => x.Used).IsConcurrencyToken();
        b.Entity<LoginChallenge>().Property(x => x.Attempts).IsConcurrencyToken();
        b.Entity<Account>().Property(x => x.Email).HasMaxLength(254);
        b.Entity<Account>().Property(x => x.Handle).HasMaxLength(64);
        b.Entity<DeviceSession>().Property(x => x.TokenHash).HasMaxLength(64);
        b.Entity<Conversation>().Property(x => x.Pair).HasMaxLength(73);
        b.Entity<Account>().HasIndex(x => x.Email).IsUnique();
        b.Entity<Account>().HasIndex(x => x.Handle).IsUnique();
        b.Entity<DeviceSession>().HasIndex(x => x.TokenHash).IsUnique();
        b.Entity<Conversation>().HasIndex(x => x.Pair).IsUnique();
        b.Entity<ChatMessage>().HasIndex(x => new { x.ConversationId, x.CreatedAt });
        b.Entity<ChatMessage>().Property(x => x.Revision).IsConcurrencyToken();
        b.Entity<ChatMessage>()
            .HasOne<Conversation>()
            .WithMany()
            .HasForeignKey(x => x.ConversationId);
        b.Entity<DeviceSession>().HasOne<Account>().WithMany().HasForeignKey(x => x.UserId);
    }
}
