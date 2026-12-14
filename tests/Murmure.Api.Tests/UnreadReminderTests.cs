using Microsoft.EntityFrameworkCore;
using Murmure.Api.Data;
using Murmure.Api.DTOs;
using Murmure.Api.Models;
using Murmure.Api.Services;
using Xunit;

namespace Murmure.Api.Tests;

public sealed class UnreadReminderTests
{
    private readonly DateTimeOffset now = DateTimeOffset.UtcNow;
    private readonly Account recipient = new() { Id = "alice", ReminderEnabled = true };
    private readonly Conversation conversation = new()
    {
        Id = "chat",
        A = "alice",
        B = "bob",
        Status = "Accepted",
    };

    private ChatMessage Incoming(int minutes) =>
        new()
        {
            ConversationId = "chat",
            SenderId = "bob",
            CreatedAt = now.AddMinutes(-minutes),
        };

    private int Count(params ChatMessage[] messages) =>
        UnreadReminders
            .Due(
                new[] { recipient }.AsQueryable(),
                new[] { conversation }.AsQueryable(),
                messages.AsQueryable(),
                now
            )
            .Count();

    [Fact]
    public void DefaultsArePrivateWithTwoHourDelay()
    {
        var account = new Account();
        Assert.False(account.ReminderEnabled);
        Assert.Equal(2, account.ReminderHours);
        Assert.Equal(0, Count(Incoming(119)));
        Assert.Equal(1, Count(Incoming(120)));
    }

    [Fact]
    public void DefaultEmailHasANeutralSubjectAndNoBody()
    {
        var account = new Account();
        Assert.Equal("Actualités", account.ReminderSubject);
        Assert.Empty(account.ReminderBody);
        Assert.Equal("Informations", VerificationEmail.ReminderSender);
    }

    [Fact]
    public void TextCanBeCustomizedPreservedAndCleared()
    {
        var custom = new ReminderPreferences(true, 2, "  Bulletin  ", "Ligne 1\nLigne 2");
        Assert.True(custom.ValidText());
        custom.ApplyText(recipient);
        new ReminderPreferences(false, 3).ApplyText(recipient);
        Assert.Equal("Bulletin", recipient.ReminderSubject);
        Assert.Equal("Ligne 1\nLigne 2", recipient.ReminderBody);

        new ReminderPreferences(true, 3, "  ", "").ApplyText(recipient);
        Assert.Equal(Account.DefaultReminderSubject, recipient.ReminderSubject);
        Assert.Empty(recipient.ReminderBody);
    }

    [Fact]
    public void RejectsHeaderBreaksAndOversizeText()
    {
        Assert.False(new ReminderPreferences(true, 2, "Test\r\nSuite").ValidText());
        Assert.False(new ReminderPreferences(true, 2, "Test\u2028Suite").ValidText());
        Assert.False(new ReminderPreferences(true, 2, "Test", "\0").ValidText());
        Assert.False(new ReminderPreferences(true, 2, new string('a', 101)).ValidText());
        Assert.False(new ReminderPreferences(true, 2, "Test", new string('a', 501)).ValidText());
        Assert.True(
            new ReminderPreferences(true, 2, new string('a', 100), new string('a', 500)).ValidText()
        );
    }

    [Fact]
    public void DeliveryAloneIsNotReading()
    {
        var message = Incoming(121);
        message.DeliveredAt = now;
        Assert.Equal(1, Count(message));
        message.ReadAt = now;
        Assert.Equal(0, Count(message));
    }

    [Fact]
    public void ExcludesDeletedBlockedOutgoingAndDisabled()
    {
        var message = Incoming(180);
        message.DeletedAt = now;
        Assert.Equal(0, Count(message));
        message.DeletedAt = null;
        message.SenderId = "alice";
        Assert.Equal(0, Count(message));
        message.SenderId = "bob";
        conversation.Status = "Blocked";
        Assert.Equal(0, Count(message));
        conversation.Status = "Accepted";
        recipient.ReminderEnabled = false;
        Assert.Equal(0, Count(message));
    }

    [Fact]
    public void GroupsMessagesAndSkipsPreviousBatch()
    {
        recipient.ReminderHours = 1;
        (conversation.A, conversation.B) = (conversation.B, conversation.A);
        Assert.Equal(1, Count(Incoming(65), Incoming(100)));
        recipient.ReminderThrough = now.AddMinutes(-65);
        Assert.Equal(0, Count(Incoming(65), Incoming(100)));
        Assert.Equal(1, Count(Incoming(61)));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(72, true)]
    [InlineData(73, false)]
    public void ChecksDelayRange(int hours, bool expected)
    {
        Assert.Equal(expected, new ReminderPreferences(true, hours).ValidHours());
    }

    [Fact]
    public void QueryTranslatesOnSqlServerWithoutReadingContent()
    {
        using var database = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer("Server=localhost;Database=QueryOnly;Integrated Security=True")
                .Options
        );
        var sql = UnreadReminders
            .Due(database.Accounts, database.Conversations, database.Messages, now)
            .Select(x => new { x.Id, x.Email })
            .ToQueryString();
        Assert.Contains("ReadAt", sql);
        Assert.DoesNotContain("Ciphertext", sql);
    }
}
