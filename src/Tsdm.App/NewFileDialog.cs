using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Template choice in <see cref="NewFileDialog"/> (SH-002 §6 File ▸ New ▸ File...).</summary>
public enum NewFileKind
{
    SqlQuery,
    TextFile
}

/// <summary>Modal New File dialog (SH-002 §6 File ▸ New ▸ File..., SH-007 §7.1 <c>Ctrl+Alt+N</c>):
/// lets the user choose <c>SQL Query</c> or <c>Text File</c>.</summary>
internal sealed class NewFileDialog : Window
{
    public NewFileDialog(Localizer language)
    {
        ArgumentNullException.ThrowIfNull(language);

        Bind(TitleProperty, LocExtension.Bind(language, "NewFileTitle"));
        Width = 340;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        CanMinimize = false;
        CanMaximize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var sqlItem = new ListBoxItem { Name = "SqlQueryItem", Tag = NewFileKind.SqlQuery };
        sqlItem.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "NewFileSqlQuery"));
        sqlItem.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewFileSqlQuery"));

        var textItem = new ListBoxItem { Name = "TextFileItem", Tag = NewFileKind.TextFile };
        textItem.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "NewFileTextFile"));
        textItem.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewFileTextFile"));

        TemplateList = new ListBox
        {
            Name = "NewFileTemplateList",
            SelectionMode = SelectionMode.Single,
            Items = { sqlItem, textItem },
            SelectedIndex = 0
        };
        TemplateList.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewFileTitle"));
        TemplateList.DoubleTapped += (_, _) => Submit();

        OpenButton = new Button
        {
            Name = "Open",
            MinWidth = 75,
            IsDefault = true,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Classes = { "accent" }
        };
        OpenButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "NewFileOpen"));
        OpenButton.Click += (_, _) => Submit();

        CancelButton = new Button
        {
            Name = "Cancel",
            MinWidth = 75,
            IsCancel = true,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        CancelButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ConnectionCancel"));
        CancelButton.Click += (_, _) => Close(null);

        TemplateList.SelectionChanged += (_, _) => OpenButton.IsEnabled = SelectedKind.HasValue;

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children =
            {
                TemplateList,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { OpenButton, CancelButton }
                }
            }
        };

        AddHandler(KeyDownEvent, HandleDialogKeyDown, RoutingStrategies.Tunnel);
        // Focus the selected item, not the list, so the first arrow key moves off it.
        Opened += (_, _) =>
            (TemplateList.ContainerFromIndex(TemplateList.SelectedIndex) ?? (Control)TemplateList).Focus();
    }

    public ListBox TemplateList { get; }

    public Button OpenButton { get; }

    public Button CancelButton { get; }

    public NewFileKind? SelectedKind =>
        (TemplateList.SelectedItem as ListBoxItem)?.Tag is NewFileKind kind ? kind : null;

    private void HandleDialogKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None)
            return;

        if (e.Key == Key.Enter)
        {
            if (Submit())
                e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close(null);
        }
    }

    private bool Submit()
    {
        if (SelectedKind is not { } kind)
            return false;

        Close(kind);
        return true;
    }
}
