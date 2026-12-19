using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Shared layout helpers for the Back Up Database option pages.</summary>
internal abstract class BackupDatabaseOptionsPage : UserControl
{
    private bool _updating;

    protected BackupDatabaseOptionsPage(Localizer language, BackupDatabaseModel model)
    {
        Language = language;
        Model = model;
        model.PropertyChanged += OnModelChanged;
    }

    protected Localizer Language { get; }

    internal BackupDatabaseModel Model { get; }

    /// <summary>Re-reads the model into the controls.</summary>
    public void Refresh()
    {
        _updating = true;
        try
        {
            Read();
        }
        finally
        {
            _updating = false;
        }
    }

    protected abstract void Read();

    /// <summary>Applies a control change to the model unless the page is reading the model.</summary>
    protected void Write(Action change)
    {
        if (_updating)
            return;
        change();
        Refresh();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_updating)
            Refresh();
    }

    protected TextBlock Header(string key) =>
        new() { Text = Language[key], FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) };

    protected TextBlock Text(string key) =>
        new() { Text = Language[key], VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };

    protected RadioButton Radio(string name, string group, string key) =>
        new() { Name = name, GroupName = group, Content = Language[key] };

    protected CheckBox Check(string name, string key) => new() { Name = name, Content = Language[key] };

    /// <summary>A label and its input on one row, the label naming the input for assistive technology.</summary>
    protected Grid Field(string key, Control input, double indent = 0)
    {
        var label = Text(key);
        AutomationProperties.SetLabeledBy(input, label);
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            ColumnSpacing = 8,
            Margin = new Thickness(indent, 0, 0, 0)
        };
        row.Children.Add(label);
        Grid.SetColumn(input, 1);
        row.Children.Add(input);
        return row;
    }

    /// <summary>Runs <paramref name="change"/> as soon as the box's text changes (TextChanged is raised later,
    /// after a refresh could already have replaced the text).</summary>
    protected void OnText(TextBox box, Action change) =>
        box.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBox.TextProperty)
                Write(change);
        };

    protected static T Indent<T>(T control, double indent) where T : Control
    {
        control.Margin = new Thickness(indent, 0, 0, 0);
        return control;
    }
}

/// <summary>Media Options page: Overwrite media, Reliability and Transaction log (P2-011 §4).</summary>
internal sealed class BackupDatabaseMediaOptionsPage : BackupDatabaseOptionsPage
{
    private readonly RadioButton _existing;
    private readonly RadioButton _append;
    private readonly RadioButton _overwrite;
    private readonly CheckBox _check;
    private readonly TextBox _mediaSetName = new() { Name = "BackupMediaSetName" };
    private readonly RadioButton _new;
    private readonly TextBox _newName = new() { Name = "BackupNewMediaSetName" };
    private readonly TextBox _newDescription = new() { Name = "BackupNewMediaSetDescription" };
    private readonly CheckBox _verify;
    private readonly CheckBox _checksum;
    private readonly CheckBox _continue;
    private readonly RadioButton _truncate;
    private readonly RadioButton _tail;
    // The existing-media choice the nested options keep while a new media set is selected.
    private BackupMediaMode _existingChoice = BackupMediaMode.AppendToExisting;

