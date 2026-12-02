using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using AvaloniaEdit;
using Dock.Model.Avalonia.Controls;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Editable JSON document tab for user <c>settings.json</c> opened from Options ▸ Edit
/// user settings as JSON (DLG-010 §4, §7).</summary>
internal sealed class SettingsJsonEditor : TextEditor
{
    internal static readonly AttachedProperty<SettingsJsonEditor?> StateProperty =
        AvaloniaProperty.RegisterAttached<SettingsJsonEditor, Document, SettingsJsonEditor?>("State");

    private readonly Window _owner;
    private readonly Localizer _language;
    private readonly Document _tab;
    private readonly SettingsStore _settings;
    private string _savedText = string.Empty;
    private bool _reloading;
    private bool _saving;
    private bool _disposed;

    protected override Type StyleKeyOverride => typeof(TextEditor);

    public SettingsJsonEditor(Window owner, Localizer language, Document tab, SettingsStore settings)
    {
        _owner = owner;
        _language = language;
        _tab = tab;
        _settings = settings;

        Classes.Add("settingsJsonEditor");
        SetValue(MainWindow.IsTextEditorProperty, true);
        SetValue(MainWindow.KeyScopeProperty, KeyBindingScopes.TextEditor);
        Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "SettingsJsonEditorName"));
        ShowLineNumbers = true;
        WordWrap = false;
        EditorRectangularSelection.InstallClipboardHandlers(this);
        tab.SetValue(StateProperty, this);

        ActualThemeVariantChanged += (_, _) => RefreshHighlighting();
        RefreshHighlighting();
        LoadFromStore();

        TextChanged += (_, _) =>
        {
            if (!_reloading)
                _tab.IsModified = !string.Equals(Text, _savedText, StringComparison.Ordinal);
        };

        _settings.Changed += OnSettingsChanged;
    }

    internal bool IsSaving => _saving;

    internal void ToggleWordWrap() => WordWrap = !WordWrap;

    public void RegisterCommands(CommandScope document, Action refresh)
    {
        var focus = new CommandScope();
        SetValue(MainWindow.CommandScopeProperty, focus);
        focus.Register("Undo", () => Undo(), () => CanUndo);
        focus.Register("Redo", () => Redo(), () => CanRedo);
        focus.Register("Cut", Cut, () => CanCut);
        focus.Register("Copy", Copy, () => CanCopy);
        focus.Register("Paste", Paste, () => CanPaste);
        focus.Register("Delete", Delete, () => CanDelete);
        focus.Register("SelectAll", SelectAll, () => CanSelectAll);
        focus.Register("WordWrap", ToggleWordWrap, () => Document != null);
        EditorRectangularSelection.RegisterBoxSelectCommands(this, focus);
        document.Register("SaveDocument", async () => await SaveAsync());
        document.Register("SaveDocumentAs", async () => await SaveAsync());
        TextArea.SelectionChanged += (_, _) => refresh();
        TextChanged += (_, _) => refresh();
    }

    internal async Task<bool> SaveAsync()
    {
        if (_saving)
            return false;
        _saving = true;
        try
        {
            var normalized = Text.ReplaceLineEndings("\n");
            if (!SettingsStore.TryValidateJsonObject(normalized, out var error))
            {
                await new ErrorDialog(_language["SaveDocument"], _language["OptionsJsonInvalidMessage"],
                    [new OperationError(error ?? _language["OptionsJsonInvalidMessage"])]).ShowDialog(_owner);
                return false;
            }

            _settings.SaveRawJson(normalized);
            _savedText = Text;
            _tab.IsModified = false;
            (_owner as MainWindow)?.Status.ShowItemsSaved();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            await new ErrorDialog(_language["SaveDocument"], _language["OptionsJsonSaveFailed"],
                [new OperationError(ex.Message)]).ShowDialog(_owner);
            return false;
        }
        finally
        {
            _saving = false;
        }
    }

    internal async Task<bool> ConfirmCloseAsync()
    {
        if (!_tab.IsModified)
            return true;

        var message = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        message.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, "SaveChangesPrompt"));
        var item = new TextBlock { Text = _tab.Title, Margin = new Thickness(12, 0, 0, 0) };
        var yes = new Button { Name = "Yes", MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = true };
        yes.Classes.Add("accent");
        yes.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, "ResetWindowLayoutYes"));
        var no = new Button { Name = "No", MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
        no.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, "ResetWindowLayoutNo"));
        var cancel = new Button { Name = "Cancel", MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center, IsCancel = true };
        cancel.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, "Cancel"));

        var dialog = new Window
        {
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 12,
                Children =
                {
                    message,
                    item,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { yes, no, cancel }
                    }
                }
            }
        };
        dialog.Bind(Window.TitleProperty, LocExtension.Bind(_language, "ProductName"));

        bool? result = null;
        yes.Click += (_, _) => { result = true; dialog.Close(); };
        no.Click += (_, _) => { result = false; dialog.Close(); };
        cancel.Click += (_, _) => { result = null; dialog.Close(); };
        await dialog.ShowDialog(_owner);

        if (result == true)
            return await SaveAsync();
        return result == false;
    }

    internal void Close()
    {
        if (_disposed)
            return;
        _disposed = true;
        _settings.Changed -= OnSettingsChanged;
    }

    private void OnSettingsChanged(object? sender, string? key)
    {
        if (_disposed || _saving || _tab.IsModified)
            return;

        if (Dispatcher.UIThread.CheckAccess())
            LoadFromStore();
        else
            Dispatcher.UIThread.Post(() =>
            {
                if (!_disposed && !_saving && !_tab.IsModified)
                    LoadFromStore();
            });
    }

    private void LoadFromStore()
    {
        string content;
        try
        {
            content = _settings.ReadRawJson();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }

        _reloading = true;
        try
        {
            _savedText = content;
            Text = content;
            _tab.IsModified = false;
        }
        finally
        {
            _reloading = false;
        }
    }

    private void RefreshHighlighting() =>
        SyntaxHighlighting = EditorHighlighting.Load("Json.xshd", ActualThemeVariant);
}
