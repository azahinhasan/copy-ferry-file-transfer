using System.Windows;

namespace CopyFerry.App.Strings;

/// <summary>Reads UI text from Strings.*.xaml for code that builds messages (view models, dialogs).</summary>
public static class Text
{
    public static string Get(string key) => Application.Current?.TryFindResource(key) as string ?? key;

    public static string Format(string key, params object[] args) => string.Format(Get(key), args);
}
