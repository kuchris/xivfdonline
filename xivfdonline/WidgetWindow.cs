using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;

namespace XivFdOnline;

/// <summary>A small round button that stays on screen and unfolds into the latest online/offline notifications.</summary>
public sealed class WidgetWindow : Window
{
    private const int MaxVisibleRows = 10;

    private const ImGuiWindowFlags BaseFlags =
        ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse |
        ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoDocking;

    private static readonly Vector4 OnlineColour = new(0.45f, 0.9f, 0.5f, 1f);
    private static readonly Vector4 OfflineColour = new(0.65f, 0.65f, 0.65f, 1f);

    private readonly Configuration config;
    private readonly FriendService friends;
    private readonly GameNames names;
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly Action openMainWindow;

    private DateTime lastSeen = DateTime.Now;
    private Vector2? foldedPosition;
    private bool dragged;
    private int pushedStyles;

    public WidgetWindow(Configuration config, FriendService friends, GameNames names, IDalamudPluginInterface pluginInterface, Action openMainWindow)
        : base("Friends Online Button###xivfdonline-widget", BaseFlags)
    {
        this.config = config;
        this.friends = friends;
        this.names = names;
        this.pluginInterface = pluginInterface;
        this.openMainWindow = openMainWindow;

        this.IsOpen = true;
        this.RespectCloseHotkey = false;
        this.DisableWindowSounds = true;
        this.Position = new Vector2(200, 200);
        this.PositionCondition = ImGuiCond.FirstUseEver;
    }

    public override bool DrawConditions() => this.config.ShowWidget && this.friends.IsLoggedIn;

    public override void PreDraw()
    {
        this.Flags = this.config.WidgetExpanded ? BaseFlags : BaseFlags | ImGuiWindowFlags.NoBackground;
        this.pushedStyles = 0;
        if (!this.config.WidgetExpanded)
        {
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
            this.pushedStyles = 3;
        }
    }

    public override void PostDraw()
    {
        if (this.pushedStyles > 0)
        {
            ImGui.PopStyleVar(this.pushedStyles);
        }
    }

    public override void Draw()
    {
        // Read once: the button may flip the setting halfway through this frame.
        var expanded = this.config.WidgetExpanded;
        this.DrawToggle(expanded);
        if (!expanded)
        {
            return;
        }

        this.lastSeen = DateTime.Now;
        this.DrawPanel();
        if (this.config.WidgetExpanded)
        {
            KeepOnScreen();
        }
    }

    private void DrawToggle(bool expanded)
    {
        var size = 30f * ImGuiHelpers.GlobalScale;
        ImGui.InvisibleButton("toggle", new Vector2(size, size));
        var hovered = ImGui.IsItemHovered();

        // A press that moves is a drag; a press that stays put is a click.
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
        {
            this.dragged = true;
            this.foldedPosition = null;
            ImGui.SetWindowPos(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta);
        }

        if (ImGui.IsItemDeactivated())
        {
            if (!this.dragged && hovered)
            {
                this.SetExpanded(!expanded);
            }

            this.dragged = false;
        }

        var unseen = expanded ? 0 : this.CountUnseen();
        this.PaintToggle(size, expanded, hovered, unseen);
        if (hovered && !expanded)
        {
            ImGui.SetTooltip($"{this.friends.Friends.Count(f => f.Online)} friends online");
        }
    }

    private void SetExpanded(bool expanded)
    {
        if (!expanded)
        {
            // Unfolding near the screen edge moves the window, so go back to where the button was.
            if (this.foldedPosition is { } position)
            {
                ImGui.SetWindowPos(position);
            }

            this.foldedPosition = null;
        }
        else
        {
            this.foldedPosition = ImGui.GetWindowPos();
        }

        this.config.WidgetExpanded = expanded;
        this.pluginInterface.SavePluginConfig(this.config);
    }

    private void PaintToggle(float size, bool expanded, bool hovered, int unseen)
    {
        var draw = ImGui.GetWindowDrawList();
        var min = ImGui.GetItemRectMin();
        var centre = min + new Vector2(size / 2);
        var radius = (size / 2) - 1;
        draw.AddCircleFilled(centre, radius, ImGui.GetColorU32(new Vector4(0.96f, 0.95f, 0.98f, hovered ? 1f : 0.88f)), 32);

        var w = size * 0.18f;
        var h = size * 0.09f * (expanded ? -1 : 1);
        var ink = ImGui.GetColorU32(new Vector4(0.3f, 0.28f, 0.42f, 1f));
        var thickness = 2f * ImGuiHelpers.GlobalScale;
        var tip = centre + new Vector2(0, h);
        draw.AddLine(centre + new Vector2(-w, -h), tip, ink, thickness);
        draw.AddLine(tip, centre + new Vector2(w, -h), ink, thickness);

        if (unseen > 0)
        {
            var badge = size * 0.17f;
            draw.AddCircleFilled(min + new Vector2(size - badge, badge), badge, ImGui.GetColorU32(new Vector4(0.9f, 0.25f, 0.3f, 1f)), 16);
        }
    }

    private int CountUnseen() => this.friends.Recent.Count(r => r.Time > this.lastSeen && this.IsWanted(r.Change));

    private bool IsWanted(PresenceChange change) => change.CameOnline ? this.config.NotifyOnline : this.config.NotifyOffline;

    private void DrawPanel()
    {
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Notifications");
        ImGui.SameLine();
        if (ImGui.SmallButton("More"))
        {
            this.openMainWindow();
        }

        ImGui.TextDisabled($"{this.friends.Friends.Count(f => f.Online)} online - {this.friends.StatusText}");
        ImGui.Separator();
        var notifications = this.friends.Recent.Where(r => this.IsWanted(r.Change)).ToList();
        if (notifications.Count == 0)
        {
            ImGui.TextDisabled(this.friends.WatchingSince is { } since ? $"Nobody came or left since {since:HH:mm}." : "No notifications yet.");
            return;
        }

        var rows = Math.Min(notifications.Count, MaxVisibleRows);
        var size = new Vector2(300f * ImGuiHelpers.GlobalScale, rows * ImGui.GetTextLineHeightWithSpacing());
        using var list = ImRaii.Child("notifications", size);
        if (!list)
        {
            return;
        }

        foreach (var (time, change) in notifications)
        {
            ImGui.TextDisabled($"{time:HH:mm}");
            ImGui.SameLine();
            ImGui.TextColored(change.CameOnline ? OnlineColour : OfflineColour, $"{change.Friend.Name} {(change.CameOnline ? "is now online" : "went offline")}");
            ImGui.SameLine();
            ImGui.TextDisabled(this.names.World(change.Friend.HomeWorld));
        }
    }

    private static void KeepOnScreen()
    {
        var viewport = ImGui.GetMainViewport();
        var position = ImGui.GetWindowPos();
        var limit = Vector2.Max(viewport.Pos, viewport.Pos + viewport.Size - ImGui.GetWindowSize());
        var wanted = Vector2.Clamp(position, viewport.Pos, limit);
        if (wanted != position)
        {
            ImGui.SetWindowPos(wanted);
        }
    }
}
