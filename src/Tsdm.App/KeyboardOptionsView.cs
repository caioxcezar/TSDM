using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Unified Options page for Environment ▸ Keyboard and Query Shortcuts
/// (DLG-010 §5, §10; SH-007 §7, §10).</summary>
internal sealed class KeyboardOptionsView : UserControl
{
    // Original 14x14 pencil stroke icon for the Query Shortcuts Edit button (DLG-010 §5).
    private const string PencilPathData =
        "M2,12 L4.5,11.5 L11.5,4.5 L9.5,2.5 L2.5,9.5 Z M8.5,3.5 L10.5,5.5";

    private readonly Window _owner;
    private readonly Localizer _language;
    private readonly SettingsStore _settings;
    private readonly KeyBindingMap _keyMap;
    private readonly CommandRegistry _commands;
    private readonly Action<Exception> _reportError;

    private readonly ComboBox _schemeCombo;
    private readonly Button _resetButton;
    private readonly TextBox _commandFilterBox;
    private readonly ListBox _commandList;
    private readonly ComboBox _currentShortcutsCombo;
    private readonly Button _removeButton;
    private readonly ComboBox _scopeCombo;
    private readonly TextBox _pressShortcutBox;
    private readonly Button _assignButton;
    private readonly ComboBox _usedByCombo;
    private readonly TextBlock _desktopConflictsNote;

    private readonly StackPanel _queryShortcutRowsHost;
    private readonly Button _editQueryShortcutButton;
    private readonly CheckBox _executeWithoutAdditionalOptionsCheck;

    private readonly ScopeItem[] _scopeItems;
    private IReadOnlyList<string> _allCommands = [];
    private KeyChord? _capturedChord;
    private string? _selectedShortcutSlot;
    private string? _editingShortcutSlot;
    private TextBox? _activeInlineEditor;
    private bool _updatingControls;