    public BackupDatabaseMediaOptionsPage(Localizer language, BackupDatabaseModel model) : base(language, model)
    {
        Name = "BackupMediaOptionsPage";
        _existing = Radio("BackupMediaExisting", "BackupMedia", "BackupMediaExistingLabel");
        _append = Radio("BackupMediaAppend", "BackupMediaExistingChoice", "BackupMediaAppendLabel");
        _overwrite = Radio("BackupMediaOverwrite", "BackupMediaExistingChoice", "BackupMediaOverwriteLabel");
        _check = Check("BackupMediaCheck", "BackupMediaCheckLabel");
        _new = Radio("BackupMediaNew", "BackupMedia", "BackupMediaNewLabel");
        _verify = Check("BackupVerify", "BackupVerifyLabel");
        _checksum = Check("BackupChecksum", "BackupChecksumLabel");
        _continue = Check("BackupContinueOnError", "BackupContinueOnErrorLabel");
        _truncate = Radio("BackupLogTruncate", "BackupLog", "BackupLogTruncateLabel");
        _tail = Radio("BackupLogTail", "BackupLog", "BackupLogTailLabel");

        _existing.IsCheckedChanged += (_, _) => Write(() =>
        {
            if (_existing.IsChecked == true)
                Model.MediaMode = _existingChoice;
        });
        _append.IsCheckedChanged += (_, _) => Write(() =>
        {
            if (_append.IsChecked == true)
                Model.MediaMode = BackupMediaMode.AppendToExisting;
        });
        _overwrite.IsCheckedChanged += (_, _) => Write(() =>
        {
            if (_overwrite.IsChecked == true)
                Model.MediaMode = BackupMediaMode.OverwriteExisting;
        });
        _new.IsCheckedChanged += (_, _) => Write(() =>
        {
            if (_new.IsChecked == true)
                Model.MediaMode = BackupMediaMode.NewMediaSet;
        });
        _check.IsCheckedChanged += (_, _) => Write(() => Model.CheckMediaSet = _check.IsChecked == true);
        OnText(_mediaSetName, () => Model.MediaSetName = _mediaSetName.Text ?? string.Empty);
        OnText(_newName, () => Model.NewMediaSetName = _newName.Text ?? string.Empty);
        OnText(_newDescription, () => Model.NewMediaSetDescription = _newDescription.Text ?? string.Empty);
        _verify.IsCheckedChanged += (_, _) => Write(() => Model.VerifyWhenFinished = _verify.IsChecked == true);
        _checksum.IsCheckedChanged += (_, _) => Write(() => Model.PerformChecksum = _checksum.IsChecked == true);
        _continue.IsCheckedChanged += (_, _) => Write(() => Model.ContinueOnError = _continue.IsChecked == true);
        _tail.IsCheckedChanged += (_, _) => Write(() => Model.BackUpTailLog = _tail.IsChecked == true);

        const double indent = 24;
        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    Header("BackupMediaOverwriteHeader"),
                    _existing,
                    Indent(_append, indent),
                    Indent(_overwrite, indent),
                    Indent(_check, indent),
                    Field("BackupMediaSetNameLabel", _mediaSetName, indent * 2),
                    _new,
                    Field("BackupNewMediaSetNameLabel", _newName, indent),
                    Field("BackupNewMediaSetDescriptionLabel", _newDescription, indent),
                    Header("BackupReliabilityHeader"),
                    _verify,
                    _checksum,
                    _continue,
                    Header("BackupLogHeader"),
                    _truncate,
                    _tail
                }
            }
        };
        Refresh();
    }

    protected override void Read()
    {
        var mode = Model.MediaMode;
        var existing = mode != BackupMediaMode.NewMediaSet;
        if (existing)
            _existingChoice = mode;
        _existing.IsChecked = existing;
        _new.IsChecked = !existing;
        _append.IsChecked = _existingChoice == BackupMediaMode.AppendToExisting;
        _overwrite.IsChecked = _existingChoice == BackupMediaMode.OverwriteExisting;
        _append.IsEnabled = existing;
        _overwrite.IsEnabled = existing;
        _check.IsEnabled = Model.CanCheckMediaSet;
        _check.IsChecked = Model.CheckMediaSet;
        _mediaSetName.IsEnabled = Model.CanCheckMediaSet && Model.CheckMediaSet;
        SetText(_mediaSetName, Model.MediaSetName);
        _newName.IsEnabled = !existing;
        _newDescription.IsEnabled = !existing;
        SetText(_newName, Model.NewMediaSetName);
        SetText(_newDescription, Model.NewMediaSetDescription);
        _verify.IsChecked = Model.VerifyWhenFinished;
        _checksum.IsChecked = Model.PerformChecksum;
        _continue.IsChecked = Model.ContinueOnError;
        // Transaction log choices apply to Backup type = Transaction Log (P2-011 §4).
        _truncate.IsEnabled = Model.CanBackUpTailLog;
        _tail.IsEnabled = Model.CanBackUpTailLog;
        _tail.IsChecked = Model.BackUpTailLog;
        _truncate.IsChecked = !Model.BackUpTailLog;
    }

    private static void SetText(TextBox box, string text)
    {
        if (box.Text != text)
            box.Text = text;
    }
}

