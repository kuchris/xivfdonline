using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI.Info;

namespace XivFdOnline;

/// <summary>
///     Reads the game's friend list, asks the game to refresh it, and reports online/offline changes.
/// </summary>
public sealed class FriendService : IDisposable
{
    private const int MaxRecent = 20;
    private static readonly TimeSpan ReadInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ManualCooldown = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LoginDelay = TimeSpan.FromSeconds(10);

    private readonly Configuration config;
    private readonly IFramework framework;
    private readonly IClientState clientState;
    private readonly IPlayerState playerState;
    private readonly ICondition condition;
    private readonly IGameGui gameGui;
    private readonly IGameInteropProvider interop;
    private readonly IPluginLog log;
    private readonly StatusLog statusLog;
    private readonly PresenceTracker tracker = new();
    private readonly FriendQuery query;

    private DateTime nextRead = DateTime.MinValue;
    private readonly List<(DateTime Time, PresenceChange Change)> recent = [];
    private DateTime notBefore = DateTime.MinValue;
    private DateTime lastAttempt = DateTime.MinValue;
    private bool listComplete;
    private (int Online, int Total) lastLogged;
    private DateTime nextHeartbeat = DateTime.MinValue;
    private DateTime? lastResponse;
    private int responses;
    private Hook<EndRequestDelegate>? endRequestHook;

    public FriendService(
        Configuration config,
        IFramework framework,
        IClientState clientState,
        IPlayerState playerState,
        ICondition condition,
        IGameGui gameGui,
        IGameInteropProvider interop,
        IPluginLog log,
        StatusLog statusLog)
    {
        this.config = config;
        this.framework = framework;
        this.clientState = clientState;
        this.playerState = playerState;
        this.condition = condition;
        this.gameGui = gameGui;
        this.interop = interop;
        this.log = log;
        this.statusLog = statusLog;
        this.query = new FriendQuery(config, statusLog);

        this.clientState.Login += this.OnLogin;
        this.clientState.Logout += this.OnLogout;
        this.framework.Update += this.OnUpdate;
    }

    private delegate void EndRequestDelegate(nint proxy);

    public event Action<IReadOnlyList<PresenceChange>>? Changed;

    public IReadOnlyList<FriendInfo> Friends { get; private set; } = [];

    /// <summary>Latest changes, newest first, in local time.</summary>
    public IReadOnlyList<(DateTime Time, PresenceChange Change)> Recent => this.recent;

    /// <summary>For example "6 online, 98 unknown".</summary>
    public string Summary
    {
        get
        {
            var unknown = this.Friends.Count(f => !f.Known);
            var online = $"{this.Friends.Count(f => f.Online)} online";
            return unknown == 0 ? online : $"{online}, {unknown} unknown";
        }
    }

    public DateTime? LastRefresh { get; private set; }

    /// <summary>Local time of the first complete list. Changes are reported from then on.</summary>
    public DateTime? WatchingSince { get; private set; }

    /// <summary>How many friends in a group have to be looked up one by one.</summary>
    public int CountLookups(int group) =>
        this.Friends.Count(f => f.Group == group && FriendQuery.NeedsLookup(f, this.playerState.CurrentWorld.RowId));

    public bool IsLoggedIn => this.clientState.IsLoggedIn && this.playerState.IsLoaded;

    /// <summary>Why the list cannot be refreshed right now, or null if it can.</summary>
    public string? BlockedReason
    {
        get
        {
            if (!this.IsLoggedIn)
            {
                return "Not logged in";
            }

            if (this.condition[ConditionFlag.BetweenAreas] || this.condition[ConditionFlag.BetweenAreas51])
            {
                return "Changing area";
            }

            if (this.condition[ConditionFlag.BoundByDuty] || this.condition[ConditionFlag.BoundByDuty56] ||
                this.condition[ConditionFlag.BoundByDuty95] || this.clientState.IsPvPExcludingDen)
            {
                return "Paused during duty";
            }

            if (this.clientState.IsGPosing || this.condition[ConditionFlag.OccupiedInCutSceneEvent] ||
                this.condition[ConditionFlag.WatchingCutscene] || this.condition[ConditionFlag.WatchingCutscene78])
            {
                return "Paused during cutscene or GPose";
            }

            return null;
        }
    }

    /// <summary>One line saying whether friends are being watched right now.</summary>
    public string StatusText
    {
        get
        {
            var paused = this.BlockedReason
                ?? (this.config.AutoRefresh ? null : "Automatic refresh is off")
                ?? (this.IsGameFriendListOpen() ? "Paused while the game's friend list is open" : null);
            if (paused is not null)
            {
                return paused;
            }

            return this.lastResponse is { } last
                ? $"Updated {Math.Max(0, (int)(DateTime.UtcNow - last).TotalSeconds)}s ago"
                : "Waiting for the game server";
        }
    }

    public bool CanRefreshManually =>
        this.BlockedReason is null && (this.LastRefresh is not { } last || DateTime.UtcNow - last >= ManualCooldown);

    /// <summary>Must be called on the framework or draw thread.</summary>
    public void RefreshManually()
    {
        if (this.CanRefreshManually)
        {
            this.RequestRefresh(DateTime.UtcNow);
        }
    }

