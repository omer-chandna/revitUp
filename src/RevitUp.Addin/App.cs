using System.Reflection;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitUp.Addin.Bridge;
using RevitUp.Addin.Handlers;
using RevitUp.Core.Protocol;

namespace RevitUp.Addin;

/// <summary>
/// Revit 2026 entry point for RevitUp. Registers the ribbon panel, initializes the
/// ExternalEvent UI-thread dispatcher, and starts the loopback MCP bridge server.
/// </summary>
public sealed class App : IExternalApplication
{
    internal static CommandRouter Router { get; } = new();
    internal static RevitEventDispatcher? Dispatcher { get; private set; }
    internal static LocalBridgeServer? BridgeServer { get; private set; }

    public Result OnStartup(UIControlledApplication application)
    {
        try
        {
            Dispatcher = new RevitEventDispatcher(Router);
            Dispatcher.Initialize();

            BridgeServer = new LocalBridgeServer(
                (req, ct) => Dispatcher.DispatchAsync(req, ct),
                application.ControlledApplication.VersionNumber);

            BridgeServer.Start(BridgeConnectionInfo.DefaultPort);

            CreateRibbonPanel(application);
            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            TaskDialog.Show("RevitUp Startup Error", $"Failed to initialize RevitUp add-in:\n{ex.Message}");
            return Result.Failed;
        }
    }

    public Result OnShutdown(UIControlledApplication application)
    {
        BridgeServer?.Dispose();
        BridgeServer = null;
        return Result.Succeeded;
    }

    private static void CreateRibbonPanel(UIControlledApplication application)
    {
        var panel = application.CreateRibbonPanel("RevitUp");
        var assemblyPath = Assembly.GetExecutingAssembly().Location;

        var toggleBridgeBtn = new PushButtonData(
            "RevitUp_ToggleBridge",
            "Bridge\nOn / Off",
            assemblyPath,
            typeof(ToggleBridgeCommand).FullName)
        {
            ToolTip = "Start or stop the local RevitUp MCP bridge listener (127.0.0.1)."
        };

        var readOnlyBtn = new PushButtonData(
            "RevitUp_ReadOnly",
            "Read-Only\nMode",
            assemblyPath,
            typeof(ToggleReadOnlyCommand).FullName)
        {
            ToolTip = "Toggle Read-Only Mode. When enabled, AI agents can inspect and export previews but cannot create or edit sheets."
        };

        var statusBtn = new PushButtonData(
            "RevitUp_Status",
            "Bridge\nStatus",
            assemblyPath,
            typeof(BridgeStatusCommand).FullName)
        {
            ToolTip = "Show RevitUp bridge status, localhost port, and config file path."
        };

        panel.AddItem(toggleBridgeBtn);
        panel.AddItem(readOnlyBtn);
        panel.AddItem(statusBtn);
    }
}

[Transaction(TransactionMode.Manual)]
public sealed class ToggleBridgeCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        if (App.BridgeServer is null)
        {
            TaskDialog.Show("RevitUp", "Bridge server was not initialized.");
            return Result.Failed;
        }

        if (App.BridgeServer.IsRunning)
        {
            App.BridgeServer.Stop();
            TaskDialog.Show("RevitUp", "RevitUp MCP bridge stopped.");
        }
        else
        {
            App.BridgeServer.Start(BridgeConnectionInfo.DefaultPort);
            TaskDialog.Show("RevitUp", $"RevitUp MCP bridge started on 127.0.0.1:{App.BridgeServer.Port}.");
        }

        return Result.Succeeded;
    }
}

[Transaction(TransactionMode.Manual)]
public sealed class ToggleReadOnlyCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        App.Router.ReadOnlyMode = !App.Router.ReadOnlyMode;
        var state = App.Router.ReadOnlyMode ? "ENABLED (sheet edits blocked)" : "DISABLED (sheet assembly allowed)";
        TaskDialog.Show("RevitUp", $"Read-Only Mode is now {state}.");
        return Result.Succeeded;
    }
}

[Transaction(TransactionMode.Manual)]
public sealed class BridgeStatusCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        var running = App.BridgeServer?.IsRunning == true;
        var port = App.BridgeServer?.Port ?? 0;
        var mode = App.Router.ReadOnlyMode ? "Read-Only" : "Read / Sheet Assembly";
        var configPath = BridgeConnectionInfo.GetDefaultConfigPath();

        TaskDialog.Show(
            "RevitUp Bridge Status",
            $"Status: {(running ? $"Running on 127.0.0.1:{port}" : "Stopped")}\n" +
            $"Mode: {mode}\n" +
            $"Connection file: {configPath}");

        return Result.Succeeded;
    }
}