/// <summary>Backup Options page: Backup set, Compression and Encryption (P2-011 §4).</summary>
internal sealed class BackupDatabaseBackupOptionsPage : BackupDatabaseOptionsPage
{
    private readonly TextBox _name = new() { Name = "BackupSetName" };
    private readonly TextBox _description = new() { Name = "BackupSetDescription" };
    private readonly RadioButton _after;
    private readonly NumericUpDown _days = new()
    {
        Name = "BackupRetainDays",
        Minimum = 0,
        Maximum = BackupDatabaseModel.MaxRetainDays,
        Increment = 1,
        FormatString = "0",
        Width = 120
    };
    private readonly RadioButton _on;
    private readonly CalendarDatePicker _date = new() { Name = "BackupExpireDate" };
    private readonly ComboBox _compression = new() { Name = "BackupCompression", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly CheckBox _encrypt;
    private readonly ComboBox _algorithm = new() { Name = "BackupEncryptionAlgorithm", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _encryptor = new() { Name = "BackupEncryptor", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _encryptionNote;

    public BackupDatabaseBackupOptionsPage(Localizer language, BackupDatabaseModel model) : base(language, model)
    {
        Name = "BackupOptionsPage";
        _after = Radio("BackupExpireAfter", "BackupExpire", "BackupExpireAfterLabel");
        _on = Radio("BackupExpireOn", "BackupExpire", "BackupExpireOnLabel");
        _encrypt = Check("BackupEncrypt", "BackupEncryptLabel");
        _encryptionNote = Text("BackupEncryptionNewMediaSetOnly");
        _encryptionNote.Name = "BackupEncryptionNote";
        AutomationProperties.SetName(_days, language["BackupExpireDaysName"]);
        AutomationProperties.SetName(_date, language["BackupExpireOnLabel"]);
        _compression.ItemsSource = new[]
        {
            new Choice<BackupCompression>(BackupCompression.ServerDefault, language["BackupCompressionDefault"]),
            new Choice<BackupCompression>(BackupCompression.Compress, language["BackupCompressionOn"]),
            new Choice<BackupCompression>(BackupCompression.DoNotCompress, language["BackupCompressionOff"])
        };
        _algorithm.ItemsSource = Enum.GetValues<BackupEncryptionAlgorithm>()
            .Select(algorithm => new Choice<BackupEncryptionAlgorithm>(algorithm, language["BackupAlgorithm" + algorithm]))
            .ToArray();

        OnText(_name, () => Model.BackupSetName = _name.Text ?? string.Empty);
        OnText(_description, () => Model.Description = _description.Text ?? string.Empty);
        _after.IsCheckedChanged += (_, _) => Write(() =>
        {
            if (_after.IsChecked == true)
                Model.Expiration = BackupExpiration.AfterDays;
        });
        _on.IsCheckedChanged += (_, _) => Write(() =>
        {
            if (_on.IsChecked != true)
                return;
            Model.Expiration = BackupExpiration.OnDate;
            Model.ExpireDate ??= DateTime.Today.AddDays(1);
        });
        _days.ValueChanged += (_, _) => Write(() => Model.RetainDays = (int)Math.Round(_days.Value ?? 0));
        _date.SelectedDateChanged += (_, _) => Write(() => Model.ExpireDate = _date.SelectedDate);
        _compression.SelectionChanged += (_, _) => Write(() =>
        {
            if (_compression.SelectedItem is Choice<BackupCompression> choice)
                Model.Compression = choice.Value;
        });
        _encrypt.IsCheckedChanged += (_, _) => Write(() => Model.Encrypt = _encrypt.IsChecked == true);
        _algorithm.SelectionChanged += (_, _) => Write(() =>
        {
            if (_algorithm.SelectedItem is Choice<BackupEncryptionAlgorithm> choice)
                Model.Algorithm = choice.Value;
        });
        _encryptor.SelectionChanged += (_, _) => Write(() => Model.Encryptor = _encryptor.SelectedItem as BackupEncryptor);

        var expire = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            ItemSpacing = 8,
            LineSpacing = 6,
            Children =
            {
                Text("BackupExpireLabel"),
                _after,
                _days,
                Text("BackupExpireDays"),
                _on,
                _date
            }
        };
        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    Header("BackupSetHeader"),
                    Field("BackupSetNameLabel", _name),
                    Field("BackupSetDescriptionLabel", _description),
                    expire,
                    Header("BackupCompressionHeader"),
                    Field("BackupCompressionLabel", _compression),
                    Header("BackupEncryptionHeader"),
                    _encrypt,
                    Field("BackupAlgorithmLabel", _algorithm, 24),
                    Field("BackupEncryptorLabel", _encryptor, 24),
                    _encryptionNote
                }
            }
        };
        Refresh();
    }

    internal TextBox SetNameBox => _name;

    public void FocusInvalidControl()
    {
        if (Model.ValidateBackupOptions() == "BackupValidationExpireDate")
            _date.Focus();
        else
            _encryptor.Focus();
    }

    protected override void Read()
    {
        if (_name.Text != Model.BackupSetName)
            _name.Text = Model.BackupSetName;
        if (_description.Text != Model.Description)
            _description.Text = Model.Description;
        var afterDays = Model.Expiration == BackupExpiration.AfterDays;
        _after.IsChecked = afterDays;
        _on.IsChecked = !afterDays;
        _days.IsEnabled = afterDays;
        _days.Value = Model.RetainDays;
        _date.IsEnabled = !afterDays;
        _date.SelectedDate = Model.ExpireDate;
        _compression.SelectedItem = ((Choice<BackupCompression>[])_compression.ItemsSource!)
            .First(choice => choice.Value == Model.Compression);
        _encrypt.IsEnabled = Model.CanEncrypt;
        _encrypt.IsChecked = Model.Encrypt;
        _encryptionNote.IsVisible = !Model.CanEncrypt;
        _algorithm.IsEnabled = Model.Encrypt;
        _algorithm.SelectedItem = ((Choice<BackupEncryptionAlgorithm>[])_algorithm.ItemsSource!)
            .First(choice => choice.Value == Model.Algorithm);
        _encryptor.IsEnabled = Model.Encrypt;
        if (!ReferenceEquals(_encryptor.ItemsSource, Model.Encryptors))
            _encryptor.ItemsSource = Model.Encryptors;
        _encryptor.SelectedItem = Model.Encryptor;
    }

    private sealed record Choice<T>(T Value, string Label)
    {
        public override string ToString() => Label;
    }
}
