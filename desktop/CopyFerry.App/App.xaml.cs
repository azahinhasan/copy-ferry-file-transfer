using CopyFerry.App.Services;
using CopyFerry.App.Strings;
using CopyFerry.App.Views;
using CopyFerry.App.Themes;
using CopyFerry.App.ViewModels;
using CopyFerry.Core.Clipboard;
using CopyFerry.Core.Pairing;
using CopyFerry.Core.Protocol;
using CopyFerry.Core.Security;
using CopyFerry.Core.Storage;
using CopyFerry.Core.Transfers;
using CopyFerry.Server;
using System.IO;
using System.Reflection;
using System.Windows;

namespace CopyFerry.App;

public partial class App : Application
{
    CopyFerryServer? _server;
    Mutex? _instance;
    ClipboardMonitor? _clipboard;

    /// <summary>%LOCALAPPDATA%\CopyFerry (SPEC section 12).</summary>
    static string DataRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CopyFerry");

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        WindowsShell.FinishUpdate(e.Args);
        if (!BecomeSingleInstance()) return;
        ThemeManager.Init(AppTheme.System);

        var db = new Database(Path.Combine(DataRoot, "copyferry.db"));
        var settings = new SettingsStore(db);
        var devices = new DeviceStore(db);
        var pairing = new PairingService(devices, TimeProvider.System);
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
        var hub = new ConnectionHub(devices, settings.PcId, () => settings.DeviceName, version);
        var cert = CertificateStore.LoadOrCreate(Path.Combine(DataRoot, "cert.bin"));
        // shortcut: fixed to Downloads\CopyFerry; the saveFolder setting arrives with the full Settings page in M7.
        var transfers = new TransferManager(() => WindowsShell.DefaultSaveFolder);
        var clipboard = new ClipboardService(TimeProvider.System);
        var history = new HistoryStore(db, TimeProvider.System);
        history.Prune();
        transfers.Finished += history.Record;
        WindowsShell.SyncStartWithWindows(settings);

        try
        {
            _server = await CopyFerryServer.StartAsync(cert, pairing, devices, hub, transfers, settings.Port);
        }
        catch (IOException)
        {
            MessageDialog.Inform(Text.Get("App.Name"),
                Text.Format("Error.ServerStart", settings.Port, settings.Port + CopyFerryServer.PortAttempts - 1));
            Shutdown(1);
            return;
        }

        var services = new AppServices(settings, devices, pairing, hub, transfers, history, clipboard, CertificateStore.Fingerprint(cert), _server.Port);
        MainWindow = new MainWindow { DataContext = new MainViewModel(services) };
        if (e.Args.Contains(WindowsShell.MinimizedArg)) MainWindow.WindowState = WindowState.Minimized;
        MainWindow.Show();
        Wire(services);
    }

    /// <summary>Connects the server's messages to transfers and the clipboard (SPEC sections 8 to 10).</summary>
    void Wire(AppServices s)
    {
        s.Hub.MessageReceived += (deviceId, m) =>
        {
            switch (m.Type)
            {
                case MessageTypes.TransferCancel:
                case MessageTypes.TransferFailed:
                case MessageTypes.TransferReject:
                    if (TryData<TransferEndData>(m) is { } end) s.Transfers.RemoteEnded(deviceId, end.TransferId, m.Type == MessageTypes.TransferCancel, end.Code);
                    break;
                case MessageTypes.ClipboardPush:
                    if (s.Clipboard.OnRemote(TryData<ClipboardData>(m)) is { } text) Dispatcher.BeginInvoke(() => ClipboardMonitor.SetText(text));
                    break;
            }
        };
        // Tell the phone why a transfer stopped on this side; drop what a vanished phone can no longer finish.
        s.Transfers.EndedHere += t => _ = s.Hub.SendAsync(t.DeviceId, t.State == TransferState.Cancelled
            ? Envelope.Create(MessageTypes.TransferCancel, new TransferEndData(t.Id))
            : Envelope.Create(MessageTypes.TransferFailed, new TransferEndData(t.Id, t.ErrorCode)));
        s.Hub.Changed += () =>
        {
            foreach (var d in s.Devices.List().Where(d => !s.Hub.IsConnected(d.Id))) s.Transfers.DeviceOffline(d.Id);
        };
        // Copies on this PC go to every connected phone (clipboardSend: Automatically).
        _clipboard = new ClipboardMonitor(MainWindow, text =>
        {
            if (s.Clipboard.OnLocalCopy(text) is { } data) Broadcast(s, data);
        });
    }

    public static void Broadcast(AppServices s, ClipboardData data)
    {
        foreach (var d in s.Connected) _ = s.Hub.SendAsync(d.Id, Envelope.Create(MessageTypes.ClipboardPush, data));
    }

    static T? TryData<T>(Envelope m) where T : class
    {
        try { return m.DataAs<T>(); } catch (System.Text.Json.JsonException) { return null; }
    }

    /// <summary>One copy per user (SPEC section 12). A second launch brings the first window forward and exits.</summary>
    bool BecomeSingleInstance()
    {
        _instance = new Mutex(true, @"Local\CopyFerry.Instance", out var first);
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\CopyFerry.Show");
        if (!first)
        {
            show.Set();
            Shutdown(0);
            return false;
        }
        new Thread(() =>
        {
            while (show.WaitOne()) Dispatcher.BeginInvoke(() =>
            {
                if (MainWindow == null) return;
                if (MainWindow.WindowState == WindowState.Minimized) MainWindow.WindowState = WindowState.Normal;
                MainWindow.Show();
                MainWindow.Activate();
            });
        }) { IsBackground = true, Name = "single-instance" }.Start();
        return true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Stop Kestrel so the port is freed; bounded so a stuck connection cannot hang exit.
        _clipboard?.Dispose();
        _server?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3));
        base.OnExit(e);
    }
}
