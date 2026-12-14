using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace Murmure.Api.Services;

// One application instance, one persistent private volume. Never log subscription material.
public sealed class CallPushStore
{
    public sealed record Entry(string Session, string User, CallSubscription Address);

    private readonly Lock gate = new();
    private readonly IDataProtector protector;
    private readonly string file;
    private Entry[] entries;

    public CallPushStore(string directory)
    {
        var keys = Directory.CreateDirectory(Path.Combine(directory, "push-keys"));
        protector = DataProtectionProvider.Create(keys).CreateProtector("Murmure.CallPush.v1");
        file = Path.Combine(directory, "push-subscriptions.bin");
        entries = [];
        if (File.Exists(file))
        {
            try
            {
                entries = JsonSerializer.Deserialize<Entry[]>(
                    protector.Unprotect(File.ReadAllBytes(file))
                ) ?? [];
            }
            catch (Exception e) when (e is CryptographicException or JsonException)
            {
                // Fail closed. Consenting clients register again when they reopen Murmure.
                entries = [];
            }
        }
    }

    public Entry[] ForUser(string user)
    {
        lock (gate)
        {
            return entries.Where(e => e.User == user).ToArray();
        }
    }

    public void Register(Entry entry)
    {
        lock (gate)
        {
            if (entries.Contains(entry))
            {
                return;
            }
            Save(
                entries
                    .Where(e =>
                        e.Session != entry.Session && e.Address.Endpoint != entry.Address.Endpoint
                    )
                    .Append(entry)
                    .ToArray()
            );
        }
    }

    public void Forget(string session, Entry? expected = null)
    {
        lock (gate)
        {
            var next = entries
                .Where(e => e.Session != session || (expected != null && e != expected))
                .ToArray();
            if (next.Length != entries.Length)
            {
                Save(next);
            }
        }
    }

    private void Save(Entry[] next)
    {
        var temporary = file + ".tmp";
        try
        {
            File.WriteAllBytes(
                temporary,
                protector.Protect(JsonSerializer.SerializeToUtf8Bytes(next))
            );
            File.Move(temporary, file, true);
            entries = next;
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
