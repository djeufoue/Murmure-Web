using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Murmure.Api.Services;

public sealed class Connections(CallPushStore? pushStore = null)
{
    private readonly ConcurrentDictionary<
        string,
        (string User, string Session, DateTimeOffset Seen, Action Abort)
    > items = new();

    public void Add(string id, string user, string session, Action abort) =>
        items[id] = (user, session, Security.UtcNow, abort);

    public void Touch(string id)
    {
        if (items.TryGetValue(id, out var connection))
        {
            items.TryUpdate(id, connection with { Seen = Security.UtcNow }, connection);
        }
    }

    public void Remove(string id) => items.TryRemove(id, out _);

    public bool Online(string user) =>
        items.Values.Any(x => x.User == user && x.Seen > Security.UtcNow.AddSeconds(-45));

    public (string Id, string Session, DateTimeOffset Seen)[] Snapshot() =>
        items.Select(x => (x.Key, x.Value.Session, x.Value.Seen)).ToArray();

    // A suspended tab must not abort a sibling's call using the same session cookie.
    public void DisconnectIfIdle(string id, DateTimeOffset cutoff)
    {
        if (
            items.TryGetValue(id, out var current)
            && current.Seen <= cutoff
            && items.TryRemove(new(id, current))
        )
        {
            current.Abort();
        }
    }

    public void Revoke(string session)
    {
        foreach (var connection in items.Where(x => x.Value.Session == session))
        {
            connection.Value.Abort();
            items.TryRemove(connection.Key, out _);
        }
        pushStore?.Forget(session);
    }
}
