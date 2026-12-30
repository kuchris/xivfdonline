using System;
using System.Linq;
using System.Numerics;
using Dalamud;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;

namespace XivFdOnline;

public sealed class MainWindow : Window, IDisposable
{
    private static readonly (XivChatType Type, string Label)[] ChatChannels =
    [
        (XivChatType.SystemMessage, "System message"),
        (XivChatType.FreeCompanyLoginLogout, "Free company login/logout"),
        (XivChatType.Notice, "Notice"),
        (XivChatType.Echo, "Echo"),
    ];

    // In the order of the game's own group numbers. The first is "no group".
    private static readonly string[] FriendGroups = ["-", "★", "●", "▲", "♦", "♥", "♠", "♣"];

    // Pairs of first and last character, ending in 0. Dalamud's default font leaves out the card suits.
    private static readonly ushort[] SymbolFontRanges =
        [' ', '~', '●', '●', '▲', '▲', '★', '★', '♠', '♠', '♣', '♣', '♥', '♦', 0];

    private readonly Configuration config;
    private readonly FriendService friends;
    private readonly Notifier notifier;
    private readonly GameNames names;
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly IFontHandle symbolFont;

    public MainWindow(Configuration config, FriendService friends, Notifier notifier, GameNames names, IDalamudPluginInterface pluginInterface)
        : base("Friends Online###xivfdonline")
    {
        this.config = config;
        this.friends = friends;
        this.notifier = notifier;
        this.names = names;
        this.pluginInterface = pluginInterface;
        this.Size = new Vector2(560, 360);
        this.SizeCondition = ImGuiCond.FirstUseEver;
        this.symbolFont = pluginInterface.UiBuilder.FontAtlas.NewDelegateFontHandle(e => e.OnPreBuild(toolkit =>
            toolkit.AddDalamudAssetFont(
                DalamudAsset.NotoSansCjkMedium,
                new SafeFontConfig { SizePx = pluginInterface.UiBuilder.FontDefaultSizePx, GlyphRanges = SymbolFontRanges })));
    }

    public void Dispose() => this.symbolFont.Dispose();

    public override void OnOpen() => this.friends.RefreshManually();

    public override void Draw()
    {
        this.DrawHeader();
        if (ImGui.CollapsingHeader("Settings"))
        {
            this.DrawSettings();
        }

        if (ImGui.CollapsingHeader($"Recent changes ({this.friends.Recent.Count})###recent"))
        {
            this.DrawRecent();
        }

        this.DrawFriends();
    }

