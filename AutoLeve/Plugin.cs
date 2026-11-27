using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using ECommons;
using ECommons.DalamudServices;

namespace AutoLeve;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/autoleve";

    private readonly Configuration config;
    private readonly LeveRunner runner;
    private readonly WindowSystem windows = new("AutoLeve");
    private readonly MainWindow mainWindow;

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        ECommonsMain.Init(pluginInterface, this);

        config = Svc.PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        runner = new LeveRunner(config);
        mainWindow = new MainWindow(config, runner);
        windows.AddWindow(mainWindow);

        Svc.PluginInterface.UiBuilder.Draw += windows.Draw;
        Svc.PluginInterface.UiBuilder.OpenMainUi += mainWindow.Toggle;
        Svc.ClientState.TerritoryChanged += OnTerritoryChanged;
        Svc.Commands.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = "開關視窗；/autoleve start 開始，/autoleve stop 停止",
        });
    }

    public void Dispose()
    {
        Svc.Commands.RemoveHandler(Command);
        Svc.ClientState.TerritoryChanged -= OnTerritoryChanged;
        Svc.PluginInterface.UiBuilder.OpenMainUi -= mainWindow.Toggle;
        Svc.PluginInterface.UiBuilder.Draw -= windows.Draw;
        windows.RemoveAllWindows();
        runner.Dispose();
        ECommonsMain.Dispose();
    }

    private void OnCommand(string command, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "start":
                runner.Start();
                break;
            case "stop":
                runner.Stop("已手動停止");
                break;
            default:
                mainWindow.Toggle();
                break;
        }
    }

    private void OnTerritoryChanged(ushort territory) => runner.Stop("已切換區域，停止執行");
}
