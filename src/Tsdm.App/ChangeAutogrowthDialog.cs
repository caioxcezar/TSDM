using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Change Autogrowth sub-dialog opened from the Autogrowth / Maxsize cell (DLG-005 §4, §5).</summary>
internal sealed class ChangeAutogrowthDialog : Window
{
    private const int DefaultPercentGrowth = 10;
    private const int DefaultMbGrowth = 64;
    private const int DefaultLimitedMaxMb = 100;

    private readonly Localizer _language;
    private readonly DatabaseFileType _fileType;
    private readonly int _minMaxSizeMb;
    private readonly int _maxFileSizeMb;
    private readonly CheckBox _enableCheck;
    private readonly RadioButton _percentRadio;
    private readonly NumericUpDown _percentValue;
    private readonly RadioButton _mbRadio;
    private readonly NumericUpDown _mbValue;
    private readonly RadioButton _limitedRadio;
    private readonly NumericUpDown _limitedValue;
    private readonly RadioButton _unlimitedRadio;
    private readonly TextBlock _validationText;

    public ChangeAutogrowthDialog(
        Localizer language,
        string logicalName,
        DatabaseFileAutogrowth initial,
        int initialSizeMb = 1,
        DatabaseFileType fileType = DatabaseFileType.Data)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(initial);

        _language = language;
        _fileType = fileType;
        _minMaxSizeMb = Math.Max(1, initialSizeMb);
        _maxFileSizeMb = DatabaseFileAutogrowth.GetMaxFileSizeMb(fileType);

        Name = "ChangeAutogrowthDialog";
        Title = string.IsNullOrWhiteSpace(logicalName)
            ? language["ChangeAutogrowthTitleDefault"]
            : language.Format("ChangeAutogrowthTitleFormat", logicalName.Trim());
        Width = 390;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        _enableCheck = new CheckBox
        {
            Name = "AutogrowthEnable",
            IsChecked = initial.Enabled
        };
        _enableCheck.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ChangeAutogrowthEnable"));
        _enableCheck.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ChangeAutogrowthEnable"));

        // File Growth section
        var growthHeader = MakeSectionHeader(language, "ChangeAutogrowthFileGrowth");
        var usePercent = initial.IsPercent;
        var initialPercent = usePercent && initial.GrowthValue > 0 ? initial.GrowthValue : DefaultPercentGrowth;
        var initialMb = !usePercent && initial.GrowthValue > 0 ? initial.GrowthValue : DefaultMbGrowth;

        _percentRadio = new RadioButton
        {
            Name = "AutogrowthInPercent",
            GroupName = "FileGrowthUnit",
            IsChecked = usePercent,
            VerticalAlignment = VerticalAlignment.Center
        };
        _percentRadio.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ChangeAutogrowthInPercent"));
        _percentRadio.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ChangeAutogrowthInPercent"));

        _percentValue = MakeIntSpinner(
            "AutogrowthPercentValue",
            DatabaseFileAutogrowth.MinGrowthPercent,
            DatabaseFileAutogrowth.MaxGrowthPercent,
            initialPercent,
            language,
            "ChangeAutogrowthInPercent");

        _mbRadio = new RadioButton
        {
            Name = "AutogrowthInMegabytes",
            GroupName = "FileGrowthUnit",
            IsChecked = !usePercent,
            VerticalAlignment = VerticalAlignment.Center
        };
        _mbRadio.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ChangeAutogrowthInMegabytes"));
        _mbRadio.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ChangeAutogrowthInMegabytes"));

        _mbValue = MakeIntSpinner("AutogrowthMegabytesValue", 1, _maxFileSizeMb, initialMb, language, "ChangeAutogrowthInMegabytes");