    public KeyboardOptionsView(
        Window owner,
        Localizer language,
        SettingsStore settings,
        KeyBindingMap keyMap,
        CommandRegistry commands,
        Action<Exception> reportError)
    {
        _owner = owner;
        _language = language;
        _settings = settings;
        _keyMap = keyMap;
        _commands = commands;
        _reportError = reportError;

        Classes.Add("keyboardOptionsPage");

        _schemeCombo = new ComboBox
        {
            Name = "KeyboardSchemeCombo",
            Width = 240,
            ItemsSource = new[] { language["KeyboardSchemeDefault"] },
            SelectedIndex = 0
        };
        _schemeCombo.SetValue(AutomationProperties.NameProperty, language["KeyboardSchemeLabel"]);

        _resetButton = new Button
        {
            Name = "ResetKeyboardButton",
            Content = language["KeyboardResetButton"],
            MinWidth = 84,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        _resetButton.SetValue(AutomationProperties.NameProperty, language["KeyboardResetButton"]);
        _resetButton.Click += (_, _) => ResetAllBindings();

        _commandFilterBox = new TextBox
        {
            Name = "KeyboardCommandFilterBox",
            Width = 420,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        _commandFilterBox.SetValue(AutomationProperties.NameProperty, language["KeyboardShowCommandsContaining"]);
        _commandFilterBox.TextChanged += (_, _) => RebuildCommandList();

        _commandList = new ListBox
        {
            Name = "KeyboardCommandList",
            Classes = { "keyboardCommandList" },
            Height = 180,
            MaxWidth = 520,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        _commandList.SetValue(AutomationProperties.NameProperty, language["KeyboardCommandListName"]);
        _commandList.SelectionChanged += (_, _) => RefreshSelectedCommandBindings();

        _currentShortcutsCombo = new ComboBox
        {
            Name = "KeyboardCurrentShortcutsCombo",
            Width = 320
        };
        _currentShortcutsCombo.SetValue(AutomationProperties.NameProperty, language["KeyboardShortcutsForSelected"]);
        _currentShortcutsCombo.SelectionChanged += (_, _) => UpdateBindingButtons();

        _removeButton = new Button
        {
            Name = "KeyboardRemoveShortcutButton",
            Content = language["KeyboardRemoveButton"],
            MinWidth = 84,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        _removeButton.SetValue(AutomationProperties.NameProperty, language["KeyboardRemoveButton"]);
        _removeButton.Click += (_, _) => RemoveSelectedBinding();

        _scopeItems = KeyboardOptions.ScopeChoices
            .Select(choice => new ScopeItem(choice.ScopeId, language[choice.LabelKey]))
            .ToArray();
        _scopeCombo = new ComboBox
        {
            Name = "KeyboardScopeCombo",
            Width = 240,
            ItemsSource = _scopeItems,
            SelectedIndex = 0
        };
        _scopeCombo.SetValue(AutomationProperties.NameProperty, language["KeyboardUseNewShortcutIn"]);
        _scopeCombo.SelectionChanged += (_, _) => UpdateBindingButtons();

        _pressShortcutBox = new TextBox
        {
            Name = "KeyboardPressShortcutBox",
            Classes = { "keyboardCaptureBox" },
            Width = 320,
            IsReadOnly = true,
            PlaceholderText = language["KeyboardPressShortcutPlaceholder"]
        };
        _pressShortcutBox.SetValue(MainWindow.IsShortcutCaptureProperty, true);
        _pressShortcutBox.SetValue(AutomationProperties.NameProperty, language["KeyboardPressShortcutKeys"]);
        _pressShortcutBox.KeyDown += OnCaptureBoxKeyDown;

        _assignButton = new Button
        {
            Name = "KeyboardAssignShortcutButton",
            Content = language["KeyboardAssignButton"],
            MinWidth = 84,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        _assignButton.SetValue(AutomationProperties.NameProperty, language["KeyboardAssignButton"]);
        _assignButton.Click += async (_, _) => await AssignCapturedShortcutAsync();

        _usedByCombo = new ComboBox
        {
            Name = "KeyboardUsedByCombo",
            Width = 420,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        _usedByCombo.SetValue(AutomationProperties.NameProperty, language["KeyboardShortcutCurrentlyUsedBy"]);

        _desktopConflictsNote = new TextBlock
        {
            Name = "KeyboardDesktopConflictsNote",
            Classes = { "optionsSettingDescription" },
            Text = language["KeyboardLinuxDesktopConflictsNote"],
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 560,
            HorizontalAlignment = HorizontalAlignment.Left
        };

        var queryShortcutsHeading = new TextBlock
        {
            Classes = { "optionsSectionHeader" },
            Text = language["KeyboardQueryShortcutsHeading"],
            Margin = new Thickness(0, 12, 0, 0)
        };

        _queryShortcutRowsHost = new StackPanel
        {
            Name = "QueryShortcutsRowsHost",
            Spacing = 0
        };

        var queryShortcutsHeader = new Border
        {
            Classes = { "fontsColorsTableHeader" },
            Padding = new Thickness(10, 6),
            Child = BuildQueryShortcutsHeaderGrid()
        };

        var queryShortcutsTable = new Border
        {
            Name = "QueryShortcutsTable",
            Classes = { "fontsColorsTable" },
            MaxWidth = 520,
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new StackPanel
            {
                Children =
                {
                    queryShortcutsHeader,
                    _queryShortcutRowsHost
                }
            }
        };

        var pencilIcon = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(PencilPathData),
            Width = 14,
            Height = 14,
            Stretch = Stretch.Uniform,
            StrokeThickness = 1.3,
            Classes = { "menuIcon" }
        };

        _editQueryShortcutButton = new Button
        {
            Name = "QueryShortcutsEditButton",
            HorizontalAlignment = HorizontalAlignment.Left,
            IsEnabled = false,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    pencilIcon,
                    new TextBlock { Text = language["KeyboardQueryShortcutsEdit"], VerticalAlignment = VerticalAlignment.Center }
                }
            }
        };
        _editQueryShortcutButton.SetValue(AutomationProperties.NameProperty, language["KeyboardQueryShortcutsEdit"]);
        _editQueryShortcutButton.Click += (_, _) => BeginEditSelectedQueryShortcut();

        _executeWithoutAdditionalOptionsCheck = new CheckBox
        {
            Name = "QueryShortcutsWithoutOptionsCheck",
            Content = language["KeyboardExecuteWithoutAdditionalOptions"],
            IsChecked = settings.Get(SettingsStore.ExecuteQueryShortcutsWithoutAdditionalOptions)
        };
        _executeWithoutAdditionalOptionsCheck.SetValue(AutomationProperties.NameProperty,
            language["KeyboardExecuteWithoutAdditionalOptions"]);
        _executeWithoutAdditionalOptionsCheck.IsCheckedChanged += (_, _) =>
        {
            if (_updatingControls)
                return;
            TryWrite(() => _settings.Set(
                SettingsStore.ExecuteQueryShortcutsWithoutAdditionalOptions,
                _executeWithoutAdditionalOptionsCheck.IsChecked == true));
        };

        var queryShortcutsNote = new TextBlock
        {
            Classes = { "optionsSettingDescription" },
            Text = language["KeyboardQueryShortcutsApplyNote"],
            TextWrapping = TextWrapping.Wrap
        };

        Content = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                BuildLabeledRow("KeyboardSchemeLabel", _schemeCombo, _resetButton),
                BuildLabeledControl("KeyboardShowCommandsContaining", _commandFilterBox),
                _commandList,
                BuildLabeledRow("KeyboardShortcutsForSelected", _currentShortcutsCombo, _removeButton),
                BuildLabeledControl("KeyboardUseNewShortcutIn", _scopeCombo),
                BuildLabeledRow("KeyboardPressShortcutKeys", _pressShortcutBox, _assignButton),
                BuildLabeledControl("KeyboardShortcutCurrentlyUsedBy", _usedByCombo),
                _desktopConflictsNote,
                queryShortcutsHeading,
                queryShortcutsTable,
                _editQueryShortcutButton,
                _executeWithoutAdditionalOptionsCheck,
                queryShortcutsNote
            }
        };

        _keyMap.Changed += OnKeyMapChanged;
        DetachedFromVisualTree += (_, _) => _keyMap.Changed -= OnKeyMapChanged;

        RefreshFromSettings();
    }

    internal ComboBox SchemeCombo => _schemeCombo;
    internal Button ResetButton => _resetButton;
    internal TextBox CommandFilterBox => _commandFilterBox;
    internal ListBox CommandList => _commandList;
    internal ComboBox CurrentShortcutsCombo => _currentShortcutsCombo;
    internal Button RemoveButton => _removeButton;
    internal ComboBox ScopeCombo => _scopeCombo;
    internal TextBox PressShortcutBox => _pressShortcutBox;
    internal Button AssignButton => _assignButton;
    internal ComboBox UsedByCombo => _usedByCombo;
    internal TextBlock DesktopConflictsNote => _desktopConflictsNote;
    internal StackPanel QueryShortcutRowsHost => _queryShortcutRowsHost;
    internal Button EditQueryShortcutButton => _editQueryShortcutButton;
    internal CheckBox ExecuteWithoutAdditionalOptionsCheck => _executeWithoutAdditionalOptionsCheck;
    internal KeyChord? CapturedChord => _capturedChord;

    /// <summary>Optional confirmation override for automated tests.</summary>
    internal Func<string, Task<bool>>? ConfirmReassignOverride { get; set; }

    internal void RefreshFromSettings()
    {
        _updatingControls = true;
        try
        {
            _allCommands = KeyboardOptions.GetAllCommandIds(_commands, _keyMap);
            _executeWithoutAdditionalOptionsCheck.IsChecked =
                _settings.Get(SettingsStore.ExecuteQueryShortcutsWithoutAdditionalOptions);
        }
        finally
        {
            _updatingControls = false;
        }

        RebuildCommandList();
        RefreshUsedBy();
        RebuildQueryShortcutRows();
    }

    /// <summary>Programmatically sets the captured chord (used by keyboard input and UI tests).</summary>
    internal void SetCapturedChord(KeyChord? chord)
    {
        _capturedChord = chord;
        _pressShortcutBox.Text = chord?.Format() ?? string.Empty;
        RefreshUsedBy();
        UpdateBindingButtons();
    }

    /// <summary>Selects a query shortcut row by its shortcut label (e.g. <c>Ctrl+3</c>).</summary>
    internal void SelectQueryShortcutRow(string shortcut)
    {
        if (_editingShortcutSlot != null && !string.Equals(_editingShortcutSlot, shortcut, StringComparison.OrdinalIgnoreCase))
            CommitActiveInlineEdit();
        _selectedShortcutSlot = shortcut;
        RebuildQueryShortcutRows();
    }

    /// <summary>Commits an active inline Query Shortcut edit if one is open.</summary>
    internal void CommitActiveInlineEdit()
    {
        if (_editingShortcutSlot is not { } slot || _activeInlineEditor is not { } editor)
            return;

        var value = editor.Text ?? string.Empty;
        _editingShortcutSlot = null;
        _activeInlineEditor = null;
        TryWrite(() => QueryShortcutCatalog.SetProcedure(_settings, slot, value));
        RebuildQueryShortcutRows();
    }

    private void OnKeyMapChanged(object? sender, EventArgs e)
    {
        RefreshSelectedCommandBindings();
        RefreshUsedBy();
    }

    private void RebuildCommandList()
    {
        var previous = _commandList.SelectedItem as string;
        var filtered = KeyboardOptions.FilterCommands(_allCommands, _commandFilterBox.Text);
        _commandList.ItemsSource = filtered;
        if (previous != null && filtered.Contains(previous, StringComparer.Ordinal))
            _commandList.SelectedItem = previous;
        else if (filtered.Count > 0)
            _commandList.SelectedIndex = 0;
        else
            _commandList.SelectedItem = null;

        RefreshSelectedCommandBindings();
    }

    private void RefreshSelectedCommandBindings()
    {
        var command = _commandList.SelectedItem as string;
        if (string.IsNullOrEmpty(command))
        {
            _currentShortcutsCombo.ItemsSource = Array.Empty<BindingItem>();
            _currentShortcutsCombo.SelectedIndex = -1;
            _currentShortcutsCombo.IsEnabled = false;
            UpdateBindingButtons();
            return;
        }

        var items = _keyMap.GetBindingsForCommand(command)
            .Select(entry => new BindingItem(entry, FormatBinding(entry)))
            .ToArray();

        _currentShortcutsCombo.ItemsSource = items;
        _currentShortcutsCombo.SelectedIndex = items.Length > 0 ? 0 : -1;
        _currentShortcutsCombo.IsEnabled = items.Length > 0;
        UpdateBindingButtons();
    }

    private void RefreshUsedBy()
    {
        if (_capturedChord is not { } chord)
        {
            _usedByCombo.ItemsSource = Array.Empty<string>();
            _usedByCombo.SelectedIndex = -1;
            _usedByCombo.IsEnabled = false;
            return;
        }

        var entries = _keyMap.GetBindingsForChord(chord)
            .Select(entry => $"{entry.Command} ({FormatBinding(entry)})")
            .ToArray();

        _usedByCombo.ItemsSource = entries;
        _usedByCombo.SelectedIndex = entries.Length > 0 ? 0 : -1;
        _usedByCombo.IsEnabled = entries.Length > 0;
    }

    private void UpdateBindingButtons()
    {
        var command = _commandList.SelectedItem as string;
        var rebindable = !string.IsNullOrEmpty(command) && KeyBindingMap.IsRebindable(command);
        _removeButton.IsEnabled = rebindable && _currentShortcutsCombo.SelectedItem is BindingItem;
        _assignButton.IsEnabled = rebindable && _capturedChord.HasValue;
    }

    private void OnCaptureBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Tab)
            return;

