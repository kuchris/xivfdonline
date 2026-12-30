using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace XivFdOnline;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/fdonline";

    private readonly IDalamudPluginInterface pluginInterface;
    private readonly ICommandManager commands;
    private readonly FriendService friends;
    private readonly WindowSystem windows = new("xivfdonline");
    private readonly MainWindow window;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commands,
        IFramework framework,
        IClientState clientState,
        IPlayerState playerState,
        ICondition condition,
        IGameGui gameGui,
        IDataManager data,
        IChatGui chat,
        INotificationManager notifications,
        IGameInteropProvider interop,
        IPluginLog log)
    {
        this.pluginInterface = pluginInterface;
        this.commands = commands;

        var config = pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        if (config.Migrate())
        {
            pluginInterface.SavePluginConfig(config);
        }

        var names = new GameNames(data);
        this.friends = new FriendService(config, framework, clientState, playerState, condition, gameGui, interop, log, new StatusLog(pluginInterface.GetPluginConfigDirectory(), log));
        var notifier = new Notifier(config, chat, notifications, names);
        this.friends.Changed += notifier.Notify;

        this.window = new MainWindow(config, this.friends, notifier, names, pluginInterface);
        this.windows.AddWindow(this.window);
        this.windows.AddWindow(new WidgetWindow(config, this.friends, names, pluginInterface, () => this.window.IsOpen = true));
        pluginInterface.UiBuilder.Draw += this.windows.Draw;
        pluginInterface.UiBuilder.OpenMainUi += this.window.Toggle;
        pluginInterface.UiBuilder.OpenConfigUi += this.window.Toggle;
        commands.AddHandler(Command, new CommandInfo((_, _) => this.window.Toggle())
        {
            HelpMessage = "Show which friends are online.",
        });
    }

    public void Dispose()
    {
        this.commands.RemoveHandler(Command);
        this.pluginInterface.UiBuilder.Draw -= this.windows.Draw;
        this.pluginInterface.UiBuilder.OpenMainUi -= this.window.Toggle;
        this.pluginInterface.UiBuilder.OpenConfigUi -= this.window.Toggle;
        this.windows.RemoveAllWindows();
        this.window.Dispose();
        this.friends.Dispose();
    }
}
