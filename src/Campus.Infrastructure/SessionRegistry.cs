using System.Collections.Concurrent;
using Campus.Domain;

namespace Campus.Infrastructure;

public sealed class SessionRegistry : ISessionRegistry
{
    private readonly ConcurrentDictionary<string, DateTime> _sessions = new();
    public string Create()
    {
        foreach (var pair in _sessions.Where(p => p.Value < DateTime.UtcNow)) _sessions.TryRemove(pair.Key, out _);
        var id = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        _sessions[id] = DateTime.UtcNow.AddHours(8);
        return id;
    }
    public bool IsValid(string? id) => id is not null && _sessions.TryGetValue(id, out var expires) && expires > DateTime.UtcNow;
    public void Revoke(string? id) { if (id is not null) _sessions.TryRemove(id, out _); }
}
