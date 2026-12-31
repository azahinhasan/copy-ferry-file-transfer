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
using CopyFerry.Server.Network;
using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;

namespace CopyFerry.App;

public partial class App : Application
{
    CopyFerryServer? _server;
    Discovery? _discovery;
    Mutex? _instance;
    ClipboardMonitor? _clipboard;
    Tray? _tray;
    MainViewModel? _main;

    /// <summary>%LOCALAPPDATA%\CopyFerry (SPEC section 12).</summary>
    static string DataRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CopyFerry");

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (!BecomeSingleInstance(e.Args)) return;
        if (MenuSend(e.Args) is { } own) FromMenu(own.Device, own.Path);

        var db = new Database(Path.Combine(DataRoot, "copyferry.db"));
        var settings = new SettingsStore(db);
        ThemeManager.Init(ThemeManager.Parse(settings.Get("theme")));
        Prefs.Init(settings);
        var devices = new DeviceStore(db);
        var pairing = new PairingService(devices, TimeProvider.System);
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
        var hub = new ConnectionHub(devices, settings.PcId, () => settings.DeviceName, version);
        var cert = CertificateStore.LoadOrCreate(Path.Combine(DataRoot, "cert.bin"));
        var transfers = new TransferManager(() => settings.Get(SettingsViewModel.SaveFolderKey) ?? WindowsShell.DefaultSaveFolder);
        var clipboard = new ClipboardService(TimeProvider.System, new ClipboardStore(db));
        var history = new HistoryStore(db, TimeProvider.System);
        history.Prune();
        transfers.Finished += history.Record;
        WindowsShell.SyncStartWithWindows(settings);
        WindowsShell.SyncSendMenu(settings, devices.List());
        devices.Changed += () => Dispatcher.BeginInvoke(() => WindowsShell.SyncSendMenu(settings, devices.List()));

        try
        {
            _server = await CopyFerryServer.StartAsync(cert, pairing, devices, hub, transfers, settings.Port);
        }
        catch (IOException)
        {
            StartupError(Text.Format("Error.ServerStart", settings.Port, settings.Port + CopyFerryServer.PortAttempts - 1));
            Shutdown(1);
            return;
        }

