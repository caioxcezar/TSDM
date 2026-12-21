using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

public partial class MainWindow
{
    /// <summary>Optional folder picker override for Find in Files Choose Search Folders tests.</summary>
    internal Func<Task<string?>>? PickSearchFolder { get; set; }

    /// <summary>Optional confirmation override for Replace in Files direct-to-disk saves in tests.</summary>
    internal Func<int, int, Task<bool>>? ConfirmDirectReplace { get; set; }

    internal FindInFilesView? FindInFilesView { get; private set; }
    internal FindResultsView? FindResults1View { get; private set; }
    internal FindResultsView? FindResults2View { get; private set; }

    private void RegisterFindInFiles(
        ShellDockFactory factory,
        Func<IRootDock> getLayout,
        Localizer language,
        Func<Document?> getActiveDocument,
        Func<string, OpenConnectionMode, Func<Task<IQuerySession?>>?, Task> openFilePathAsync,
        Func<Document, Task<bool>> saveDocumentAsync)
    {
        var host = new FindInFilesHostAdapter(
            this, factory, getLayout, language, getActiveDocument, openFilePathAsync, saveDocumentAsync);
        factory.FindInFilesHost = host;
        factory.FindResultNavigateRequested += match => _ = NavigateToFindResultAsync(match);

        Commands.Global.Register("FindInFiles", () =>
        {
            FindInFilesView = factory.ShowFindInFiles(getLayout(), replaceMode: false, populateFromEditor: true);
        });
        Commands.Global.Register("ReplaceInFiles", () =>
        {
            FindInFilesView = factory.ShowFindInFiles(getLayout(), replaceMode: true, populateFromEditor: true);
        });
        Commands.Global.Register("StopFindInFiles", () =>
        {
            factory.FindInFilesView?.Stop();
        }, () => factory.FindInFilesView?.IsSearching == true);

        async Task NavigateToFindResultAsync(FindInFilesMatch match)
        {
            var layout = getLayout();
            Document? targetDoc = null;

            if (!string.IsNullOrWhiteSpace(match.DocumentKey))
            {
                targetDoc = factory.GetOpenDocuments(layout).FirstOrDefault(doc =>
                    string.Equals(GetBookmarkDocumentKey(doc), match.DocumentKey, StringComparison.Ordinal));
            }

            if (targetDoc == null && !string.IsNullOrWhiteSpace(match.FilePath))
            {
                var canonical = CanonicalFilePath.Resolve(match.FilePath);
                targetDoc = factory.GetOpenDocuments(layout).FirstOrDefault(doc =>
                    doc.GetValue(CanonicalPathProperty) is { Length: > 0 } openCanonical &&
                    CanonicalFilePath.Comparer.Equals(openCanonical, canonical));

                if (targetDoc == null && File.Exists(match.FilePath))
                {
                    await openFilePathAsync(match.FilePath, OpenConnectionMode.Disconnected, null);
                    targetDoc = factory.GetOpenDocuments(layout).FirstOrDefault(doc =>
                        doc.GetValue(CanonicalPathProperty) is { Length: > 0 } openCanonical &&
                        CanonicalFilePath.Comparer.Equals(openCanonical, canonical));
                }
            }

            if (targetDoc == null)
                return;

            factory.SetActiveDockable(targetDoc);
            var editor = TryGetEditor(targetDoc);
            if (editor != null)
            {
                editor.GoToLine(Math.Max(1, match.LineNumber));
                if (match.LineNumber >= 1 && match.LineNumber <= editor.Document.LineCount)
                {
                    var line = editor.Document.GetLineByNumber(match.LineNumber);
                    var colOffset = Math.Clamp(match.Column - 1, 0, line.Length);
                    editor.CaretOffset = line.Offset + colOffset;
                    if (!match.IsFileNameOnly && match.MatchLength > 0 && line.Offset + colOffset + match.MatchLength <= editor.Document.TextLength)
                        editor.Select(line.Offset + colOffset, match.MatchLength);
                }
                editor.TextArea.Focus();
            }
        }
    }

    private static SqlEditor? TryGetEditor(Document? document) => document?.Content switch
    {
        QueryDocumentView view => view.ActiveEditor,
        SqlEditor editor => editor,
        _ => null
    };

    private static string? TryGetDocumentFilePath(Document document)
    {
        if (document.GetValue(QueryDocument.StateProperty) is { FilePath: { Length: > 0 } queryPath })
            return queryPath;
        if (document.GetValue(PlainTextDocument.StateProperty) is { FilePath: { Length: > 0 } textPath })
            return textPath;
        return document.GetValue(CanonicalPathProperty);
    }

