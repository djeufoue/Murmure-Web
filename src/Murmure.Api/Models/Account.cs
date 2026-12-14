using Microsoft.EntityFrameworkCore;
using Murmure.Api.Models;

namespace Murmure.Api.Models;

public class Account
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public const string DefaultReminderSubject = "Actualités";
    public string ReminderSubject { get; set; } = DefaultReminderSubject;
    public string ReminderBody { get; set; } = "";
    public bool ReminderEnabled { get; set; }
    public int ReminderHours { get; set; } = 2;
    public DateTimeOffset? ReminderThrough { get; set; }
    public string? PasswordHash { get; set; }
    public int FailedLogins { get; set; }
    public DateTimeOffset? LoginBlockedUntil { get; set; }
    public string Email { get; set; } = "";
    public string Handle { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public int KeyVersion { get; set; }
    public string PublicKey { get; set; } = "";
    public string KeyBackup { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset BackupAt { get; set; }
}
