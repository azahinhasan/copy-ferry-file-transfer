using System.Windows;

namespace CopyFerry.App.Services;

/// <summary>What the main window offers view models: messages, dialogs and the send/receive animation.</summary>
public interface IUiHost
{
    void Toast(string text, string? action, Action? onAction, Action? onExpired);
    Task<bool> ShowDialog(FrameworkElement content);
    /// <summary>Closes <paramref name="content"/> (null: the open dialog), or drops it if it is still waiting its turn.</summary>
    void CloseDialog(FrameworkElement? content, bool result);
    FrameworkElement? Dialog { get; }
    void FlyOut(string kind);
    void FlyIn(string kind);
    void Reveal();
}

/// <summary>Static front for <see cref="IUiHost"/>. Calls before the window exists are dropped (or answer false).</summary>
public static class Ui
{
    public static IUiHost? Host { get; set; }

    /// <summary>A message from the bottom for 4.2 s, with an optional action such as Undo.
    /// <paramref name="onExpired"/> runs when it closes without the action.</summary>
    public static void Toast(string text, string? action = null, Action? onAction = null, Action? onExpired = null)
    {
        if (Host != null) Host.Toast(text, action, onAction, onExpired);
        else onExpired?.Invoke();
    }

    public static Task<bool> Show(FrameworkElement content) => Host?.ShowDialog(content) ?? Task.FromResult(false);

    public static void Close(bool result) => Host?.CloseDialog(null, result);

    /// <summary>Closes <paramref name="content"/> if it is open or waiting; other dialogs stay.</summary>
    public static void Close(FrameworkElement content, bool result) => Host?.CloseDialog(content, result);

    /// <summary>Title, one line, a filled confirm button and a small cancel button.</summary>
    public static Task<bool> Confirm(string title, string body, string ok, string cancel) =>
        Show(Views.DialogContent.Confirm(title, body, ok, cancel));

    public static void FlyOut(string kind) => Host?.FlyOut(kind);
    public static void FlyIn(string kind) => Host?.FlyIn(kind);

    /// <summary>Brings the window back from the tray or the taskbar.</summary>
    public static void Reveal() => Host?.Reveal();
}