        var growthGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            ColumnSpacing = 12,
            RowSpacing = 8,
            Margin = new Thickness(16, 0, 0, 0)
        };
        AddToGrid(growthGrid, _percentRadio, 0, 0);
        AddToGrid(growthGrid, _percentValue, 0, 1);
        AddToGrid(growthGrid, _mbRadio, 1, 0);
        AddToGrid(growthGrid, _mbValue, 1, 1);

        // Maximum File Size section
        var maxHeader = MakeSectionHeader(language, "ChangeAutogrowthMaxFileSize");
        var isLimited = initial.MaxSizeMb is > 0;
        var initialMaxMb = initial.MaxSizeMb is { } m and > 0 ? m : Math.Max(DefaultLimitedMaxMb, _minMaxSizeMb);

        _limitedRadio = new RadioButton
        {
            Name = "AutogrowthLimited",
            GroupName = "MaxFileSizeMode",
            IsChecked = isLimited,
            VerticalAlignment = VerticalAlignment.Center
        };
        _limitedRadio.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ChangeAutogrowthLimitedToMb"));
        _limitedRadio.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ChangeAutogrowthLimitedToMb"));

        _limitedValue = MakeIntSpinner("AutogrowthLimitedValue", 1, _maxFileSizeMb, initialMaxMb, language, "ChangeAutogrowthLimitedToMb");

        _unlimitedRadio = new RadioButton
        {
            Name = "AutogrowthUnlimited",
            GroupName = "MaxFileSizeMode",
            IsChecked = !isLimited,
            VerticalAlignment = VerticalAlignment.Center
        };
        _unlimitedRadio.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ChangeAutogrowthUnlimited"));
        _unlimitedRadio.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ChangeAutogrowthUnlimited"));

        var maxGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            ColumnSpacing = 12,
            RowSpacing = 8,
            Margin = new Thickness(16, 0, 0, 0)
        };
        AddToGrid(maxGrid, _limitedRadio, 0, 0);
        AddToGrid(maxGrid, _limitedValue, 0, 1);
        Grid.SetRow(_unlimitedRadio, 1);
        Grid.SetColumnSpan(_unlimitedRadio, 2);
        maxGrid.Children.Add(_unlimitedRadio);

        _validationText = new TextBlock
        {
            Name = "AutogrowthValidation",
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false
        };
        _validationText.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("ErrorForegroundBrush"));

        var okButton = new Button
        {
            Name = "AutogrowthOk",
            MinWidth = 80,
            IsDefault = true,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        okButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogOk"));
        okButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DialogOk"));
        okButton.Click += (_, _) => Confirm();

        var cancelButton = new Button
        {
            Name = "AutogrowthCancel",
            MinWidth = 80,
            IsCancel = true,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        cancelButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogCancel"));
        cancelButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DialogCancel"));
        cancelButton.Click += (_, _) => Close(null);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0),
            Children = { okButton, cancelButton }
        };

        Content = new StackPanel
        {
            Margin = new Thickness(14),
            Spacing = 10,
            Children =
            {
                _enableCheck,
                growthHeader,
                growthGrid,
                maxHeader,
                maxGrid,
                _validationText,
                buttons
            }
        };

        _enableCheck.IsCheckedChanged += (_, _) => UpdateEnabledState();
        _percentRadio.IsCheckedChanged += (_, _) => UpdateEnabledState();
        _mbRadio.IsCheckedChanged += (_, _) => UpdateEnabledState();
        _limitedRadio.IsCheckedChanged += (_, _) => UpdateEnabledState();
        _unlimitedRadio.IsCheckedChanged += (_, _) => UpdateEnabledState();
        UpdateEnabledState();
    }

    public DatabaseFileAutogrowth BuildResult()
    {
        var enabled = _enableCheck.IsChecked == true;
        var isPercent = _percentRadio.IsChecked == true;
        var growthValue = enabled
            ? (isPercent
                ? ReadSpinnerInt(_percentValue, DefaultPercentGrowth)
                : ReadSpinnerInt(_mbValue, DefaultMbGrowth))
            : 0;
        int? maxSizeMb = _limitedRadio.IsChecked == true
            ? ReadSpinnerInt(_limitedValue, Math.Max(DefaultLimitedMaxMb, _minMaxSizeMb))
            : null;
        return new DatabaseFileAutogrowth(enabled, isPercent, growthValue, maxSizeMb);
    }

    private void Confirm()
    {
        var candidate = BuildResult();
        if (candidate.Validate(_fileType, _minMaxSizeMb) is { } error)
        {
            switch (error.Kind)
            {
                case DatabaseFileAutogrowthValidationErrorKind.MaxSizeLessThanInitialSize:
                    _validationText.Text = _language.Format("ChangeAutogrowthValidationMaxSize", error.Limit);
                    _validationText.IsVisible = true;
                    if (_limitedValue.IsEnabled)
                        _limitedValue.Focus();
                    return;
                case DatabaseFileAutogrowthValidationErrorKind.MaxSizeExceedsFileTypeLimit:
                    _validationText.Text = _language.Format("ChangeAutogrowthValidationMaxSizeExceedsLimit", error.Limit);
                    _validationText.IsVisible = true;
                    if (_limitedValue.IsEnabled)
                        _limitedValue.Focus();
                    return;
                case DatabaseFileAutogrowthValidationErrorKind.GrowthPercentOutOfRange:
                    _validationText.Text = _language.Format(
                        "ChangeAutogrowthValidationGrowthPercentOutOfRange",
                        DatabaseFileAutogrowth.MinGrowthPercent,
                        error.Limit);
                    _validationText.IsVisible = true;
                    if (_percentValue.IsEnabled)
                        _percentValue.Focus();
                    return;
                case DatabaseFileAutogrowthValidationErrorKind.GrowthLessThanMinimum:
                    _validationText.Text = _language.Format("ChangeAutogrowthValidationGrowthLessThanMinimum", error.Limit);
                    _validationText.IsVisible = true;
                    if (_mbValue.IsEnabled)
                        _mbValue.Focus();
                    return;
                case DatabaseFileAutogrowthValidationErrorKind.GrowthExceedsMaxSize:
                    _validationText.Text = _language.Format("ChangeAutogrowthValidationGrowthExceedsMaxSize", error.Limit);
                    _validationText.IsVisible = true;
                    if (_mbValue.IsEnabled)
                        _mbValue.Focus();
                    return;
                case DatabaseFileAutogrowthValidationErrorKind.GrowthExceedsFileTypeLimit:
                    _validationText.Text = _language.Format("ChangeAutogrowthValidationGrowthExceedsLimit", error.Limit);
                    _validationText.IsVisible = true;
                    if (_mbValue.IsEnabled)
                        _mbValue.Focus();
                    return;
            }
        }

        _validationText.IsVisible = false;
        Close(candidate);
    }

    private static int ReadSpinnerInt(NumericUpDown spinner, int fallback)
    {
        if (!string.IsNullOrWhiteSpace(spinner.Text) &&
            decimal.TryParse(spinner.Text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var parsedText) &&
            (parsedText < spinner.Minimum || parsedText > spinner.Maximum))
        {
            return ClampDecimalToInt(parsedText);
        }

        return spinner.Value is { } value
            ? ClampDecimalToInt(value)
            : fallback;
    }

    private static int ClampDecimalToInt(decimal value)
    {
        if (value <= int.MinValue)
            return int.MinValue;
        if (value >= int.MaxValue)
            return int.MaxValue;
        return (int)value;
    }

    private void UpdateEnabledState()
    {
        var enabled = _enableCheck.IsChecked == true;
        _percentRadio.IsEnabled = enabled;
        _mbRadio.IsEnabled = enabled;
        _percentValue.IsEnabled = enabled && _percentRadio.IsChecked == true;
        _mbValue.IsEnabled = enabled && _mbRadio.IsChecked == true;

        _limitedRadio.IsEnabled = enabled;
        _unlimitedRadio.IsEnabled = enabled;
        _limitedValue.IsEnabled = enabled && _limitedRadio.IsChecked == true;
    }

    private static TextBlock MakeSectionHeader(Localizer language, string resourceKey)
    {
        var text = new TextBlock { FontWeight = FontWeight.SemiBold };
        text.Bind(TextBlock.TextProperty, LocExtension.Bind(language, resourceKey));
        return text;
    }

    private static NumericUpDown MakeIntSpinner(
        string name,
        int min,
        int max,
        int initial,
        Localizer language,
        string labelKey)
    {
        var spinner = new NumericUpDown
        {
            Name = name,
            Minimum = min,
            Maximum = max,
            Increment = 1,
            FormatString = "0",
            ParsingNumberStyle = NumberStyles.Integer,
            Value = Math.Clamp(initial, min, max),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        spinner.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, labelKey));
        return spinner;
    }

    private static void AddToGrid(Grid grid, Control control, int row, int column)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }
}

