using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class ObjectExplorerMaintenanceDialog : Window
{
    public ObjectExplorerMaintenanceDialog(
        Localizer language,
        string actionLabel,
        ObjectExplorerMaintenanceTarget target,
        bool confirm,
        Func<CancellationToken, Task> run)
    {
        Name = "ObjectExplorerMaintenanceDialog";
        Title = actionLabel;
        Width = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var message = new TextBlock
        {
            Text = target.Name is { } name
                ? language.Format("ObjectExplorerMaintenanceItem", name, target.Database, target.Schema, target.Table)
                : language.Format("ObjectExplorerMaintenanceAll", target.Database, target.Schema, target.Table),
            TextWrapping = TextWrapping.Wrap
        };
        var progress = new ProgressBar { IsIndeterminate = true, IsVisible = false };
        progress.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ObjectExplorerMaintenanceProgress"));
        var ok = new Button
        {
            Name = "Ok",
            Content = actionLabel,
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsVisible = confirm,
            Classes = { "accent" }
        };
        var cancel = new Button
        {
            Name = "Cancel",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsCancel = true
        };
        cancel.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogCancel"));

        CancellationTokenSource? running = null;
        Closing += (_, args) =>
        {
            if (running is null)
                return;

            args.Cancel = true;
            RequestCancellation();
        };
        cancel.Click += (_, _) =>
        {
            if (running is null)
                Close();
            else
                RequestCancellation();
        };
        ok.Click += async (_, _) => await ExecuteAsync();
        if (!confirm)
            Opened += async (_, _) => await ExecuteAsync();

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 14,
            Children =
            {
                message,
                progress,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { ok, cancel }
                }
            }
        };

        void RequestCancellation()
        {
            cancel.IsEnabled = false;
            running?.Cancel();
        }

        async Task ExecuteAsync()
        {
            using var cancellation = new CancellationTokenSource();
            running = cancellation;
            ok.IsVisible = false;
            progress.IsVisible = true;
            cancel.Focus();
            try
            {
                await run(cancellation.Token);
            }
            finally
            {
                running = null;
                Close();
            }
        }
    }
}
