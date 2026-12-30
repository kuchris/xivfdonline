using System;
using Dalamud.Configuration;
using Dalamud.Game.Text;

namespace XivFdOnline;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public const int MinRefreshSeconds = 10;
    public const int MaxRefreshSeconds = 600;

    public int Version { get; set; } = 3;
    public bool ShowWidget { get; set; } = true;
    public bool WidgetExpanded { get; set; }
    public bool AutoRefresh { get; set; } = true;
    public int RefreshSeconds { get; set; } = 60;

    /// <summary>Friend groups whose members on other worlds are looked up one by one. One bit per group number.</summary>
    public int QueryGroups { get; set; } = 1 << 1;

    /// <summary>The single group chosen in version 2. Only read when updating.</summary>
    public int? QueryGroup { get; set; }

    public bool NotifyOnline { get; set; } = true;
    public bool NotifyOffline { get; set; } = true;
    public bool NotifyInChat { get; set; }

    // Not Debug, Dalamud's default: other plugins may hide it.
    public XivChatType ChatChannel { get; set; } = XivChatType.SystemMessage;
    public bool NotifyAsToast { get; set; } = true;

    public bool IsGroupFollowed(int group) => (this.QueryGroups & (1 << group)) != 0;

    /// <summary>Updates settings saved by an older version. Returns true if anything changed.</summary>
    public bool Migrate()
    {
        if (this.Version >= 3)
        {
            return false;
        }

        // Version 2 replaced chat messages with the floating button.
        if (this.Version < 2)
        {
            this.NotifyInChat = false;
        }

        // Version 3 allows more than one group. The old 0 meant off.
        if (this.QueryGroup is { } group)
        {
            this.QueryGroups = group == 0 ? 0 : 1 << group;
            this.QueryGroup = null;
        }

        this.Version = 3;
        return true;
    }
}
