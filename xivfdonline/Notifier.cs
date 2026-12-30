using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Plugin.Services;

namespace XivFdOnline;

public sealed class Notifier(Configuration config, IChatGui chat, INotificationManager notifications, GameNames names)
{
    private const ushort Green = 45;
    private const ushort Grey = 4;
    private static readonly TimeSpan PopupDuration = TimeSpan.FromSeconds(10);

    public void Notify(IReadOnlyList<PresenceChange> changes)
    {
        if (config.NotifyOnline)
        {
            this.Send(changes.Where(c => c.CameOnline).Select(c => c.Friend).ToList(), "is now online", Green, NotificationType.Success);
        }

        if (config.NotifyOffline)
        {
            this.Send(changes.Where(c => !c.CameOnline).Select(c => c.Friend).ToList(), "went offline", Grey, NotificationType.Info);
        }
    }

    /// <summary>Shows a sample message, so the settings can be checked without waiting for a friend.</summary>
    public void SendTest(ushort world) =>
        this.Send([new FriendInfo(0, "Test Friend", true, world, world, 0, 0, 0)], $"is now online (test {DateTime.Now:HH:mm:ss}, {config.ChatChannel})", Green, NotificationType.Success);

    private void Send(List<FriendInfo> friends, string what, ushort colour, NotificationType type)
    {
        if (friends.Count == 0)
        {
            return;
        }

        if (config.NotifyInChat)
        {
            foreach (var friend in friends)
            {
                chat.Print(new XivChatEntry
                {
                    Type = config.ChatChannel,
                    Message = new SeStringBuilder()
                        .AddUiForeground(colour)
                        .AddText($"[Friend] {friend.Name}")
                        .AddIcon(BitmapFontIcon.CrossWorld)
                        .AddText($"{names.World(friend.HomeWorld)} {what}.")
                        .AddUiForegroundOff()
                        .Build(),
                });
            }
        }

        if (config.NotifyAsToast)
        {
            // One toast for the whole batch, so returning from a long duty does not fill the screen.
            notifications.AddNotification(new Notification
            {
                Title = friends.Count == 1 ? $"Friend {what}" : $"{friends.Count} friends: {what}",
                Content = string.Join("\n", friends.Select(f => $"{f.Name} ({names.World(f.HomeWorld)})")),
                Type = type,
                InitialDuration = PopupDuration,
            });
        }
    }
}
