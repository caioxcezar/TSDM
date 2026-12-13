using Tsdm.Core;

namespace Tsdm.App;

internal sealed partial class QueryDocument
{
    private static readonly TimeSpan DiagnosticDelay = TimeSpan.FromMilliseconds(500);
    private CancellationTokenSource? _diagnosticCancellation;
    private readonly SemaphoreSlim _diagnosticParserSlot = new(1);

    internal IReadOnlyList<SqlSyntaxDiagnostic> Diagnostics { get; private set; } = [];
    internal event EventHandler? DiagnosticsChanged;

    private bool ShowSquiggles =>
        (settings?.Get(SettingsStore.IntelliSenseUnderlineErrors) ?? true) &&
        (settings?.Get(SettingsStore.EditorShowErrorSquiggles) ?? true);

    private void ScheduleDiagnostics()
    {
        _diagnosticCancellation?.Cancel();
        _diagnosticCancellation = null;
        SetDiagnostics([]);
        view.MarginBar.SetIssueCount(null);
        if (IsClosed || Session is null || !IsIntelliSenseEnabled || IsSqlCmdMode || editor.Document.TextLength == 0)
            return;

        var cancellation = new CancellationTokenSource();
        _diagnosticCancellation = cancellation;
        _ = AnalyzeAfterDelayAsync(cancellation);
    }

    private async Task AnalyzeAfterDelayAsync(CancellationTokenSource cancellation)
    {
        var token = cancellation.Token;
        try
        {
            await Task.Delay(DiagnosticDelay, token);
            await _diagnosticParserSlot.WaitAsync(token);
            try
            {
                if (!IsIntelliSenseActive)
                    return;

                var text = editor.Text;
                var engine = Session?.EngineMajorVersion;
                var options = _queryOptions;
                var diagnostics = await Task.Run(() => SqlSyntaxDiagnostics.Analyze(text, engine,
                    options.BatchSeparator, options.SetQuotedIdentifier, token), token);
                if (!token.IsCancellationRequested)
                {
                    SetDiagnostics(diagnostics);
                    view.MarginBar.SetIssueCount(diagnostics.Count);
                }
            }
            finally
            {
                _diagnosticParserSlot.Release();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        finally
        {
            if (ReferenceEquals(_diagnosticCancellation, cancellation))
                _diagnosticCancellation = null;
            cancellation.Dispose();
        }
    }

    private void SetDiagnostics(IReadOnlyList<SqlSyntaxDiagnostic> diagnostics)
    {
        if (Diagnostics.Count == 0 && diagnostics.Count == 0)
            return;
        Diagnostics = diagnostics;
        ApplyDiagnosticDecorations();
        DiagnosticsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ApplyDiagnosticDecorations()
    {
        var visible = ShowSquiggles ? Diagnostics : [];
        editor.ShowDiagnostics(visible);
        view.SecondaryEditor?.ShowDiagnostics(visible);
    }

    internal void GoToDiagnostic(SqlSyntaxDiagnostic diagnostic) =>
        ActiveEditor.GoToLocation(diagnostic.Line, diagnostic.Column);

    internal int DiagnosticCaretOffset => ActiveEditor.CaretOffset;
}
