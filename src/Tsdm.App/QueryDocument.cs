using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Dock.Model.Avalonia.Controls;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class QueryDocument(Window owner, Localizer language, Document tab, SqlEditor editor)
{
    private string _savedText = string.Empty;
    private IStorageFile? _file;
    private IDisposable? _defaultTitle;
    internal bool IsSaving { get; private set; }

    internal static readonly AttachedProperty<QueryDocument?> StateProperty =
        AvaloniaProperty.RegisterAttached<QueryDocument, Document, QueryDocument?>("State");

    internal Func<FilePickerSaveOptions, Task<IStorageFile?>> PickFile { get; set; } =
        owner.StorageProvider.SaveFilePickerAsync;

    internal void Initialize(int number, CommandScope commands)
    {
        tab.SetValue(StateProperty, this);
        _defaultTitle = tab.Bind(Document.TitleProperty, new Binding("[SqlEditorTab]")
        {
            Source = language,
            Converter = new FuncValueConverter<string, string>(format =>
                string.Format(System.Globalization.CultureInfo.InvariantCulture, format!, number))
        });
        editor.TextChanged += (_, _) => UpdateModified();
        commands.Register("SaveDocument", async () => await SaveAsync());
        commands.Register("SaveDocumentAs", async () => await SaveAsync(saveAs: true));
    }

    internal async Task<bool> SaveAsync(bool saveAs = false)
    {
        if (IsSaving)
            return false;
        IsSaving = true;
        try
        {
            var file = _file;
            if (saveAs || file == null)
            {
                file = await PickFile(new FilePickerSaveOptions
                {
                    Title = language["SaveQueryAs"],
                    SuggestedFileName = tab.Title,
                    DefaultExtension = "sql",
                    FileTypeChoices =
                    [
                        new FilePickerFileType(language["SqlFiles"]) { Patterns = ["*.sql"] },
                        new FilePickerFileType(language["AllFiles"]) { Patterns = ["*"] }
                    ]
                });
                if (file == null)
                    return false;
            }

            var text = editor.Text;
            await using (var stream = await file.OpenWriteAsync())
            {
                if (stream.CanSeek)
                    stream.SetLength(0);
                await using var writer = new StreamWriter(stream, new UTF8Encoding(true), leaveOpen: true);
                await writer.WriteAsync(text.ReplaceLineEndings("\n"));
            }

            _file = file;
            _savedText = text;
            _defaultTitle?.Dispose();
            _defaultTitle = null;
            tab.Title = file.Name;
            UpdateModified();
            return !tab.IsModified;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await new ErrorDialog(language["SaveDocument"], language["SaveQueryFailed"],
                [new OperationError(ex.Message)]).ShowDialog(owner);
            return false;
        }
        finally
        {
            IsSaving = false;
        }
    }

    internal async Task<bool> ConfirmCloseAsync()
    {
        var dialog = new Window
        {
            Title = string.Empty,
            Width = 427,
            Height = 314,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var content = new DockPanel { Margin = new Thickness(16) };
        var heading = new TextBlock { Margin = new Thickness(0, 0, 0, 8) };
        heading.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "SaveChangesPrompt"));
        DockPanel.SetDock(heading, Avalonia.Controls.Dock.Top);
        content.Children.Add(heading);
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 12, 0, 0)
        };
        DockPanel.SetDock(actions, Avalonia.Controls.Dock.Bottom);
        content.Children.Add(actions);
        content.Children.Add(new ListBox { Items = { language.Format("ModifiedDocumentName", tab.Title) } });
        var save = AddButton("SaveDocument", CloseChoice.Save);
        save.IsDefault = true;
        save.Classes.Add("accent");
        AddButton("DontSave", CloseChoice.Discard);
        AddButton("ConnectionCancel", CloseChoice.Cancel).IsCancel = true;
        dialog.Content = content;
        var choice = await dialog.ShowDialog<CloseChoice>(owner);
        return choice == CloseChoice.Discard || choice == CloseChoice.Save && await SaveAsync();

        Button AddButton(string key, CloseChoice choice)
        {
            var button = new Button();
            button.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, key));
            button.Click += (_, _) => dialog.Close(choice);
            actions.Children.Add(button);
            return button;
        }
    }

    private void UpdateModified() => tab.IsModified = !string.Equals(editor.Text, _savedText, StringComparison.Ordinal);

    private enum CloseChoice { Cancel, Save, Discard }
}