    private void DrawHeader()
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted($"{this.friends.Summary} ({this.friends.Friends.Count} friends)");
        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip("Unknown: on another world, and not looked up yet.\nOnly the friend groups chosen in Settings are looked up automatically.\nFor everyone else, scroll through the game's own friend list.");
        }

        ImGui.SameLine();
        using (ImRaii.Disabled(!this.friends.CanRefreshManually))
        {
            if (ImGui.Button("Refresh"))
            {
                this.friends.RefreshManually();
            }
        }

        ImGui.SameLine();
        ImGui.TextDisabled(this.friends.StatusText);
    }

    private void DrawSettings()
    {
        var changed = false;

        var widget = this.config.ShowWidget;
        if (ImGui.Checkbox("Show floating button", ref widget))
        {
            this.config.ShowWidget = widget;
            changed = true;
        }

        var auto = this.config.AutoRefresh;
        if (ImGui.Checkbox("Refresh automatically (needed for notifications)", ref auto))
        {
            this.config.AutoRefresh = auto;
            changed = true;
        }

        using (ImRaii.Disabled(!auto))
        {
            var seconds = this.config.RefreshSeconds;
            ImGui.SetNextItemWidth(220);
            if (ImGui.SliderInt("Seconds between refreshes", ref seconds, Configuration.MinRefreshSeconds, Configuration.MaxRefreshSeconds))
            {
                this.config.RefreshSeconds = Math.Clamp(seconds, Configuration.MinRefreshSeconds, Configuration.MaxRefreshSeconds);
            }

            changed |= ImGui.IsItemDeactivatedAfterEdit();
        }

        using (ImRaii.Disabled(!auto))
        {
            changed |= this.DrawGroups();
        }

        var notifyOnline = this.config.NotifyOnline;
        if (ImGui.Checkbox("Notify when online", ref notifyOnline))
        {
            this.config.NotifyOnline = notifyOnline;
            changed = true;
        }

        ImGui.SameLine();
        var notifyOffline = this.config.NotifyOffline;
        if (ImGui.Checkbox("Notify when offline", ref notifyOffline))
        {
            this.config.NotifyOffline = notifyOffline;
            changed = true;
        }

        var chat = this.config.NotifyInChat;
        if (ImGui.Checkbox("Show in chat", ref chat))
        {
            this.config.NotifyInChat = chat;
            changed = true;
        }

        ImGui.SameLine();
        var toast = this.config.NotifyAsToast;
        if (ImGui.Checkbox("Show as popup", ref toast))
        {
            this.config.NotifyAsToast = toast;
            changed = true;
        }

        ImGui.SameLine();
        using (ImRaii.Disabled(!chat && !toast))
        {
            if (ImGui.Button("Test notification"))
            {
                this.notifier.SendTest(this.friends.Friends.FirstOrDefault()?.HomeWorld ?? 0);
            }
        }

        using (ImRaii.Disabled(!chat))
        {
            var current = ChatChannels.FirstOrDefault(c => c.Type == this.config.ChatChannel).Label ?? this.config.ChatChannel.ToString();
            ImGui.SetNextItemWidth(220);
            using var combo = ImRaii.Combo("Chat channel", current);
            if (combo)
            {
                foreach (var (type, label) in ChatChannels)
                {
                    if (ImGui.Selectable(label, type == this.config.ChatChannel))
                    {
                        this.config.ChatChannel = type;
                        changed = true;
                    }
                }
            }
        }

        if (changed)
        {
            this.pluginInterface.SavePluginConfig(this.config);
        }

        ImGui.Separator();
    }

    private bool DrawGroups()
    {
        var changed = false;
        var followed = Enumerable.Range(0, FriendGroups.Length).Where(this.config.IsGroupFollowed).ToList();
        var preview = followed.Count == 0 ? "Off" : string.Join(" ", followed.Select(g => FriendGroups[g]));

        ImGui.SetNextItemWidth(220);
        using (this.symbolFont.Push())
        using (var combo = ImRaii.Combo("Friend groups to follow on other worlds", preview))
        {
            if (combo)
            {
                for (var group = 0; group < FriendGroups.Length; group++)
                {
                    var on = this.config.IsGroupFollowed(group);
                    if (ImGui.Checkbox($"{FriendGroups[group]}  {this.friends.CountLookups(group)}###group{group}", ref on))
                    {
                        this.config.QueryGroups ^= 1 << group;
                        changed = true;
                    }
                }
            }
        }

        var lookups = followed.Sum(this.friends.CountLookups);
        if (lookups > 0)
        {
            ImGui.TextDisabled($"{lookups} friends, each checked about every {TimeSpan.FromSeconds(lookups * FriendQuery.AverageSeconds):m\\:ss} min");
        }

        return changed;
    }

    private void DrawRecent()
    {
        if (this.friends.Recent.Count == 0)
        {
            ImGui.TextDisabled("Nothing yet.");
        }

        foreach (var (time, change) in this.friends.Recent)
        {
            ImGui.TextUnformatted($"{time:HH:mm:ss}  {change.Friend.Name}  {(change.CameOnline ? "online" : "offline")}");
        }

        ImGui.Separator();
    }

    private void DrawFriends()
    {
        var online = this.friends.Friends.Where(f => f.Online).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (online.Count == 0)
        {
            ImGui.TextDisabled(this.friends.Friends.Count == 0 ? "Friend list not loaded yet." : "No friends online.");
            return;
        }

        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.Resizable | ImGuiTableFlags.ScrollY;
        using var table = ImRaii.Table("friends", 5, flags);
        if (!table)
        {
            return;
        }

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch, 3);
        ImGui.TableSetupColumn("Job", ImGuiTableColumnFlags.WidthStretch, 1);
        ImGui.TableSetupColumn("Home", ImGuiTableColumnFlags.WidthStretch, 2);
        ImGui.TableSetupColumn("Current", ImGuiTableColumnFlags.WidthStretch, 2);
        ImGui.TableSetupColumn("Location", ImGuiTableColumnFlags.WidthStretch, 4);
        ImGui.TableHeadersRow();

        foreach (var friend in online)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(friend.Name);
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip($"Status flags: 0x{friend.RawState:X}");
            }

            ImGui.TableNextColumn();
            ImGui.TextUnformatted(this.names.Job(friend.Job));
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(this.names.World(friend.HomeWorld));
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(this.names.World(friend.CurrentWorld));
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(this.names.Place(friend.Territory));
        }
    }
}
