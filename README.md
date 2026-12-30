# XIV FD Online

A Dalamud plugin for FFXIV that tells you when friends come online or go offline.
Your friends do not need to install anything.

## Features

- **Floating button.** Click it to unfold the latest notifications. A red dot means something new. Drag it anywhere.
- **Popups** when a friend comes online or goes offline. Chat messages are optional, with a choice of channel.
- **Full window** (`/fdonline`) with every online friend, their job, world and location.
- **Friends on other worlds.** Choose which friend groups (★ ● ▲ ♦ ♥ ♠ ♣) to follow.

## How it works

The game is never told when a friend logs in, so the plugin asks.

| Friend | How | Typical delay |
|---|---|---|
| On your current world | Refreshes the friend list every 60 seconds (10 to 600 in Settings) | Up to one refresh, plus a few seconds |
| On another world, in a followed group | Looks friends up one at a time, about one every 5 seconds | About 2 minutes for 24 friends |
| On another world, not in a followed group | Not looked up | No reliable notification |

After logging in, most friends on other worlds are "unknown": the game has not looked them up yet.
The first lookup only records their status and does not notify.

Checking pauses in duties, PvP, cutscenes and GPose, and while the game's own friend list is open.

## Please note

- Third-party tools are against the FFXIV terms of service. This plugin also sends friend list requests
  automatically. Use it at your own risk. To stop the requests, turn off **Refresh automatically**.
- The plugin contacts no server other than the game's. It keeps a small `status.log` in its config folder with
  times and counts, and no friend names.

## Build

Needs the .NET 10 SDK and a Dalamud install (API 15) from XIVLauncher.

```
dotnet build xivfdonline -c Release
dotnet run --project tests
```

Then add `xivfdonline/bin/Release/xivfdonline.dll` under `/xlsettings` > Experimental > Dev Plugin Locations,
and enable it in `/xlplugins` > Dev Tools.