        var services = new AppServices(settings, devices, pairing, hub, transfers, history, clipboard, CertificateStore.Fingerprint(cert), _server.Port,
            _discovery = Discovery.TryStart(hub.PcId, _server.Port));
        var window = new MainWindow(_main = new MainViewModel(services));
        MainWindow = window;
        _tray = new Tray(window);
        // Started with Windows: stay in the tray (or minimized when the tray is off).
        if (!e.Args.Contains(WindowsShell.MinimizedArg)) window.Show();
        else if (!Prefs.KeepInTray) { window.WindowState = WindowState.Minimized; window.Show(); }
        Wire(services, _tray);
    }

    /// <summary>Connects the server's messages to transfers and the clipboard (SPEC sections 8 to 10).</summary>
    void Wire(AppServices s, Tray tray)
    {
        s.Transfers.Approve = (deviceId, offer) => Dispatcher.InvokeAsync(() => AskAccept(s, deviceId, offer)).Task.Unwrap();
        s.Transfers.Finished += t =>
        {
            if (t.Direction == TransferDirection.Incoming && t.State == TransferState.Done)
                Dispatcher.BeginInvoke(() => tray.Notify(Text.Format("Transfer.ReceivedToast", Prefs.HideNames ? Text.Get("HiddenFile") : What(t.Files.Select(f => f.Info).ToArray()))));
        };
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
                    if (s.Clipboard.OnRemote(TryData<ClipboardData>(m), deviceId) is { } text) Dispatcher.BeginInvoke(() =>
                    {
                        ClipboardMonitor.SetText(text);
                        var preview = text.Length > 60 ? text[..60] + "…" : text;
                        tray.Notify(Text.Format("Clip.NewToast", Prefs.HideNames ? Text.Get("Clip.Hidden") : preview.ReplaceLineEndings(" ")));
                    });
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

    /// <summary>
    /// Accept files: Ask every time (REDESIGN section 5). The phone waits for the answer; no answer before the
    /// server's limit counts as Reject.
    /// </summary>
    async Task<bool> AskAccept(AppServices s, string deviceId, TransferOfferData offer)
    {
        if (!Prefs.AskBeforeAccepting) return true;
        var device = s.Devices.Get(deviceId)?.Name ?? Text.Get("Clip.Phone");
        _tray?.Notify(Text.Format("Ask.Toast", device));
        Ui.Reveal();
        var dialog = DialogContent.Ask(offer.Files.Length, device, Prefs.HideNames ? Text.Get("Ask.Hidden") : What(offer.Files));
        var answer = Ui.Show(dialog);
        if (await Task.WhenAny(answer, Task.Delay(s.Transfers.ApproveTimeout - TimeSpan.FromSeconds(2))) == answer) return answer.Result;
        Ui.Close(dialog, false);
        return false;
    }

    /// <summary>"report.pdf", or "Photos (12 items)" for several files.</summary>
    static string What(TransferFileInfo[] files) => files.Length == 1
        ? Path.GetFileName(files[0].RelativePath)
        : Text.Format("Transfer.Files", files[0].RelativePath.Split('/')[0], files.Length);

    /// <summary>Before the main window exists: a small window in the app's theme.</summary>
    static void StartupError(string message)
    {
        var text = new System.Windows.Controls.TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 18) };
        var ok = new System.Windows.Controls.Button { Content = Text.Get("Common.OK"), IsDefault = true, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Left };
        ok.SetResourceReference(FrameworkElement.StyleProperty, "Fill");
        var w = new Window
        {
            Title = Text.Get("App.Name"), Width = 440, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, FontSize = 14,
            Content = new System.Windows.Controls.StackPanel { Margin = new Thickness(24), Children = { text, ok } },
        };
        w.SetResourceReference(Control.BackgroundProperty, "Bg");
        w.SetResourceReference(Control.ForegroundProperty, "Text");
        w.SetResourceReference(Control.FontFamilyProperty, "Font");
        ThemeManager.SmoothText(w);
        w.SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(w);
        ok.Click += (_, _) => w.Close();
        w.ShowDialog();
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
    bool BecomeSingleInstance(string[] args)
    {
        _instance = new Mutex(true, @"Local\CopyFerry.Instance", out var first);
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\CopyFerry.Show");
        if (!first)
        {
            if (MenuSend(args) is { } send) Forward(send.Device, send.Path);
            else show.Set();
            Shutdown(0);
            return false;
        }
        new Thread(() =>
        {
            while (show.WaitOne()) Dispatcher.BeginInvoke(() =>
            {
                if (MainWindow is MainWindow w) w.Reveal();
            });
        }) { IsBackground = true, Name = "single-instance" }.Start();
        new Thread(ListenForMenu) { IsBackground = true, Name = "menu-pipe" }.Start();
        return true;
    }

    // ---- "Send with Copy Ferry" in Explorer: one process per picked file, each hands its path to the running app ----

    /// <summary>This user's pipe only (CurrentUserOnly also checks the owner on both ends).</summary>
    static string PipeName => "CopyFerry.Send." + Environment.UserName;

    static (string Device, string Path)? MenuSend(string[] args)
    {
        var at = Array.IndexOf(args, WindowsShell.SendArg);
        return at >= 0 && args.Length > at + 2 ? (args[at + 1], args[at + 2]) : null;
    }

    static void Forward(string device, string path)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(10_000); // the first copy may still be starting
            using var w = new StreamWriter(pipe);
            w.WriteLine(device);
            w.WriteLine(path);
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { }
    }

    void ListenForMenu()
    {
        while (true)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly);
                pipe.WaitForConnection();
                using var r = new StreamReader(pipe);
                if (r.ReadLine() is { } device && r.ReadLine() is { } path) Dispatcher.BeginInvoke(() => FromMenu(device, path));
            }
            catch (IOException) { } // a sender that quit half way
        }
    }

    readonly List<string> _menuPaths = [];
    string _menuDevice = "";
    System.Windows.Threading.DispatcherTimer? _menuTimer;

    /// <summary>Collects the burst (Explorer starts one process per file), then sends it as one pick.</summary>
    void FromMenu(string device, string path)
    {
        _menuDevice = device;
        _menuPaths.Add(path);
        if (_menuTimer == null)
        {
            _menuTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
            _menuTimer.Tick += (_, _) =>
            {
                if (_main == null) return; // still starting: try again at the next tick
                _menuTimer.Stop();
                var paths = _menuPaths.Where(p => File.Exists(p) || Directory.Exists(p)).Distinct().ToList();
                _menuPaths.Clear();
                if (paths.Count > 0 && _main.SendFromMenu(_menuDevice, paths)) _tray?.Notify(Text.Format("Menu.Sending", _main.Chip.Name));
            };
        }
        _menuTimer.Stop();
        _menuTimer.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Stop Kestrel so the port is freed; bounded so a stuck connection cannot hang exit.
        _clipboard?.Dispose();
        _tray?.Dispose();
        _discovery?.Dispose();
        _server?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3));
        base.OnExit(e);
    }
}
