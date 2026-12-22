namespace Ofag.ScreenMonitor.Security;

/// <summary>
/// Who may watch the screens. Per person, set by the owner: a person either has the watch
/// permission or does not, and an unknown person is refused by default.
/// </summary>
public sealed class WatchPermissions
{
    private readonly Dictionary<string, WatchUser> _users = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<WatchUser> Users => _users.Values;

    public WatchPermissions WithUser(WatchUser user)
    {
        _users[user.Id] = user;
        return this;
    }

    public WatchUser? FindByKey(string? watchKey)
    {
        if (string.IsNullOrWhiteSpace(watchKey)) return null;
        return _users.Values.FirstOrDefault(u =>
            !string.IsNullOrEmpty(u.WatchKey) && string.Equals(u.WatchKey, watchKey, StringComparison.Ordinal));
    }

    public WatchDecision Authorize(string? userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return new WatchDecision { Allowed = false, UserId = "(anonymous)", Reason = "no watch key supplied" };

        if (!_users.TryGetValue(userId, out var user))
            return new WatchDecision { Allowed = false, UserId = userId, Reason = "not a known staff account" };

        if (user.Disabled)
            return new WatchDecision { Allowed = false, UserId = userId, Reason = "account is disabled" };

        if (!user.CanWatch)
            return new WatchDecision { Allowed = false, UserId = userId, Reason = "the owner has not given this person the watch permission" };

        return new WatchDecision { Allowed = true, UserId = userId, Reason = "watch permission granted by the owner" };
    }
}

public sealed class WatchUser
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public string Role { get; init; } = "staff";
    public bool CanWatch { get; init; }
    public bool Disabled { get; init; }
    public string WatchKey { get; init; } = "";
}

public sealed class WatchDecision
{
    public bool Allowed { get; init; }
    public string UserId { get; init; } = "";
    public string Reason { get; init; } = "";
}