    private sealed class FindInFilesHostAdapter(
        MainWindow owner,
        ShellDockFactory factory,
        Func<IRootDock> getLayout,
        Localizer language,
        Func<Document?> getActiveDocument,
        Func<string, OpenConnectionMode, Func<Task<IQuerySession?>>?, Task> openFilePathAsync,
        Func<Document, Task<bool>> saveDocumentAsync) : IFindInFilesHost
    {
        public IReadOnlyList<FindInFilesTargetDocument> GetCurrentDocumentTargets()
        {
            if (getActiveDocument() is not { } doc || TryGetEditor(doc) is not { } editor)
                return [];
            return [ToTarget(doc, editor)];
        }

        public IReadOnlyList<FindInFilesTargetDocument> GetAllOpenDocumentTargets()
        {
            var result = new List<FindInFilesTargetDocument>();
            foreach (var doc in factory.GetOpenDocuments(getLayout()))
            {
                if (TryGetEditor(doc) is { } editor)
                    result.Add(ToTarget(doc, editor));
            }
            return result;
        }

        public IReadOnlyList<FindInFilesTargetDocument> GetCurrentProjectTargets()
        {
            var project = factory.SolutionExplorerView?.SelectedNode?.Project
                ?? factory.Solutions.Current?.Projects.FirstOrDefault();
            if (project == null)
                return [];
            return MapProjectPaths(project.ItemPaths);
        }

        public IReadOnlyList<FindInFilesTargetDocument> GetEntireSolutionTargets()
        {
            if (factory.Solutions.Current is not { } solution)
                return [];
            return MapProjectPaths(solution.Projects.SelectMany(project => project.ItemPaths));
        }

        public IReadOnlyDictionary<string, FindInFilesTargetDocument> GetOpenDocumentsByCanonicalPath()
        {
            var map = new Dictionary<string, FindInFilesTargetDocument>(CanonicalFilePath.Comparer);
            foreach (var doc in factory.GetOpenDocuments(getLayout()))
            {
                if (TryGetEditor(doc) is not { } editor)
                    continue;
                var path = TryGetDocumentFilePath(doc);
                if (string.IsNullOrWhiteSpace(path))
                    continue;
                var canonical = CanonicalFilePath.Resolve(path);
                map[canonical] = ToTarget(doc, editor);
            }
            return map;
        }

        public string? GetSuggestedFindText(QuickFindMode mode)
        {
            if (getActiveDocument() is not { } doc || TryGetEditor(doc) is not { Document: { } textDoc } editor)
                return null;
            var suggestion = QuickFindEngine.SuggestFindText(
                textDoc.Text, editor.SelectionStart, editor.SelectionLength, editor.CaretOffset);
            return suggestion == null ? null : QuickFindEngine.EscapeForMode(suggestion, mode);
        }

        public async Task<string?> PickFolderAsync()
        {
            if (owner.PickSearchFolder is { } pick)
                return await pick();
            if (!owner.StorageProvider.CanPickFolder)
                return null;
            var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = language["FindInFilesChooseFolders"],
                AllowMultiple = false
            });
            return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
        }

        public FindResultsView? OpenResultsWindow(FindResultsTarget target)
        {
            var view = factory.ShowFindResults(getLayout(), target, focus: false);
            if (target == FindResultsTarget.FindResults1)
                owner.FindResults1View = view;
            else
                owner.FindResults2View = view;
            return view;
        }

        public async Task<bool> ConfirmDirectReplaceAsync(int fileCount, int occurrenceCount)
        {
            if (owner.ConfirmDirectReplace is { } overrideConfirm)
                return await overrideConfirm(fileCount, occurrenceCount);

            var message = new TextBlock
            {
                Text = language.Format("FindInFilesDirectReplaceConfirmMessage", occurrenceCount, fileCount),
                TextWrapping = Avalonia.Media.TextWrapping.Wrap
            };
            var yes = new Button
            {
                Name = "Yes",
                Content = language["FindInFilesDirectReplaceYes"],
                MinWidth = 90,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                IsDefault = true
            };
            yes.Classes.Add("accent");
            var no = new Button
            {
                Name = "No",
                Content = language["FindInFilesDirectReplaceNo"],
                MinWidth = 80,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                IsCancel = true
            };
            var dialog = new Window
            {
                Name = "FindInFilesDirectReplaceDialog",
                Title = language["FindInFilesDirectReplaceConfirmTitle"],
                Width = 440,
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new StackPanel
                {
                    Margin = new Avalonia.Thickness(16),
                    Spacing = 14,
                    Children =
                    {
                        message,
                        new StackPanel
                        {
                            Orientation = Avalonia.Layout.Orientation.Horizontal,
                            HorizontalAlignment = HorizontalAlignment.Right,
                            Spacing = 8,
                            Children = { yes, no }
                        }
                    }
                }
            };
            yes.Click += (_, _) => dialog.Close(true);
            no.Click += (_, _) => dialog.Close(false);
            return await dialog.ShowDialog<bool>(owner);
        }

        public async Task<int> ReplaceInDocumentAsync(
            FindInFilesTargetDocument target,
            string query,
            string replacement,
            QuickFindOptions options,
            bool saveAfterReplace,
            bool displayFileNamesOnly,
            Action<FindInFilesMatch> onMatch)
        {
            var doc = FindOpenDocument(target);
            if (doc == null && !string.IsNullOrWhiteSpace(target.FilePath) && File.Exists(target.FilePath))
            {
                // Quick check on disk before opening so we only open files that actually match.
                string? diskText = null;
                try
                {
                    await using var stream = new FileStream(target.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    diskText = (await TextFileCodec.ReadAsync(stream, settings: null)).Text;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return 0;
                }

                if (QuickFindEngine.PlanReplaceAll(diskText, query, replacement, options).Count == 0)
                    return 0;

                await openFilePathAsync(target.FilePath, OpenConnectionMode.Disconnected, null);
                doc = FindOpenDocument(target);
            }

            if (doc == null || TryGetEditor(doc) is not { Document: { } textDoc } editor || editor.IsReadOnly)
                return 0;

            var original = textDoc.Text;
            var edits = QuickFindEngine.PlanReplaceAll(original, query, replacement, options);
            if (edits.Count == 0)
                return 0;

            // Apply all edits in one undo step per document (P2-006 §7.4).
            textDoc.BeginUpdate();
            try
            {
                for (var i = edits.Count - 1; i >= 0; i--)
                {
                    var edit = edits[i];
                    textDoc.Replace(edit.Start, edit.Length, edit.Replacement);
                }
            }
            finally
            {
                textDoc.EndUpdate();
            }

            var updated = textDoc.Text;
            var matches = FindInFilesEngine.BuildReplacedMatches(
                original, updated, edits,
                target.DisplayPath, displayFileNamesOnly,
                target.FilePath, GetBookmarkDocumentKey(doc));
            foreach (var match in matches)
                onMatch(match);

            if (saveAfterReplace && !string.IsNullOrWhiteSpace(target.FilePath))
                await saveDocumentAsync(doc);

            return edits.Count;
        }

        public void SetStatus(string message) => owner.Status.ShowFindInFilesStatus(message);

        private Document? FindOpenDocument(FindInFilesTargetDocument target)
        {
            var docs = factory.GetOpenDocuments(getLayout());
            if (!string.IsNullOrWhiteSpace(target.DocumentKey))
            {
                var byKey = docs.FirstOrDefault(doc =>
                    string.Equals(GetBookmarkDocumentKey(doc), target.DocumentKey, StringComparison.Ordinal));
                if (byKey != null)
                    return byKey;
            }
            if (!string.IsNullOrWhiteSpace(target.FilePath))
            {
                var canonical = CanonicalFilePath.Resolve(target.FilePath);
                return docs.FirstOrDefault(doc =>
                    doc.GetValue(CanonicalPathProperty) is { Length: > 0 } openCanonical &&
                    CanonicalFilePath.Comparer.Equals(openCanonical, canonical));
            }
            return null;
        }

        private IReadOnlyList<FindInFilesTargetDocument> MapProjectPaths(IEnumerable<string> paths)
        {
            var openByPath = GetOpenDocumentsByCanonicalPath();
            var seen = new HashSet<string>(CanonicalFilePath.Comparer);
            var list = new List<FindInFilesTargetDocument>();
            foreach (var path in paths)
            {
                if (string.IsNullOrWhiteSpace(path))
                    continue;
                var canonical = CanonicalFilePath.Resolve(path);
                if (!seen.Add(canonical))
                    continue;
                list.Add(openByPath.TryGetValue(canonical, out var open)
                    ? open with { DisplayPath = path, FilePath = path }
                    : new FindInFilesTargetDocument(path, path));
            }
            return list;
        }

        private static FindInFilesTargetDocument ToTarget(Document doc, SqlEditor editor)
        {
            var path = TryGetDocumentFilePath(doc);
            var display = !string.IsNullOrWhiteSpace(path) ? path : (doc.Title ?? string.Empty);
            return new FindInFilesTargetDocument(display, path, GetBookmarkDocumentKey(doc), editor.Document?.Text ?? string.Empty);
        }
    }
}