    public void Dispose()
    {
        this.endRequestHook?.Dispose();
        this.framework.Update -= this.OnUpdate;
        this.clientState.Login -= this.OnLogin;
        this.clientState.Logout -= this.OnLogout;
    }

    private void OnLogin()
    {
        this.Reset();
        this.notBefore = DateTime.UtcNow + LoginDelay;
    }

    private void OnLogout(int type, int code) => this.Reset();

    private void Reset()
    {
        this.tracker.Reset();
        this.query.Reset();
        this.Friends = [];
        this.recent.Clear();
        this.LastRefresh = null;
        this.lastResponse = null;
        this.listComplete = false;
        this.WatchingSince = null;
    }

    private void OnUpdate(IFramework _)
    {
        var now = DateTime.UtcNow;
        if (now < this.nextRead)
        {
            return;
        }

        this.nextRead = now + ReadInterval;
        if (!this.IsLoggedIn)
        {
            return;
        }

        // The server sends the list in pages over several seconds, so it is not read while it loads.
        // Reading between loads picks up the answers to single lookups.
        if (this.listComplete || (!this.IsListLoading(now) && !this.IsGameFriendListOpen()))
        {
            this.UseCurrentList();
        }

        // Refreshing while the game's own friend list is open would re-sort it under the user's cursor.
        if (this.config.AutoRefresh && this.IsRefreshDue(now) && this.BlockedReason is null && !this.IsGameFriendListOpen())
        {
            this.RequestRefresh(now);
        }

        if (this.config.AutoRefresh && this.WatchingSince is not null && !this.IsListLoading(now) && this.BlockedReason is null && !this.IsGameFriendListOpen())
        {
            this.query.Tick(now, this.Friends, this.playerState.CurrentWorld.RowId);
        }

        if (now >= this.nextHeartbeat)
        {
            this.nextHeartbeat = now + TimeSpan.FromMinutes(1);
            this.statusLog.Write($"status: {this.StatusText}; server answers so far: {this.responses}");
        }
    }

    private void UseCurrentList()
    {
        var fresh = this.listComplete;
        this.listComplete = false;
        var snapshot = Read();
        if (snapshot.Count == 0)
        {
            return;
        }

        this.Friends = snapshot;

        // The first complete list only sets the starting point.
        var changes = this.tracker.Observe(snapshot, silent: this.WatchingSince is null);
        if (this.WatchingSince is null)
        {
            if (!fresh)
            {
                return;
            }

            this.WatchingSince = DateTime.Now;
        }

        var counts = (snapshot.Count(f => f.Online), snapshot.Count);
        if (counts != this.lastLogged)
        {
            this.lastLogged = counts;
            this.statusLog.Write($"{this.Summary}, {counts.Item2} in total");
        }

        if (changes.Count == 0)
        {
            return;
        }

        foreach (var change in changes)
        {
            this.recent.Insert(0, (DateTime.Now, change));
            this.statusLog.Write($"a friend {(change.CameOnline ? "came online" : "went offline")}");
        }

        if (this.recent.Count > MaxRecent)
        {
            this.recent.RemoveRange(MaxRecent, this.recent.Count - MaxRecent);
        }

        this.Changed?.Invoke(changes);
    }

    // Gives up waiting after a while, in case the server never answers.
    private bool IsListLoading(DateTime now) =>
        this.LastRefresh is { } asked && !(this.lastResponse >= asked) && now - asked < TimeSpan.FromSeconds(20);

    // Worked out on every check, so a new interval applies at once.
    private bool IsRefreshDue(DateTime now)
    {
        var seconds = Math.Clamp(this.config.RefreshSeconds, Configuration.MinRefreshSeconds, Configuration.MaxRefreshSeconds);
        return now >= this.notBefore && now - this.lastAttempt >= TimeSpan.FromSeconds(seconds);
    }

    private bool IsGameFriendListOpen()
    {
        var addon = this.gameGui.GetAddonByName("FriendList");
        return !addon.IsNull && addon.IsVisible;
    }

    private unsafe void RequestRefresh(DateTime now)
    {
        this.lastAttempt = now;

        var proxy = InfoProxyFriendList.Instance();
        if (proxy == null)
        {
            return;
        }

        if (this.endRequestHook is null)
        {
            this.endRequestHook = this.interop.HookFromAddress<EndRequestDelegate>((nint)proxy->VirtualTable->EndRequest, this.OnEndRequest);
            this.endRequestHook.Enable();
        }

        if (!proxy->RequestData())
        {
            this.log.Debug("The game did not accept the friend list refresh.");
            return;
        }

        this.LastRefresh = now;
    }

    // The game calls this once the server has sent the whole list. Other social lists may share the function.
    private unsafe void OnEndRequest(nint proxy)
    {
        this.endRequestHook!.Original(proxy);
        if (proxy == (nint)InfoProxyFriendList.Instance())
        {
            this.lastResponse = DateTime.UtcNow;
            this.responses++;
            this.listComplete = true;
        }
    }

    private static unsafe List<FriendInfo> Read() => SocialList.Read((InfoProxyCommonList*)InfoProxyFriendList.Instance());
}