/// <summary>Result returned by <see cref="NewFilegroupDialog"/> (DLG-005 §5).</summary>
internal sealed record NewFilegroupResult(string Name, bool IsReadOnly, bool IsDefault);

/// <summary>New Filegroup sub-dialog opened from the Filegroup drop-down's <c>&lt;new filegroup&gt;</c> item (DLG-005 §5).</summary>
internal sealed class NewFilegroupDialog : Window
{
    private readonly Localizer _language;
    private readonly Func<string, Task<(bool Validated, DatabaseFilegroupsValidationError? Error)>> _validateName;
    private readonly TextBox _nameBox;
    private readonly CheckBox _readOnlyCheck;
    private readonly CheckBox _defaultCheck;
    private readonly TextBlock _validationText;

    public NewFilegroupDialog(Localizer language,
        Func<string, Task<(bool Validated, DatabaseFilegroupsValidationError? Error)>> validateName)
    {
        ArgumentNullException.ThrowIfNull(language);
        _language = language;
        _validateName = validateName;

        Name = "NewFilegroupDialog";
        Title = language["NewFilegroupDialogTitle"];
        Width = 360;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var nameLabel = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        nameLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "NewFilegroupNameLabel"));

        _nameBox = new TextBox
        {
            Name = "NewFilegroupName",
            MaxLength = DatabasePropertiesFilegroupsModel.MaxFilegroupNameLength
        };
        _nameBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewFilegroupNameLabel"));

        var nameRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            ColumnSpacing = 10
        };
        Grid.SetColumn(nameLabel, 0);
        Grid.SetColumn(_nameBox, 1);
        nameRow.Children.Add(nameLabel);
        nameRow.Children.Add(_nameBox);

        _readOnlyCheck = new CheckBox { Name = "NewFilegroupReadOnly" };
        _readOnlyCheck.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "NewFilegroupReadOnly"));
        _readOnlyCheck.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewFilegroupReadOnly"));

        _defaultCheck = new CheckBox { Name = "NewFilegroupDefault" };
        _defaultCheck.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "NewFilegroupDefault"));
        _defaultCheck.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewFilegroupDefault"));

        _validationText = new TextBlock
        {
            Name = "NewFilegroupValidation",
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false
        };
        _validationText.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("ErrorForegroundBrush"));

        var okButton = new Button
        {
            Name = "NewFilegroupOk",
            MinWidth = 80,
            IsDefault = true,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        okButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogOk"));
        okButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DialogOk"));
        okButton.Click += async (_, _) => await ConfirmAsync(okButton);

        var cancelButton = new Button
        {
            Name = "NewFilegroupCancel",
            MinWidth = 80,
            IsCancel = true,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        cancelButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogCancel"));
        cancelButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DialogCancel"));
        cancelButton.Click += (_, _) => Close(null);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { okButton, cancelButton }
        };

        Content = new StackPanel
        {
            Margin = new Thickness(14),
            Spacing = 10,
            Children =
            {
                nameRow,
                _readOnlyCheck,
                _defaultCheck,
                _validationText,
                buttons
            }
        };

        Opened += (_, _) => Dispatcher.UIThread.Post(() => _nameBox.Focus(), DispatcherPriority.Loaded);
    }

    private async Task ConfirmAsync(Button okButton)
    {
        var name = (_nameBox.Text ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            _validationText.Text = _language["DatabasePropertiesValidationEmptyFilegroupName"];
            _validationText.IsVisible = true;
            _nameBox.Focus();
            return;
        }

        if (name.Length > DatabasePropertiesFilegroupsModel.MaxFilegroupNameLength)
        {
            _validationText.Text = _language.Format(
                "DatabasePropertiesValidationFilegroupNameTooLong",
                DatabasePropertiesFilegroupsModel.MaxFilegroupNameLength);
            _validationText.IsVisible = true;
            _nameBox.Focus();
            return;
        }

        okButton.IsEnabled = false;
        _nameBox.IsEnabled = false;
        var (validated, error) = await _validateName(name);
        if (!IsVisible)
            return;

        okButton.IsEnabled = true;
        _nameBox.IsEnabled = true;
        if (!validated)
            return;
        if (error is not null)
        {
            var key = error.Kind == DatabaseFilegroupsValidationErrorKind.ReservedName
                ? "DatabasePropertiesValidationReservedFilegroupName"
                : "DatabasePropertiesValidationDuplicateFilegroupName";
            _validationText.Text = _language.Format(key, name);
            _validationText.IsVisible = true;
            _nameBox.Focus();
            return;
        }

        Close(new NewFilegroupResult(name, _readOnlyCheck.IsChecked == true, _defaultCheck.IsChecked == true));
    }
}
