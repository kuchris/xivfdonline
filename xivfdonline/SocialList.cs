using System.Collections.Generic;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using OnlineStatus = FFXIVClientStructs.FFXIV.Client.UI.Info.InfoProxyCommonList.CharacterData.OnlineStatus;

namespace XivFdOnline;

/// <summary>Copies one of the game's social lists. Must run on the main thread.</summary>
internal static class SocialList
{
    public static unsafe List<FriendInfo> Read(InfoProxyCommonList* proxy)
    {
        var result = new List<FriendInfo>();
        if (proxy == null || proxy->CharData == null || proxy->EntryCount > 200)
        {
            return result;
        }

        foreach (ref readonly var entry in proxy->CharDataSpan)
        {
            // Skip empty slots and requests that have not been accepted.
            if (entry.ContentId == 0 || entry.WaitingForFriendListApproval)
            {
                continue;
            }

            var name = entry.NameString;
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            result.Add(new FriendInfo(
                entry.ContentId,
                name,
                entry.State.HasFlag(OnlineStatus.Online),
                entry.HomeWorld,
                entry.CurrentWorld,
                entry.Location,
                entry.Job,
                (ulong)entry.State,
                entry.ExtraFlags));
        }

        return result;
    }
}
