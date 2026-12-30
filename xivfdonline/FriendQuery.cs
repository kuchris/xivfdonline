using System;
using System.Collections.Generic;
using System.Linq;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;

namespace XivFdOnline;

/// <summary>
///     Looks up friends on other worlds one at a time, as the game does for rows shown in its own friend list.
///     The full list never brings news about them. Only the friend groups chosen in the settings are looked up.
/// </summary>
public sealed class FriendQuery(Configuration config, StatusLog statusLog)
{
    /// <summary>Measured: lookups wait while the full list loads, so they average about 5 seconds apart.</summary>
    public const int AverageSeconds = 5;

    private static readonly TimeSpan Gap = TimeSpan.FromSeconds(3);

    private readonly Dictionary<ulong, DateTime> lastQuery = new();
    private DateTime next = DateTime.MinValue;
    private readonly HashSet<ulong> round = [];
    private DateTime roundStart;

    public void Reset()
    {
        this.lastQuery.Clear();
        this.round.Clear();
    }

    public void Tick(DateTime now, IReadOnlyList<FriendInfo> friends, uint currentWorld)
    {
        if (config.QueryGroups == 0 || now < this.next)
        {
            return;
        }

        // Longest wait goes first.
        var target = friends
            .Where(f => NeedsLookup(f, currentWorld) && config.IsGroupFollowed(f.Group))
            .OrderBy(f => this.lastQuery.GetValueOrDefault(f.Id))
            .FirstOrDefault();
        if (target is null)
        {
            return;
        }

        if (this.round.Contains(target.Id))
        {
            var unanswered = friends.Count(f => this.round.Contains(f.Id) && !f.Known);
            statusLog.Write($"lookup round: {this.round.Count} friends in {(now - this.roundStart).TotalSeconds:F0}s, {unanswered} still unknown");
            this.round.Clear();
        }

        if (this.round.Count == 0)
        {
            this.roundStart = now;
        }

        this.round.Add(target.Id);
        this.next = now + Gap;
        this.lastQuery[target.Id] = now;
        Send(target.Id);
    }

    /// <summary>Friends on the player's own world are already covered by the full list.</summary>
    public static bool NeedsLookup(FriendInfo friend, uint currentWorld) => friend.CurrentWorld != currentWorld;

    private static unsafe void Send(ulong contentId)
    {
        var agent = AgentFriendlist.Instance();
        if (agent != null && agent->InfoProxy != null)
        {
            agent->RequestFriendInfo(contentId);
        }
    }
}
