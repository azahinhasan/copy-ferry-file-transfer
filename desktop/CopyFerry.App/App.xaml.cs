using CopyFerry.App.Strings;
using CopyFerry.App.Themes;
using CopyFerry.App.ViewModels;
using CopyFerry.Core.Pairing;
using CopyFerry.Core.Security;
using CopyFerry.Core.Storage;
using CopyFerry.Server;
using System.IO;
using System.Reflection;
using System.Windows;

namespace CopyFerry.App;

public partial class App : Application
{
    CopyFerryServer? _server;

    /// <summary>%LOCALAPPDATA%\CopyFerry (SPEC section 12).</summary>
    static string DataRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CopyFerry");

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ThemeManager.Init(AppTheme.System);

        var db = new Database(Path.Combine(DataRoot, "copyferry.db"));
        var settings = new SettingsStore(db);
        var devices = new DeviceStore(db);
        var pairing = new PairingService(devices, TimeProvider.System);
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
        var hub = new ConnectionHub(devices, settings.PcId, () => settings.DeviceName, version);
        var cert = CertificateStore.LoadOrCreate(Path.Combine(DataRoot, "cert.bin"));

        try
        {
            _server = await CopyFerryServer.StartAsync(cert, pairing, devices, hub, settings.Port);
        }
        catch (IOException)
        {
            MessageBox.Show(Text.Format("Error.ServerStart", settings.Port, settings.Port + CopyFerryServer.PortAttempts - 1),
                Text.Get("App.Name"), MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        var services = new AppServices(settings, devices, pairing, hub, CertificateStore.Fingerprint(cert), _server.Port);
        MainWindow = new MainWindow { DataContext = new MainViewModel(services) };
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Stop Kestrel so the port is freed; bounded so a stuck connection cannot hang exit.
        _server?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3));
        base.OnExit(e);
    }
}
