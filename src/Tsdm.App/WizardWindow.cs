using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using Tsdm.Core;

namespace Tsdm.App;

/// <param name="IsIncluded">Optional: false skips the page for the current choices.</param>
/// <param name="BeforeNext">Optional check run when Next leaves the page; false keeps the page shown.</param>
public sealed record WizardPage(string Title, Control Content, Func<bool> IsValid,
    string? Instruction = null, Uri? HelpUri = null, Func<bool>? IsIncluded = null,
    Func<Task<bool>>? BeforeNext = null);

public sealed class WizardWindow : Window
{
    private readonly Localizer _language = ((DesktopApp)Application.Current!).Language;
    private readonly WizardNavigation _navigation;
    private readonly WizardPage[] _pages;
    private readonly Func<IProgress<WizardProgress>, CancellationToken, Task>? _execute;
    private readonly WizardExecutionView? _execution;
    private readonly bool _keepOpenOnCancel;
    private readonly Func<bool>? _hasCustomErrors;
    private readonly Action<Exception>? _onExecutionFailed;
    private readonly Action<bool>? _onExecutionCompleted;
    private readonly TextBlock _title = new() { FontWeight = FontWeight.Bold };
    private readonly TextBlock _instruction = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly ContentControl _page = new();
    private readonly HyperlinkButton _help = new() { HorizontalAlignment = HorizontalAlignment.Right };
    private readonly StackPanel _steps = new() { Name = "WizardSteps", Spacing = 4 };
    private readonly Button _previous;
    private readonly Button _next;
    private readonly Button _finish;
    private readonly Button _cancel;
    private CancellationTokenSource? _run;
    private bool _leaving;

    /// <summary>Whether the wizard has focus when its run finishes (SH-005 §7 rule 3). Replaceable
    /// for headless tests.</summary>
    internal Func<bool> HasFocusOnFinish { get; set; }
    private bool _confirming;

