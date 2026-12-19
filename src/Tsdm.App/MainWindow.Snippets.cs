using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Tools ▸ Code Snippets Manager... (P2-007 §4).</summary>
public sealed partial class MainWindow
{
    /// <summary>The user snippet root (<c>$XDG_DATA_HOME/tsdm/snippets</c>); replaceable in tests.</summary>
    internal string SnippetUserRoot { get; set; } = CodeSnippetLibrary.UserRoot(AppPaths.Resolve(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetEnvironmentVariable));

    /// <summary>Raised with the manager before it shows, so tests can replace its pickers.</summary>
    internal event Action<CodeSnippetsManagerDialog>? SnippetsManagerOpening;

    private async Task OpenSnippetsManagerAsync()
    {
        var language = ((DesktopApp)Avalonia.Application.Current!).Language;
        var dialog = new CodeSnippetsManagerDialog(language, SnippetUserRoot) { RequestedThemeVariant = RequestedThemeVariant };
        SnippetsManagerOpening?.Invoke(dialog);
        await dialog.ShowDialog<bool?>(this);
    }
}
