using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using AvaloniaEdit;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Read-only error log document tab with a filter box (OE-004 §6.11).</summary>
internal sealed class ErrorLogView : DockPanel
{
    private readonly Localizer _language;
    private IReadOnlyList<ErrorLogEntry> _entries = [];

    public ErrorLogView(Localizer language, ObjectExplorerNode serverRoot, int archiveNumber)
    {
        _language = language;
        ServerRoot = serverRoot;
        ArchiveNumber = archiveNumber;

        FilterBox = new TextBox
        {
            Name = "ErrorLogFilter",
            PlaceholderText = language["ErrorLogFilterPlaceholder"],
            MinWidth = 240,
            IsEnabled = false
        };
        FilterBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ErrorLogFilterName"));
        FilterBox.TextChanged += (_, _) => ApplyFilter();

        var filterLabel = new Label
        {
            Content = language["ErrorLogFilterLabel"],
            Target = FilterBox,
            VerticalAlignment = VerticalAlignment.Center
        };

        Status = new TextBlock
        {
            Name = "ErrorLogStatus",
            Text = language["ErrorLogLoading"],
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        };

        var toolbar = new DockPanel { Margin = new Avalonia.Thickness(6, 4) };
        DockPanel.SetDock(filterLabel, Avalonia.Controls.Dock.Left);
        DockPanel.SetDock(FilterBox, Avalonia.Controls.Dock.Left);
        FilterBox.Margin = new Avalonia.Thickness(4, 0, 12, 0);
        toolbar.Children.Add(filterLabel);
        toolbar.Children.Add(FilterBox);
        toolbar.Children.Add(Status);

        Editor = new TextEditor
        {
            Name = "ErrorLogText",
            IsReadOnly = true,
            WordWrap = false,
            ShowLineNumbers = false,
            Padding = new Avalonia.Thickness(6, 0, 0, 0),
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
        };
        Editor.Classes.Add("messagesText");
        Editor.SetValue(MainWindow.IsTextEditorProperty, true);
        Editor.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ErrorLogTextName"));

        DockPanel.SetDock(toolbar, Avalonia.Controls.Dock.Top);
        Children.Add(toolbar);
        Children.Add(Editor);
    }

    internal ObjectExplorerNode ServerRoot { get; }
    internal int ArchiveNumber { get; }
    internal TextBox FilterBox { get; }
    internal TextBlock Status { get; }
    internal TextEditor Editor { get; }

    /// <summary>Shows the loaded entries and enables filtering.</summary>
    internal void ShowEntries(IReadOnlyList<ErrorLogEntry> entries)
    {
        _entries = entries;
        FilterBox.IsEnabled = true;
        ApplyFilter();
    }

    /// <summary>Replaces the content with a load failure message.</summary>
    internal void ShowError(string message)
    {
        _entries = [];
        FilterBox.IsEnabled = false;
        Editor.Text = string.Empty;
        Status.Text = _language.Format("ErrorLogLoadFailed", message);
    }

    private void ApplyFilter()
    {
        if (!FilterBox.IsEnabled)
            return;
        var shown = ErrorLogViewer.Filter(_entries, FilterBox.Text);
        Editor.Text = ErrorLogViewer.FormatText(shown);
        Status.Text = _language.Format("ErrorLogEntryCount", shown.Count, _entries.Count);
    }
}
