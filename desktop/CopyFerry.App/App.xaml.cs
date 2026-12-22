using CopyFerry.App.Themes;
using CopyFerry.App.ViewModels;
using System.Windows;

namespace CopyFerry.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ThemeManager.Init(AppTheme.System);
        MainWindow = new MainWindow { DataContext = new MainViewModel() };
        MainWindow.Show();
    }
}
