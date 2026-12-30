using System.Collections.Generic;

namespace XivFdOnline;

public sealed record FriendInfo(
    ulong Id,
    string Name,
    bool Online,
    ushort HomeWorld,
    ushort CurrentWorld,
    ushort Territory,
    byte Job,
    ulong RawState,
    uint ExtraFlags = 0)
{
    /// <summary>
    ///     False when the game has not looked this friend up yet. It does so for friends on other worlds only once
    ///     their row is shown in the game's own list. Until then they look offline but have no current world.
    /// </summary>
    public bool Known => this.Online || this.CurrentWorld != 0;

    /// <summary>The friend group sign: 0 none, 1 star, 2 circle, 3 triangle, 4 diamond, 5 heart, 6 spade, 7 club.</summary>
    public int Group => (int)(this.ExtraFlags >> 16) & 0xFF;
}

public readonly record struct PresenceChange(FriendInfo Friend, bool CameOnline);

/// <summary>
///     Turns friend list snapshots into online/offline changes. Has no game dependencies so it can be tested alone.
/// </summary>
public sealed class PresenceTracker
{
    private readonly Dictionary<ulong, bool> known = new();

    public void Reset() => this.known.Clear();

    /// <summary>
    ///     Records a snapshot and returns what changed since the last one.
    /// </summary>
    /// <remarks>
    ///     The game reloads its list page by page, so a snapshot may be missing friends. A missing friend is
    ///     "unknown", never "offline", and a friend seen for the first time is recorded without a notification.
    ///     The same goes for friends whose status the game does not know.
    /// </remarks>
    /// <param name="silent">Record only. Used while the game's data may still be stale.</param>
    public List<PresenceChange> Observe(IEnumerable<FriendInfo> snapshot, bool silent)
    {
        var changes = new List<PresenceChange>();
        foreach (var friend in snapshot)
        {
            if (!friend.Known)
            {
                continue;
            }

            if (!silent && this.known.TryGetValue(friend.Id, out var wasOnline) && wasOnline != friend.Online)
            {
                changes.Add(new PresenceChange(friend, friend.Online));
            }

            this.known[friend.Id] = friend.Online;
        }

        return changes;
    }
}