        e.Handled = true;
        if (e.Key == Key.Back && e.KeyModifiers == KeyModifiers.None)
        {
            SetCapturedChord(null);
            return;
        }

        if (KeyStrokeAdapter.FromKeyEvent(e) is not { } stroke)
            return;

        if (_capturedChord is { IsTwoStep: false } existing)
            SetCapturedChord(new KeyChord(existing.First, stroke));
        else
            SetCapturedChord(new KeyChord(stroke));
    }

    private async Task AssignCapturedShortcutAsync()
    {
        if (_commandList.SelectedItem is not string command ||
            !KeyBindingMap.IsRebindable(command) ||
            _capturedChord is not { } chord)
            return;

        var scope = _scopeCombo.SelectedItem is ScopeItem scopeItem
            ? scopeItem.ScopeId
            : KeyBindingScopes.Global;

        var conflicts = _keyMap.GetConflictingBindings(chord, scope, command);
        if (conflicts.Count > 0)
        {
            if (conflicts.Any(entry => !KeyBindingMap.IsRebindable(entry.Command)))
                return;

            var conflictList = string.Join(", ", conflicts.Select(entry => entry.Command).Distinct(StringComparer.Ordinal));
            var message = _language.Format("KeyboardReassignConfirm", chord.Format(), conflictList, command);
            var confirmed = ConfirmReassignOverride != null
                ? await ConfirmReassignOverride(message)
                : await ConfirmReassignDialogAsync(message);
            if (!confirmed)
                return;
        }

        if (_keyMap.Assign(command, chord, scope, replaceConflicts: true))
        {
            TryWrite(() => KeyboardOptions.SaveToSettings(_keyMap, _settings));
            SetCapturedChord(null);
            RefreshSelectedCommandBindings();
        }
    }

    private void RemoveSelectedBinding()
    {
        if (_commandList.SelectedItem is not string command ||
            !KeyBindingMap.IsRebindable(command) ||
            _currentShortcutsCombo.SelectedItem is not BindingItem selected)
            return;

        if (_keyMap.Remove(selected.Entry.Command, selected.Entry.Chord, selected.Entry.Scope))
        {
            TryWrite(() => KeyboardOptions.SaveToSettings(_keyMap, _settings));
            RefreshSelectedCommandBindings();
            RefreshUsedBy();
        }
    }

    private void ResetAllBindings()
    {
        TryWrite(() => KeyboardOptions.ResetKeyBindings(_keyMap, _settings));
        SetCapturedChord(null);
        RefreshSelectedCommandBindings();
        RefreshUsedBy();
    }

    private void BeginEditSelectedQueryShortcut()
    {
        var slot = QueryShortcutCatalog.Slots.FirstOrDefault(candidate =>
            string.Equals(candidate.Shortcut, _selectedShortcutSlot, StringComparison.OrdinalIgnoreCase));
        if (slot == null || slot.IsFixed)
            return;

        _editingShortcutSlot = slot.Shortcut;
        RebuildQueryShortcutRows();
        _activeInlineEditor?.Focus();
        _activeInlineEditor?.SelectAll();
    }

    private void RebuildQueryShortcutRows()
    {
        _queryShortcutRowsHost.Children.Clear();
        _activeInlineEditor = null;

        foreach (var slot in QueryShortcutCatalog.Slots)
            _queryShortcutRowsHost.Children.Add(BuildQueryShortcutRow(slot));

        var selected = QueryShortcutCatalog.Slots.FirstOrDefault(candidate =>
            string.Equals(candidate.Shortcut, _selectedShortcutSlot, StringComparison.OrdinalIgnoreCase));
        _editQueryShortcutButton.IsEnabled = selected is { IsFixed: false };
    }

    private Control BuildQueryShortcutRow(QueryShortcutSlot slot)
    {
        var isSelected = string.Equals(_selectedShortcutSlot, slot.Shortcut, StringComparison.OrdinalIgnoreCase);
        var isEditing = !slot.IsFixed && string.Equals(_editingShortcutSlot, slot.Shortcut, StringComparison.OrdinalIgnoreCase);
        var procedure = QueryShortcutCatalog.GetProcedure(_settings, slot);

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("120, *")
        };

        var shortcutText = new TextBlock
        {
            Name = $"QueryShortcutKey_{SanitizeName(slot.Shortcut)}",
            Text = slot.Shortcut,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (slot.IsFixed)
            shortcutText.Classes.Add("optionsMuted");
        Grid.SetColumn(shortcutText, 0);
        grid.Children.Add(shortcutText);

        if (isEditing)
        {
            var editBox = new TextBox
            {
                Name = $"QueryShortcutEdit_{SanitizeName(slot.Shortcut)}",
                Text = procedure,
                MinHeight = 24,
                Padding = new Thickness(6, 2),
                VerticalAlignment = VerticalAlignment.Center
            };
            editBox.SetValue(AutomationProperties.NameProperty,
                _language.Format("KeyboardQueryShortcutEditFor", slot.Shortcut));
            editBox.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    CommitActiveInlineEdit();
                }
                else if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    _editingShortcutSlot = null;
                    _activeInlineEditor = null;
                    RebuildQueryShortcutRows();
                }
            };
            editBox.LostFocus += (_, _) =>
            {
                if (string.Equals(_editingShortcutSlot, slot.Shortcut, StringComparison.OrdinalIgnoreCase))
                    CommitActiveInlineEdit();
            };
            _activeInlineEditor = editBox;
            Grid.SetColumn(editBox, 1);
            grid.Children.Add(editBox);
        }
        else
        {
            var procedureText = new TextBlock
            {
                Name = $"QueryShortcutProc_{SanitizeName(slot.Shortcut)}",
                Text = procedure,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (slot.IsFixed)
                procedureText.Classes.Add("optionsMuted");
            Grid.SetColumn(procedureText, 1);
            grid.Children.Add(procedureText);
        }

        var row = new Border
        {
            Name = $"QueryShortcutRow_{SanitizeName(slot.Shortcut)}",
            Classes = { "fontsColorsRow", "queryShortcutRow" },
            Padding = new Thickness(10, 5),
            Child = grid
        };
        row.Classes.Set("selected", isSelected);
        row.PointerPressed += (_, e) =>
        {
            if (isEditing)
                return;
            if (e.ClickCount >= 2 && !slot.IsFixed)
            {
                _selectedShortcutSlot = slot.Shortcut;
                BeginEditSelectedQueryShortcut();
            }
            else
            {
                SelectQueryShortcutRow(slot.Shortcut);
            }
        };
        return row;
    }

    private Grid BuildQueryShortcutsHeaderGrid()
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("120, *")
        };

        var shortcutHeader = new TextBlock
        {
            Text = _language["KeyboardQueryShortcutsColumnShortcut"],
            FontWeight = FontWeight.SemiBold
        };
        var procHeader = new TextBlock
        {
            Text = _language["KeyboardQueryShortcutsColumnStoredProcedure"],
            FontWeight = FontWeight.SemiBold
        };
        Grid.SetColumn(shortcutHeader, 0);
        Grid.SetColumn(procHeader, 1);
        grid.Children.Add(shortcutHeader);
        grid.Children.Add(procHeader);
        return grid;
    }

    private Control BuildLabeledControl(string labelKey, Control control) =>
        new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock
                {
                    Classes = { "optionsSettingLabel" },
                    Text = _language[labelKey],
                    TextWrapping = TextWrapping.Wrap
                },
                control
            }
        };

    private Control BuildLabeledRow(string labelKey, Control control, Control actionButton) =>
        new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock
                {
                    Classes = { "optionsSettingLabel" },
                    Text = _language[labelKey],
                    TextWrapping = TextWrapping.Wrap
                },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children = { control, actionButton }
                }
            }
        };

    private string FormatBinding(KeyBindingEntry entry)
    {
        var scopeLabel = _language[KeyboardOptions.GetScopeLabelKey(entry.Scope)];
        return $"{entry.Chord.Format()} ({scopeLabel})";
    }

    private Task<bool> ConfirmReassignDialogAsync(string messageText)
    {
        var message = new TextBlock { Text = messageText, TextWrapping = TextWrapping.Wrap };
        var yes = new Button
        {
            Name = "Yes",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsDefault = true,
            Content = _language["ResetWindowLayoutYes"]
        };
        yes.Classes.Add("accent");
        var no = new Button
        {
            Name = "No",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsCancel = true,
            Content = _language["ResetWindowLayoutNo"]
        };

        var dialog = new Window
        {
            Name = "ReassignShortcutDialog",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Title = _language["OptionsPageKeyboard"],
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 16,
                Children =
                {
                    message,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { yes, no }
                    }
                }
            }
        };
        yes.Click += (_, _) => dialog.Close(true);
        no.Click += (_, _) => dialog.Close(false);
        return dialog.ShowDialog<bool>(_owner);
    }

    private void TryWrite(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _reportError(ex);
        }
    }

    private static string SanitizeName(string shortcut) =>
        shortcut.Replace("+", "_", StringComparison.Ordinal);

    private sealed record ScopeItem(string ScopeId, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record BindingItem(KeyBindingEntry Entry, string Label)
    {
        public override string ToString() => Label;
    }
}
