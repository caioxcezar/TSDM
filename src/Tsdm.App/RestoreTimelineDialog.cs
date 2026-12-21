using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Result returned by <see cref="RestoreTimelineDialog"/>: null <see cref="TargetTime"/>
/// restores to the last backup taken; non-null restores to a specific point in time.</summary>
internal sealed record RestoreTimelineSelection(DateTime? TargetTime);

/// <summary>Backup Timeline dialog (P2-012 §5): slider over the backup interval and date/time
/// inputs to choose a point in time, or restore to the last backup taken.</summary>
internal sealed class RestoreTimelineDialog : Window
{
    private const string FullBrushKey = "RestoreTimelineFullBrush";
    private const string DifferentialBrushKey = "RestoreTimelineDifferentialBrush";
    private const string LogBrushKey = "RestoreTimelineLogBrush";
    private const string OtherBrushKey = "RestoreTimelineOtherBrush";
    private const string MarkerBrushKey = "RestoreTimelineMarkerBrush";
    private const string CaptionFontSizeKey = "RestoreTimelineCaptionFontSize";

    private readonly Localizer _language;
    private readonly IReadOnlyList<RestoreBackupSet> _sets;
    private readonly RestoreTimelineRange _range;
    private readonly RadioButton _lastBackup = new() { Name = "RestoreTimelineLastBackup", GroupName = "RestoreTimelineMode" };
    private readonly RadioButton _specificTime = new() { Name = "RestoreTimelineSpecificTime", GroupName = "RestoreTimelineMode" };
    private readonly TextBox _dateBox = new() { Name = "RestoreTimelineDate", Width = 140 };
    private readonly TextBox _timeBox = new() { Name = "RestoreTimelineTime", Width = 120 };
    private readonly TextBlock _error = new() { Name = "RestoreTimelineError", TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly Slider _slider = new() { Name = "RestoreTimelineSlider" };
    private readonly Canvas _track = new() { Name = "RestoreTimelineTrack", Height = 26, ClipToBounds = true };
    private readonly Border _marker = new() { Name = "RestoreTimelineMarker", Width = 2, Height = 26 };
    private readonly TextBlock _summary = new() { Name = "RestoreTimelineSummary", TextWrapping = TextWrapping.Wrap };
    private readonly Button _ok;
    private DateTime _selectedTime;
    private bool _updating;

    public RestoreTimelineDialog(
        Localizer language,
        string? databaseName,
        IReadOnlyList<RestoreBackupSet> sets,
        RestoreTimelineRange range,
        DateTime? currentTargetTime)
    {
        _language = language;
        _sets = sets;
        _range = range;
        _selectedTime = currentTargetTime ?? range.End;

        Name = "RestoreTimelineDialog";
        Title = string.IsNullOrWhiteSpace(databaseName)
            ? language["RestoreTimelineTitle"]
            : language.Format("RestoreTimelineTitleWithName", databaseName);
        Width = 560;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _lastBackup.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "RestoreTimelineLastBackup"));
        _specificTime.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "RestoreTimelineSpecificTime"));
        _lastBackup.IsChecked = currentTargetTime is null;
        _specificTime.IsChecked = currentTargetTime is not null;
        _lastBackup.IsCheckedChanged += (_, _) =>
        {
            if (!_updating && _lastBackup.IsChecked == true)
                SyncMode();
        };
        _specificTime.IsCheckedChanged += (_, _) =>
        {
            if (!_updating && _specificTime.IsChecked == true)
                SyncMode();
        };

        AutomationProperties.SetName(_dateBox, language["RestoreTimelineDateLabel"]);
        AutomationProperties.SetName(_timeBox, language["RestoreTimelineTimeLabel"]);
        _dateBox.PropertyChanged += (_, args) =>
        {
            if (!_updating && args.Property == TextBox.TextProperty)
                OnDateTimeEdited();
        };
        _timeBox.PropertyChanged += (_, args) =>
        {
            if (!_updating && args.Property == TextBox.TextProperty)
                OnDateTimeEdited();
        };

        _error.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("ErrorForegroundBrush"));
        AutomationProperties.SetLiveSetting(_error, AutomationLiveSetting.Assertive);
        _marker.Bind(Border.BackgroundProperty, new DynamicResourceExtension(MarkerBrushKey));

        _slider.Minimum = 0;
        _slider.Maximum = Math.Max(0, range.TotalSeconds);
        _slider.IsEnabled = range.TotalSeconds > 0;
        AutomationProperties.SetName(_slider, language["RestoreTimelineSliderName"]);
        _slider.PropertyChanged += (_, args) =>
        {
            if (!_updating && args.Property == RangeBase.ValueProperty)
                OnSliderMoved();
        };

        var trackBorder = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(2),
            Child = _track
        };
        trackBorder.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        _track.PropertyChanged += (_, args) =>
        {
            if (args.Property == BoundsProperty)
                RenderTrack();
        };

        var startLabel = new TextBlock
        {
            Name = "RestoreTimelineStart",
            Text = RestoreDatabaseDialog.FormatDate(range.Start)
        };
        startLabel.Bind(TextBlock.FontSizeProperty, new DynamicResourceExtension(CaptionFontSizeKey));
        var endLabel = new TextBlock
        {
            Name = "RestoreTimelineEnd",
            Text = RestoreDatabaseDialog.FormatDate(range.End),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        endLabel.Bind(TextBlock.FontSizeProperty, new DynamicResourceExtension(CaptionFontSizeKey));
        var rangeRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        rangeRow.Children.Add(startLabel);
        Grid.SetColumn(endLabel, 1);
        rangeRow.Children.Add(endLabel);

        var legend = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 14,
            Children =
            {
                LegendItem(FullBrushKey, language["RestoreTypeFull"]),
                LegendItem(DifferentialBrushKey, language["RestoreTypeDifferential"]),
                LegendItem(LogBrushKey, language["RestoreTypeLog"])
            }
        };

        var dateTimeGrid = new Grid
        {
            Margin = new Thickness(24, 0, 0, 0),
            ColumnDefinitions = new ColumnDefinitions("Auto,Auto,16,Auto,Auto"),
            ColumnSpacing = 8
        };
        var dateLabel = RestoreDatabaseDialog.Label(language, "RestoreTimelineDateLabel");
        var timeLabel = RestoreDatabaseDialog.Label(language, "RestoreTimelineTimeLabel");
        dateTimeGrid.Children.Add(dateLabel);
        Grid.SetColumn(_dateBox, 1);
        dateTimeGrid.Children.Add(_dateBox);
        Grid.SetColumn(timeLabel, 3);
        dateTimeGrid.Children.Add(timeLabel);
        Grid.SetColumn(_timeBox, 4);
        dateTimeGrid.Children.Add(_timeBox);

        _ok = RestoreDatabaseDialog.MakeButton(language, "RestoreTimelineOK", "ErrorOk");
        _ok.IsDefault = true;
        _ok.Click += (_, _) => OnOk();
        var cancel = RestoreDatabaseDialog.MakeButton(language, "RestoreTimelineCancel", "WizardCancel");
        cancel.IsCancel = true;
        cancel.Click += (_, _) => Close(null);

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { _ok, cancel }
        };

        var root = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 8,
            Children =
            {
                RestoreDatabaseDialog.Caption(language, "RestoreTimelineRestoreToSection"),
                _lastBackup,
                _specificTime,
                dateTimeGrid,
                _error,
                RestoreDatabaseDialog.Caption(language, "RestoreTimelineIntervalSection"),
                trackBorder,
                _slider,
                rangeRow,
                legend,
                _summary,
                footer
            }
        };
        Content = root;

        ApplySelectedTimeToControls(_selectedTime);
        SyncMode();
    }

    private void SyncMode()
    {
        var specific = _specificTime.IsChecked == true;
        _dateBox.IsEnabled = specific;
        _timeBox.IsEnabled = specific;
        if (!specific)
        {
            _updating = true;
            _selectedTime = _range.End;
            ApplySelectedTimeToControls(_selectedTime);
            _updating = false;
            SetError(null);
        }
        else
        {
            ValidateInputs();
        }

        UpdateSummary();
        RenderTrack();
    }

    private void OnSliderMoved()
    {
        _updating = true;
        _specificTime.IsChecked = true;
        _lastBackup.IsChecked = false;
        _dateBox.IsEnabled = true;
        _timeBox.IsEnabled = true;
        _selectedTime = _range.TimeAtOffset(_slider.Value);
        _dateBox.Text = _selectedTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        _timeBox.Text = _selectedTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        _updating = false;
        SetError(null);
        UpdateSummary();
        RenderTrack();
    }

    private void OnDateTimeEdited()
    {
        if (TryParseSelectedTime(out var parsed, out var error))
        {
            _selectedTime = parsed;
            _updating = true;
            _slider.Value = _range.OffsetOf(parsed);
            _updating = false;
            SetError(null);
        }
        else
        {
            SetError(error);
        }

        UpdateSummary();
        RenderTrack();
    }

    private void OnOk()
    {
        if (_lastBackup.IsChecked == true)
        {
            Close(new RestoreTimelineSelection(null));
            return;
        }

        if (!ValidateInputs())
            return;

        Close(new RestoreTimelineSelection(_selectedTime));
    }

    private bool ValidateInputs()
    {
        if (TryParseSelectedTime(out var parsed, out var error))
        {
            _selectedTime = parsed;
            SetError(null);
            return true;
        }

        SetError(error);
        return false;
    }

    private bool TryParseSelectedTime(out DateTime parsed, out string? error)
    {
        parsed = default;
        if (!DateOnly.TryParseExact((_dateBox.Text ?? string.Empty).Trim(), "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            error = _language["RestoreTimelineInvalidDate"];
            return false;
        }

        if (!TimeOnly.TryParseExact((_timeBox.Text ?? string.Empty).Trim(), ["HH:mm:ss", "H:mm:ss", "HH:mm", "H:mm"],
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            error = _language["RestoreTimelineInvalidTime"];
            return false;
        }

        parsed = date.ToDateTime(time);
        var min = TruncateSeconds(_range.Start);
        var max = TruncateSeconds(_range.End).AddSeconds(1);
        if (parsed < min || parsed > max)
        {
            error = _language.Format("RestoreTimelineOutOfRange",
                RestoreDatabaseDialog.FormatDate(_range.Start),
                RestoreDatabaseDialog.FormatDate(_range.End));
            return false;
        }

        error = null;
        return true;
    }

    private void ApplySelectedTimeToControls(DateTime value)
    {
        _updating = true;
        _dateBox.Text = value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        _timeBox.Text = value.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        _slider.Value = _range.OffsetOf(value);
        _updating = false;
    }

    private void SetError(string? message)
    {
        _error.Text = message;
        _error.IsVisible = !string.IsNullOrEmpty(message);
        _ok.IsEnabled = string.IsNullOrEmpty(message);
    }

    private void UpdateSummary()
    {
        DateTime? target = _lastBackup.IsChecked == true ? null : _selectedTime;
        var proposed = RestorePlan.Propose(_sets, target);
        _summary.Text = proposed.Count == 0
            ? _language["RestoreTimelineSummaryNone"]
            : _language.Format("RestoreTimelineSummarySets", proposed.Count);
    }

    private void RenderTrack()
    {
        _track.Children.Clear();
        var width = _track.Bounds.Width;
        if (width <= 0)
            return;

        foreach (var segment in _range.Segments)
        {
            var left = segment.StartFraction * width;
            var segWidth = Math.Max(6d, (segment.EndFraction - segment.StartFraction) * width);
            if (left + segWidth > width)
                left = Math.Max(0, width - segWidth);
            var bar = new Border
            {
                Width = segWidth,
                Height = 16,
                CornerRadius = new CornerRadius(2)
            };
            bar.Bind(Border.BackgroundProperty, new DynamicResourceExtension(segment.Set.Type switch
            {
                RestoreBackupType.Full => FullBrushKey,
                RestoreBackupType.Differential => DifferentialBrushKey,
                RestoreBackupType.TransactionLog => LogBrushKey,
                _ => OtherBrushKey
            }));
            ToolTip.SetTip(bar, $"{RestoreDatabaseDialog.SetLabel(_language, segment.Set)} ({RestoreDatabaseDialog.FormatDate(segment.Set.FinishDate)})");
            Canvas.SetLeft(bar, left);
            Canvas.SetTop(bar, 5);
            _track.Children.Add(bar);
        }

        var ratio = _range.TotalSeconds <= 0d ? 1d : _range.OffsetOf(_selectedTime) / _range.TotalSeconds;
        Canvas.SetLeft(_marker, Math.Clamp(ratio * width, 0, Math.Max(0, width - 2)));
        Canvas.SetTop(_marker, 0);
        _track.Children.Add(_marker);
    }

    private static DateTime TruncateSeconds(DateTime value) =>
        new(value.Year, value.Month, value.Day, value.Hour, value.Minute, value.Second, value.Kind);

    private static StackPanel LegendItem(string brushKey, string text)
    {
        var swatch = new Border
        {
            Width = 10,
            Height = 10,
            CornerRadius = new CornerRadius(2),
            VerticalAlignment = VerticalAlignment.Center
        };
        swatch.Bind(Border.BackgroundProperty, new DynamicResourceExtension(brushKey));
        var label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
        label.Bind(TextBlock.FontSizeProperty, new DynamicResourceExtension(CaptionFontSizeKey));
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { swatch, label }
        };
    }
}
