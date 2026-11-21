using System.Data.Common;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Dock.Model.Avalonia.Controls;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

internal sealed class QueryDocument(Window owner, Localizer language, Document tab, QueryDocumentView view,
    IQuerySession? session)
{
    private readonly SqlEditor editor = view.Editor;
    private readonly QueryRunGate _gate = new();
    private readonly StringBuilder _output = new();
    private string _savedText = string.Empty;
    private IStorageFile? _file;
    private int _number;
    private bool _flushPending;
    private bool _hasRun;
    private bool _connecting;
    private Func<Task<IQuerySession?>> _connect = () => Task.FromResult<IQuerySession?>(null);
    private CancellationTokenSource? _execution;
    private Task _running = Task.CompletedTask;
    private Action _refreshCommands = () => { };
    internal bool IsSaving { get; private set; }

    internal static readonly AttachedProperty<QueryDocument?> StateProperty =
        AvaloniaProperty.RegisterAttached<QueryDocument, Document, QueryDocument?>("State");

    internal Func<FilePickerSaveOptions, Task<IStorageFile?>> PickFile { get; set; } =
        owner.StorageProvider.SaveFilePickerAsync;

    internal IQuerySession? Session { get; private set; } = session;
    internal bool IsExecuting { get; private set; }
    internal bool IsClosed => _gate.IsClosed;
    internal string Output => view.Output.Text ?? string.Empty;
    internal string? Status => view.Status.Text;

    /// <summary>File-name part of the tab title (QE-001 §4).</summary>
    internal string FileName => _file?.Name ?? language.Format("SqlEditorTab", _number);

    /// <param name="connect">Shows DLG-001 for this editor and returns the attached session,
    /// or null when the user cancels.</param>
    internal void Initialize(int number, CommandScope commands, Action refreshCommands,
        Func<Task<IQuerySession?>>? connect = null)
    {
        _number = number;
        _refreshCommands = refreshCommands;
        if (connect != null)
            _connect = connect;
        tab.SetValue(StateProperty, this);
        language.PropertyChanged += LanguageChanged;
        UpdateTitle();
        editor.TextChanged += (_, _) => UpdateModified();
        editor.RegisterCommands(new CommandScope(), commands, refreshCommands);
        commands.Register("SaveDocument", async () => await SaveAsync());
        commands.Register("SaveDocumentAs", async () => await SaveAsync(saveAs: true));
        commands.Register("ExecuteQuery", async () => await ExecuteAsync(), () => !IsExecuting && !_connecting && !IsClosed);
        commands.Register("ShowResultsPane", () => view.ResultsVisible = !view.ResultsVisible, () => _hasRun);
    }

    /// <summary>Runs the selection, or the whole text when nothing is selected, batch by batch
    /// (QE-003 §7). A disconnected editor shows DLG-001 first; canceling it runs nothing. The
    /// editor stays editable while the batches run; they keep the text captured here (QE-002 §7).
    /// The returned task completes when the execution has finished.</summary>
    internal async Task ExecuteAsync()
    {
        if (IsExecuting || _connecting || IsClosed)
            return;
        var (sql, firstLine) = CaptureText();
        if (Session == null && !await ConnectAsync())
            return;
        var run = _gate.Begin();
        var execution = _execution = new CancellationTokenSource();
        IsExecuting = true;
        _hasRun = true;
        view.ResultsVisible = true;
        _output.Clear();
        view.Output.Text = string.Empty;
        view.Status.Text = language["QueryExecutingStatus"];
        UpdateTitle();
        _refreshCommands();
        await (_running = RunAsync(Session!, sql, firstLine, run, execution));
    }

    /// <summary>The text Execute sends and the editor line it starts on (QE-003 §7 What text is
    /// executed). A box selection yields its fragments joined by line breaks.</summary>
    private (string Text, int FirstLine) CaptureText()
    {
        var selection = editor.TextArea.Selection;
        return selection.IsEmpty
            ? (editor.Text, 1)
            : (selection.GetText(), Math.Min(selection.StartPosition.Line, selection.EndPosition.Line));
    }

    private async Task<bool> ConnectAsync()
    {
        _connecting = true;
        _refreshCommands();
        IQuerySession? connected;
        try
        {
            connected = await _connect();
        }
        finally
        {
            _connecting = false;
            _refreshCommands();
        }
        if (connected == null)
            return false;
        if (IsClosed)
        {
            await connected.DisposeAsync();
            return false;
        }
        Session = connected;
        UpdateTitle();
        return true;
    }

    private async Task RunAsync(IQuerySession current, string sql, int firstLine, long run,
        CancellationTokenSource execution)
    {
        BatchOutcome outcome;
        try
        {
            outcome = await BatchScriptRunner.RunAsync(current, BatchSplitter.Split(sql), item =>
                Dispatcher.UIThread.Post(() => Receive(run, item)), firstLine, execution.Token);
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            Dispatcher.UIThread.Post(() => Append(run, ex.Message));
            outcome = BatchOutcome.Failed;
        }
        // Posted after every event of this run, so the status is applied last.
        Dispatcher.UIThread.Post(() => Finish(run, outcome));
    }

    private void Receive(long run, BatchEvent item)
    {
        switch (item)
        {
            case BatchEvent.Columns columns:
                Append(run, string.Join('\t', columns.Items.Select(column => column.Name)));
                break;
            case BatchEvent.Row row:
                Append(run, string.Join('\t', row.Cells.Select(cell => cell ?? "NULL")));
                break;
            case BatchEvent.RowCount count:
                Append(run, language.Format("RowsAffectedMessage", count.Count));
                break;
            case BatchEvent.Diagnostic message when message.Severity > 10:
                Append(run, language.Format("ErrorMessageHeader", message.Number, message.Severity,
                    message.State, message.Line));
                Append(run, message.Text);
                break;
            case BatchEvent.Diagnostic message:
                Append(run, message.Text);
                break;
            case BatchEvent.LoopStart:
                Append(run, language["ExecutionLoopStartMessage"]);
                break;
            case BatchEvent.LoopEnd loop:
                Append(run, language.Format("ExecutionLoopEndMessage", loop.Count));
                break;
        }
    }

    private void Append(long run, string line)
    {
        if (!_gate.Accepts(run))
            return;
        _output.AppendLine(line);
        if (_flushPending)
            return;
        _flushPending = true;
        Dispatcher.UIThread.Post(() =>
        {
            _flushPending = false;
            if (!IsClosed)
                view.Output.Text = _output.ToString();
        }, DispatcherPriority.Background);
    }

    private void Finish(long run, BatchOutcome outcome)
    {
        if (!_gate.Accepts(run))
            return;
        IsExecuting = false;
        view.Output.Text = _output.ToString();
        view.Status.Text = language[outcome switch
        {
            BatchOutcome.Succeeded => "QuerySucceededStatus",
            BatchOutcome.Canceled => "QueryCanceledStatus",
            _ => "QueryErrorsStatus"
        }];
        UpdateTitle();
        _refreshCommands();
    }

    /// <summary>Drops pending output, cancels a running batch and closes the editor's
    /// connection (QE-001 §7 Closing 5).</summary>
    internal async Task CloseAsync()
    {
        if (IsClosed)
            return;
        _gate.Close();
        language.PropertyChanged -= LanguageChanged;
        if (_execution is { } execution)
            await execution.CancelAsync();
        await _running;
        if (Session is { } current)
        {
            Session = null;
            await current.DisposeAsync();
        }
    }

    private void LanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName == "Item[]")
            UpdateTitle();
    }

    private void UpdateTitle()
    {
        var name = FileName;
        if (IsExecuting)
            tab.Title = language.Format("QueryTabExecuting", name);
        else if (Session is { } current)
            tab.Title = language.Format("QueryTabConnected", name, current.Server, current.Database,
                current.Login, current.Spid);
        else
            tab.Title = language.Format("QueryTabDisconnected", name);
        tab.SetValue(MainWindow.QueryTitleProperty, Session is { } connected
            ? new QueryWindowTitle(connected.Server, connected.Database, false, name)
            : null);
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
                    SuggestedFileName = FileName,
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
            editor.ChangeBar.MarkSaved();
            UpdateTitle();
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
        content.Children.Add(new ListBox { Items = { language.Format("ModifiedDocumentName", FileName) } });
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
