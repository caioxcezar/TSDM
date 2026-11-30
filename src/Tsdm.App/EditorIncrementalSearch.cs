using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Integrates <see cref="IncrementalSearchSession"/> with <see cref="SqlEditor"/>:
/// intercepts typed text, Backspace, Esc, and Enter; highlights matches; skips hidden text ranges;
/// updates the application status bar; and applies an original binocular-with-arrow pointer cursor
/// (QE-002 §7 Navigation, SH-005 §7, SH-007 §7.8).</summary>
internal sealed class EditorIncrementalSearch
{
    private static readonly Lazy<Cursor> ForwardCursor = new(() => CreateSearchCursor(reverse: false));
    private static readonly Lazy<Cursor> ReverseCursor = new(() => CreateSearchCursor(reverse: true));

    private readonly SqlEditor _editor;
    private IncrementalSearchSession _session = new();
    private ShellStatus? _status;
    private Cursor? _savedEditorCursor;
    private Cursor? _savedTextViewCursor;
    private Cursor? _activeCursor;
    private bool _applyingMatch;
    private bool _updatingStatus;

    public EditorIncrementalSearch(SqlEditor editor)
    {
        _editor = editor;
        _editor.AddHandler(InputElement.TextInputEvent, HandleTextInput, RoutingStrategies.Tunnel);
        _editor.TextArea.AddHandler(InputElement.PointerPressedEvent, HandlePointerPressed, RoutingStrategies.Tunnel);
        _editor.TextArea.LostFocus += (_, _) => End(restoreStatus: true);
        _editor.DocumentChanged += (_, _) => End(restoreStatus: true);
        _editor.TextChanged += (_, _) =>
        {
            if (!_applyingMatch && IsActive)
                End(restoreStatus: true);
        };
    }

    /// <summary>Raised when incremental search finishes so navigation history can record the destination.</summary>
    public event EventHandler? Ended;

    /// <summary>Optional provider returning hidden/collapsed 0-based spans that incremental search must skip.</summary>
    public Func<IReadOnlyList<SearchTextRange>>? HiddenRangesProvider { get; set; }

    public bool IsActive => _session.IsActive;

    public IncrementalSearchSnapshot Snapshot => _session.Current;

    public IncrementalSearchDirection Direction => _session.Current.Direction;

    public string Query => _session.Current.Query;

    public bool IsFound => _session.Current.Found;

    /// <summary>The binocular-with-arrow cursor currently installed on the editor, or null when inactive.</summary>
    internal Cursor? ActiveCursor => _activeCursor;

    /// <summary>Attaches this editor's incremental search to the window's shared status bar and search state.</summary>
    internal void Attach(ShellStatus? status, SearchSessionState? sharedState)
    {
        if (_status != null)
            _status.Changed -= OnShellStatusChanged;

        _status = status;
        _session = new IncrementalSearchSession(sharedState);

        if (_status != null)
            _status.Changed += OnShellStatusChanged;
    }

    internal void Detach()
    {
        End(restoreStatus: true);
        if (_status != null)
        {
            _status.Changed -= OnShellStatusChanged;
            _status = null;
        }
    }

    /// <summary>Starts incremental search in <paramref name="direction"/>, or finds the next occurrence
    /// if incremental search is already active (Ctrl+I / Ctrl+Shift+I / Edit ▸ Advanced ▸ Incremental Search).</summary>
    public void StartOrFindNext(IncrementalSearchDirection direction = IncrementalSearchDirection.Forward)
    {
        if (_editor.Document == null)
            return;

        if (!IsActive)
        {
            _editor.DismissCompletion();
            _editor.TextArea.Focus();
            _savedEditorCursor = _editor.Cursor;
            _savedTextViewCursor = _editor.TextArea.TextView.Cursor;

            var snapshot = _session.Start(_editor.CaretOffset, direction);
            ApplyCursor(direction);
            ApplySnapshot(snapshot, selectMatch: false);
            return;
        }

        ApplyCursor(direction);
        var next = _session.FindNext(direction, _editor.Text, CollectHiddenRanges());
        ApplySnapshot(next, selectMatch: true);
    }

