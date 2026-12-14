using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Murmure.Api.Services;

public sealed class DevInbox
{
    private readonly ConcurrentDictionary<
        string,
        (string Email, string Code, DateTimeOffset Expires)
    > entries = new();

    public void Add(string id, string email, string code, DateTimeOffset expires) =>
        entries[id] = (email, code, expires);

    public object[] Read()
    {
        foreach (var expiredEntry in entries.Where(x => x.Value.Expires <= Security.UtcNow))
        {
            entries.TryRemove(expiredEntry.Key, out _);
        }

        return entries
            .Select(x =>
                (object)
                    new
                    {
                        challengeId = x.Key,
                        email = x.Value.Email,
                        code = x.Value.Code,
                        expiresAt = x.Value.Expires,
                    }
            )
            .ToArray();
    }

    public void Remove(string id) => entries.TryRemove(id, out _);
}