    public WizardWindow(string title, IEnumerable<WizardPage> pages, string? executionTitle = null,
        Func<IProgress<WizardProgress>, CancellationToken, Task>? execute = null, Uri? executionHelp = null,
        int initialStep = 0, bool finishFromSummary = false, Control? executionContent = null,
        string? executionInstruction = null, bool keepOpenOnCancel = false,
        Func<bool>? hasExecutionErrors = null, Action<Exception>? onExecutionFailed = null,
        Action<bool>? onExecutionCompleted = null)
    {
        Title = title;
        HasFocusOnFinish = () => IsActive;
        _keepOpenOnCancel = keepOpenOnCancel;
        _hasCustomErrors = hasExecutionErrors;
        _onExecutionFailed = onExecutionFailed;
        _onExecutionCompleted = onExecutionCompleted;
        Width = 740;
        Height = 640;
        MinWidth = 540;
        MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var setupPages = pages.ToArray();
        _navigation = new WizardNavigation(setupPages.Select(page => page.IsValid), initialStep,
            hasExecution: execute is not null, finishFromSummary: finishFromSummary,
            included: setupPages.Select(page => page.IsIncluded));
        _execute = execute;
        if (execute is null)
            _pages = setupPages;
        else
        {
            ArgumentNullException.ThrowIfNull(executionTitle);
            Control content;
            if (executionContent is not null)
                content = executionContent;
            else
            {
                _execution = new WizardExecutionView(this, _language);
                content = _execution;
            }
            _pages = [.. setupPages, new WizardPage(executionTitle, content, () => true,
                Instruction: executionInstruction, HelpUri: executionHelp)];
        }

        _title.Bind(TextBlock.FontSizeProperty, new DynamicResourceExtension("WizardTitleFontSize"));
        _help.Bind(ContentProperty, LocExtension.Bind(_language, "ErrorHelp"));
        _previous = MakeButton("WizardPrevious");
        _next = MakeButton("WizardNext");
        _finish = MakeButton("WizardFinish");
        _finish.IsVisible = execute is not null;
        _cancel = MakeButton("WizardCancel");
        _cancel.IsCancel = true;
        _previous.Click += (_, _) => Visit(_navigation.PreviousStep);
        _next.Click += async (_, _) =>
        {
            if (!_navigation.CanNext || _leaving)
                return;

            if (_pages[_navigation.Current].BeforeNext is { } beforeNext)
            {
                var page = _navigation.Current;
                _leaving = true;
                RefreshValidation();
                try
                {
                    if (!await beforeNext() || _navigation.Current != page || !_navigation.CanNext)
                        return;
                }
                finally
                {
                    _leaving = false;
                    RefreshValidation();
                }
            }

            if (_navigation.IsLastSetupStep)
                await RunAsync();
            else
            {
                _navigation.Next();
                ShowPage();
            }
        };
        _finish.Click += async (_, _) =>
        {
            if (_navigation.IsComplete)
                Close();
            else
                await RunAsync();
        };
        _cancel.Click += (_, _) => Close();
        Closing += (_, args) =>
        {
            if (!_navigation.IsRunning)
                return;

            args.Cancel = true;
            _ = ConfirmCancellationAsync();
        };
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F1), Command = new HelpCommand(this) });

        var header = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 14,
            Children =
            {
                new PathIcon
                {
                    Width = 28, Height = 28,
                    Data = Geometry.Parse("M4 2 H20 V23 H4 Z M6 4 V21 H18 V4 Z M8 7 H16 V9 H8 Z M8 12 H16 V14 H8 Z M8 17 H13 V19 H8 Z")
                },
                _title
            }
        };
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("190,*") };
        body.Children.Add(Panel(new ScrollViewer { Content = _steps }, new Thickness(0, 0, 1, 0), 12));
        var pageLayout = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*"), Margin = new Thickness(20, 12) };
        pageLayout.Children.Add(_help);
        pageLayout.Children.Add(_instruction);
        pageLayout.Children.Add(_page);
        Grid.SetRow(_instruction, 1);
        Grid.SetRow(_page, 2);
        Grid.SetColumn(pageLayout, 1);
        body.Children.Add(pageLayout);

        var footer = new StackPanel
        {
            Name = "WizardFooter",
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { _previous, _next, _finish, _cancel }
        };
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        var footerPanel = Panel(footer, new Thickness(0, 1, 0, 0), 12);
        layout.Children.Add(Panel(header, new Thickness(0, 0, 0, 1), 16));
        layout.Children.Add(body);
        layout.Children.Add(footerPanel);
        Grid.SetRow(body, 1);
        Grid.SetRow(footerPanel, 2);
        Content = layout;
        ShowPage();
    }

    // Call after edits that change any page's validation result.
    public void RefreshValidation()
    {
        _previous.IsEnabled = _navigation.CanPrevious && !_leaving;
        _next.IsEnabled = _navigation.CanNext && !_leaving;
        _finish.IsEnabled = _navigation.CanFinish && !_leaving;
        _cancel.IsEnabled = _run?.IsCancellationRequested != true;
    }

    private void Visit(int index)
    {
        if (!_navigation.CanVisit(index))
            return;

        _navigation.Visit(index);
        ShowPage();
    }

    private void ShowPage()
    {
        var current = _pages[_navigation.Current];
        _title.Text = current.Title;
        _instruction.Text = current.Instruction;
        _instruction.IsVisible = !string.IsNullOrEmpty(current.Instruction);
        _help.NavigateUri = current.HelpUri;
        _help.IsEnabled = current.HelpUri is not null;
        _page.Content = current.Content;
        RefreshPages();
    }

    /// <summary>Rebuilds the step list and buttons; call after a choice that adds or removes pages.</summary>
    public void RefreshPages()
    {
        if (_execute is null)
        {
            bool isLastStep = _navigation.IsLastSetupStep;
            _next.IsVisible = !isLastStep;
            _cancel.Content = _language[isLastStep ? "Close" : "WizardCancel"];
        }
        _steps.Children.Clear();
        for (var i = 0; i < _pages.Length; i++)
        {
            var index = i;
            if (index < _navigation.ExecutionStep && !_navigation.IsIncluded(index))
                continue;
            if (_navigation.CanVisit(index))
            {
                var link = new HyperlinkButton { Content = _pages[index].Title, Padding = new Thickness(8, 6) };
                link.Click += (_, _) => Visit(index);
                _steps.Children.Add(link);
                continue;
            }

            var active = _navigation.Current == index;
            var text = new TextBlock
            {
                Text = _pages[index].Title,
                TextWrapping = TextWrapping.Wrap,
                FontWeight = active ? FontWeight.SemiBold : FontWeight.Normal
            };
            var row = new Border { Child = text, Padding = new Thickness(8, 6) };
            if (active)
            {
                row.Name = "WizardCurrentStep";
                row.BorderThickness = new Thickness(3, 0, 0, 0);
                row.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("SystemControlHighlightAccentBrush"));
                row.Bind(Border.BackgroundProperty, new DynamicResourceExtension("SystemControlBackgroundListLowBrush"));
                AutomationProperties.SetItemStatus(text, _language["WizardCurrent"]);
            }
            else if (index > _navigation.Current)
                text.Bind(ForegroundProperty, new DynamicResourceExtension("SystemControlDisabledBaseMediumLowBrush"));

            _steps.Children.Add(row);
        }
        RefreshValidation();
    }

    /// <summary>Requests cancellation of an active execution without showing the close-confirmation dialog
    /// (used by Performing Operation's Stop button, P2-010 §4).</summary>
    internal void RequestStopExecution()
    {
        if (_run is { IsCancellationRequested: false } run)
        {
            run.Cancel();
            RefreshValidation();
        }
    }

    private async Task RunAsync()
    {
        if (_execute is null || !_navigation.Start())
            return;

        using var run = new CancellationTokenSource();
        _run = run;
        Exception? failure = null;
        ShowPage();
        try
        {
            await _execute(new Progress<WizardProgress>(update =>
            {
                if (ReferenceEquals(_run, run))
                    _execution?.Update(update);
            }), run.Token);
        }
        catch (OperationCanceledException) when (run.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            failure = exception;
        }
        finally
        {
            // Process reports already posted by the completed operation before finalizing the view.
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            if (failure is not null)
            {
                _execution?.ShowFailure(failure);
                _onExecutionFailed?.Invoke(failure);
            }
            _navigation.Complete();
            _run = null;
            _execution?.Complete(run.IsCancellationRequested);
            _onExecutionCompleted?.Invoke(run.IsCancellationRequested);
            if (_keepOpenOnCancel)
            {
                _finish.IsVisible = false;
                _cancel.Content = _language["Close"];
            }
            RefreshValidation();
            var hasErrors = _execution?.HasErrors ?? _hasCustomErrors?.Invoke() ?? false;
            if (!run.IsCancellationRequested && Owner is MainWindow main)
                main.Notifications.AddIfUnfocused(HasFocusOnFinish(), Title ?? string.Empty,
                    _language[hasErrors ? "WizardNotificationFailed" : "WizardNotificationSucceeded"]);
        }

        if (run.IsCancellationRequested && !_keepOpenOnCancel)
            Close();
    }

    private async Task ConfirmCancellationAsync()
    {
        if (_run is not { IsCancellationRequested: false } run || _confirming)
            return;

        _confirming = true;
        var keepRunning = MakeButton("WizardKeepRunning");
        keepRunning.IsDefault = true;
        keepRunning.IsCancel = true;
        var stop = MakeButton("WizardStop");
        var message = new TextBlock { TextWrapping = TextWrapping.Wrap };
        message.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, "WizardConfirmCancel"));
        var confirmation = new Window
        {
            Width = 380,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 16,
                Children =
                {
                    message, new StackPanel
                    {
                        Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8, Children = { keepRunning, stop }
                    }
                }
            }
        };
        confirmation.Bind(TitleProperty, LocExtension.Bind(_language, "WizardStop"));
        keepRunning.Click += (_, _) => confirmation.Close(false);
        stop.Click += (_, _) => confirmation.Close(true);
        try
        {
            if (await confirmation.ShowDialog<bool>(this) && ReferenceEquals(_run, run))
            {
                await run.CancelAsync();
                RefreshValidation();
            }
        }
        finally
        {
            _confirming = false;
        }
    }

    private Button MakeButton(string key)
    {
        var button = new Button { Name = key, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        button.Bind(ContentProperty, LocExtension.Bind(_language, key));
        return button;
    }

    private static Border Panel(Control child, Thickness border, double padding)
    {
        var panel = new Border { Child = child, BorderThickness = border, Padding = new Thickness(padding) };
        panel.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        return panel;
    }

    private sealed class HelpCommand(WizardWindow window) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public async void Execute(object? parameter)
        {
            if (window._help.NavigateUri is { } uri)
                await window.Launcher.LaunchUriAsync(uri);
        }
    }
}