    /// <summary>Handles Backspace, Esc, Enter, and navigation keys while incremental search is active.</summary>
    public bool TryHandleKeyDown(KeyEventArgs e, bool isWaitingForChord = false)
    {
        if (!IsActive)
            return false;

        // SH-005 §7 rule 5: let a pending chord finish or cancel via Esc before incremental search reacts.
        if (isWaitingForChord)
            return false;

        if (IsModifierKey(e.Key))
            return false;

        if (e.KeyModifiers == KeyModifiers.None)
        {
            switch (e.Key)
            {
                case Key.Escape:
                case Key.Enter:
                    End(restoreStatus: true);
                    e.Handled = true;
                    return true;
                case Key.Back:
                    var shortened = _session.Backspace(_editor.Text, CollectHiddenRanges());
                    ApplySnapshot(shortened, selectMatch: true);
                    e.Handled = true;
                    return true;
                case Key.Left:
                case Key.Right:
                case Key.Up:
                case Key.Down:
                case Key.Home:
                case Key.End:
                case Key.PageUp:
                case Key.PageDown:
                case Key.Tab:
                case Key.Delete:
                case Key.Insert:
                    End(restoreStatus: true);
                    return false;
            }
        }

        return false;
    }

    /// <summary>Ends incremental search, restores the editor cursor, and optionally clears the status bar text.</summary>
    public void End(bool restoreStatus = true)
    {
        if (!IsActive)
            return;

        _session.End();
        RestoreCursor();

        if (restoreStatus && _status != null)
        {
            _updatingStatus = true;
            try
            {
                _status.EndIncrementalSearch();
            }
            finally
            {
                _updatingStatus = false;
            }
        }

        Ended?.Invoke(this, EventArgs.Empty);
    }

    private void HandleTextInput(object? sender, TextInputEventArgs e)
    {
        if (!IsActive || string.IsNullOrEmpty(e.Text))
            return;

        // Ignore control characters (Enter, Esc, Backspace, Ctrl-key control codes); they are handled on KeyDown.
        var printable = FilterPrintable(e.Text);
        if (printable.Length == 0)
            return;

        e.Handled = true;
        var snapshot = _session.AppendText(printable, _editor.Text, CollectHiddenRanges());
        ApplySnapshot(snapshot, selectMatch: true);
    }

    private void HandlePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (IsActive)
            End(restoreStatus: true);
    }

    private void OnShellStatusChanged(object? sender, EventArgs e)
    {
        if (_updatingStatus || !IsActive || _status == null)
            return;

        // SH-005 §7 rule 5: a file saved during a search ends the search and leaves "Item(s) Saved" visible.
        if (_status.Message.Kind != ShellStatusKind.IncrementalSearch)
            End(restoreStatus: false);
    }

    private void ApplySnapshot(IncrementalSearchSnapshot snapshot, bool selectMatch)
    {
        if (_editor.Document is { } document)
        {
            _applyingMatch = true;
            try
            {
                if (!selectMatch || snapshot.Query.Length == 0)
                {
                    _editor.TextArea.ClearSelection();
                    _editor.CaretOffset = Math.Clamp(snapshot.CaretOffset, 0, document.TextLength);
                    _editor.TextArea.Caret.BringCaretToView();
                }
                else if (snapshot.Found && snapshot.MatchLength > 0)
                {
                    var start = Math.Clamp(snapshot.MatchStart, 0, document.TextLength);
                    var length = Math.Clamp(snapshot.MatchLength, 0, document.TextLength - start);
                    _editor.Select(start, length);
                    _editor.CaretOffset = start + length;
                    _editor.TextArea.Caret.BringCaretToView();
                }
            }
            finally
            {
                _applyingMatch = false;
            }
        }

        if (_status != null)
        {
            _updatingStatus = true;
            try
            {
                _status.ShowIncrementalSearch(
                    snapshot.Query,
                    snapshot.Found,
                    snapshot.Direction == IncrementalSearchDirection.Reverse);
            }
            finally
            {
                _updatingStatus = false;
            }
        }
    }

    private IReadOnlyList<SearchTextRange>? CollectHiddenRanges() => HiddenRangesProvider?.Invoke();

    private void ApplyCursor(IncrementalSearchDirection direction)
    {
        var cursor = direction == IncrementalSearchDirection.Reverse
            ? ReverseCursor.Value
            : ForwardCursor.Value;
        _activeCursor = cursor;
        _editor.Cursor = cursor;
        _editor.TextArea.TextView.Cursor = cursor;
    }

    private void RestoreCursor()
    {
        _activeCursor = null;
        _editor.Cursor = _savedEditorCursor;
        _editor.TextArea.TextView.Cursor = _savedTextViewCursor;
        _savedEditorCursor = null;
        _savedTextViewCursor = null;
    }

    private static string FilterPrintable(string text)
    {
        foreach (var ch in text)
        {
            if (char.IsControl(ch))
                return new string(text.Where(c => !char.IsControl(c)).ToArray());
        }
        return text;
    }

    private static bool IsModifierKey(Key key) => key is
        Key.LeftCtrl or Key.RightCtrl or
        Key.LeftShift or Key.RightShift or
        Key.LeftAlt or Key.RightAlt or
        Key.LWin or Key.RWin;

    /// <summary>Draws an original 24×24 binocular-with-arrow pointer cursor for TSDM (QE-002 §7).</summary>
    private static Cursor CreateSearchCursor(bool reverse)
    {
        const int size = 24;
        var mask = new byte[size * size]; // 0 = transparent, 1 = ink

        void Set(int x, int y)
        {
            if ((uint)x < size && (uint)y < size)
                mask[y * size + x] = 1;
        }

        void Rect(int x0, int y0, int x1, int y1)
        {
            for (var y = y0; y <= y1; y++)
            {
                for (var x = x0; x <= x1; x++)
                    Set(x, y);
            }
        }

        // Original binoculars silhouette in the upper-left area.
        // Left & right eyepieces
        Rect(4, 2, 7, 4);
        Rect(11, 2, 14, 4);
        // Bridge
        Rect(7, 5, 11, 7);
        // Left barrel & objective lens
        Rect(2, 5, 7, 11);
        Rect(3, 12, 6, 12);
        // Right barrel & objective lens
        Rect(11, 5, 16, 11);
        Rect(12, 12, 15, 12);

        // Cut out inner lens highlights for readability.
        mask[8 * size + 4] = 0;
        mask[9 * size + 4] = 0;
        mask[8 * size + 13] = 0;
        mask[9 * size + 13] = 0;

        // Direction arrow on the lower right (down for forward, up for reverse).
        Rect(17, 13, 18, 20);
        if (!reverse)
        {
            // Downward arrowhead
            Rect(15, 18, 20, 18);
            Rect(16, 19, 19, 19);
            Rect(17, 20, 18, 21);
        }
        else
        {
            // Upward arrowhead
            Rect(17, 11, 18, 12);
            Rect(16, 13, 19, 13);
            Rect(15, 14, 20, 14);
        }

        // Render premultiplied BGRA8888 with a 1px white halo around dark ink so it is clear on light and dark themes.
        var pixels = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var idx = y * size + x;
                var pixelOffset = idx * 4;
                if (mask[idx] == 1)
                {
                    pixels[pixelOffset + 0] = 0x20; // B
                    pixels[pixelOffset + 1] = 0x20; // G
                    pixels[pixelOffset + 2] = 0x20; // R
                    pixels[pixelOffset + 3] = 0xFF; // A
                    continue;
                }

                var hasNeighbor = false;
                for (var dy = -1; dy <= 1 && !hasNeighbor; dy++)
                {
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        var nx = x + dx;
                        var ny = y + dy;
                        if ((uint)nx < size && (uint)ny < size && mask[ny * size + nx] == 1)
                        {
                            hasNeighbor = true;
                            break;
                        }
                    }
                }

                if (hasNeighbor)
                {
                    pixels[pixelOffset + 0] = 0xFF;
                    pixels[pixelOffset + 1] = 0xFF;
                    pixels[pixelOffset + 2] = 0xFF;
                    pixels[pixelOffset + 3] = 0xFF;
                }
            }
        }

        try
        {
            var bitmap = new WriteableBitmap(
                new PixelSize(size, size),
                new Vector(96, 96),
                PixelFormat.Bgra8888,
                AlphaFormat.Premul);
            using (var fb = bitmap.Lock())
                Marshal.Copy(pixels, 0, fb.Address, pixels.Length);
            return new Cursor(bitmap, new PixelPoint(4, 4));
        }
        catch
        {
            return new Cursor(StandardCursorType.Arrow);
        }
    }
}
