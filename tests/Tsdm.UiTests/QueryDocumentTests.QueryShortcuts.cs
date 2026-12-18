using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>S-23: query shortcuts Alt+F1 and Ctrl+0…Ctrl+9 (SH-007 §7 rule 4, §9, §11).</summary>
public partial class QueryDocumentTests
{
    [AvaloniaFact]
    public async Task SH007_05_AltF1WithSelectedTableNameRunsSpHelpAndShowsItsResultSets()
    {
        using var paths = new TemporaryMessageSettings();
        var session = new FakeQuerySession
        {
            // sp_help on a table returns several result sets; two are enough to prove each is shown.
            OnExecute = receive =>
            {
                receive(new BatchEvent.Columns(0,
                    [new ResultColumn("Name", "nvarchar", false), new ResultColumn("Owner", "nvarchar", false)]));
                receive(new BatchEvent.Row(0, ["Orders", "dbo"]));
                receive(new BatchEvent.Columns(1,
                    [new ResultColumn("Column_name", "nvarchar", false), new ResultColumn("Type", "nvarchar", false)]));
                receive(new BatchEvent.Row(1, ["OrderId", "int"]));
                receive(new BatchEvent.Row(1, ["Total", "money"]));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow(null, paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.Editor.Text = "SELECT * FROM dbo.Orders;";
            view.Editor.Select("SELECT * FROM ".Length, "dbo.Orders".Length);
            Assert.True(view.Editor.TextArea.Focus());
            Update(window);

            Press(window, Key.F1, RawInputModifiers.Alt, PhysicalKey.F1, null);
            await Task.Run(() => session.Executed);
            await WaitUntilAsync(window, () => !State(tab).IsExecuting);

            Assert.Equal(["sp_help N'dbo.Orders'"], session.Sent);
            Assert.Equal(2, Pane(tab).Grids.Count);
            Assert.Equal(["Name", "Owner"], Pane(tab).Grids[0].Columns);
            Assert.Equal(["Orders|dbo"], Rows(Pane(tab).Grids[0]));
            Assert.Equal(["Column_name", "Type"], Pane(tab).Grids[1].Columns);
            Assert.Equal(["OrderId|int", "Total|money"], Rows(Pane(tab).Grids[1]));
            // The editor text itself is not executed or changed.
            Assert.Equal("SELECT * FROM dbo.Orders;", view.Editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH007_06_Ctrl3AssignedInOptionsRunsInEditorsOpenedAfterwards()
    {
        using var paths = new TemporaryMessageSettings();
        // New Query opens a sibling of the active editor's connection.
        var second = new FakeQuerySession { Spid = 58 };
        var first = new FakeQuerySession { Sibling = second };
        var window = new MainWindow(null, paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(first)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var before = OpenQuery(window, dock);

            // What the Options Query Shortcuts grid commits for Ctrl+3 (DLG-010 §5).
            Assert.True(QueryShortcutCatalog.SetProcedure(paths.Store, "Ctrl+3", "sp_whoisactive"));

            // The editor opened before the change keeps its snapshot: Ctrl+3 stays empty.
            FocusEmptyEditor(window, before);
            Press(window, Key.D3, RawInputModifiers.Control, PhysicalKey.Digit3, "3");
            Assert.Empty(first.Sent);

            var after = OpenQuery(window, dock);
            FocusEmptyEditor(window, after);
            Press(window, Key.D3, RawInputModifiers.Control, PhysicalKey.Digit3, "3");
            Assert.Equal(["sp_whoisactive"], second.Sent);
            Assert.Empty(first.Sent);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH007_04_NumberedDefaultsRunWithoutSelectionAndEmptySlotsDoNothing()
    {
        using var paths = new TemporaryMessageSettings();
        var session = new FakeQuerySession();
        var window = new MainWindow(null, paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            FocusEmptyEditor(window, tab);

            Press(window, Key.D1, RawInputModifiers.Control, PhysicalKey.Digit1, "1");
            Update(window);
            Press(window, Key.D2, RawInputModifiers.Control, PhysicalKey.Digit2, "2");
            Update(window);
            foreach (var (key, physical, symbol) in new[]
                     {
                         (Key.D4, PhysicalKey.Digit4, "4"), (Key.D9, PhysicalKey.Digit9, "9"),
                         (Key.D0, PhysicalKey.Digit0, "0")
                     })
                Press(window, key, RawInputModifiers.Control, physical, symbol);

            Assert.Equal(["sp_who", "sp_lock"], session.Sent);
            Assert.False(window.Commands["QueryShortcut4"].CanExecute(null));
            Assert.False(window.Commands["QueryShortcut0"].CanExecute(null));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task S23_CtrlF1ConfiguredInOptionsRunsInNewEditorsWhileOlderEditorsKeepOpeningHelp()
    {
        using var paths = new TemporaryMessageSettings();
        var second = new FakeQuerySession { Spid = 58 };
        var first = new FakeQuerySession { Sibling = second };
        var window = new MainWindow(null, paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(first)
        };
        var opened = new List<Uri>();
        window.OpenHelpLink = uri =>
        {
            opened.Add(uri);
            return Task.CompletedTask;
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var before = OpenQuery(window, dock);

            // What the Options Query Shortcuts grid commits for Ctrl+F1 (DLG-010 §5).
            Assert.True(QueryShortcutCatalog.SetProcedure(paths.Store, "Ctrl+F1", "sp_helptext"));

            // The editor opened before the change keeps its empty snapshot, so Ctrl+F1 still opens help.
            FocusEmptyEditor(window, before);
            Press(window, Key.F1, RawInputModifiers.Control, PhysicalKey.F1, null);
            Assert.Single(opened);
            Assert.Empty(first.Sent);
            Assert.False(window.Commands["QueryShortcutCtrlF1"].CanExecute(null));

            var after = OpenQuery(window, dock);
            var view = Assert.IsType<QueryDocumentView>(after.Content);
            view.Editor.Text = "EXEC dbo.GetOrders;";
            view.Editor.Select("EXEC ".Length, "dbo.GetOrders".Length);
            Assert.True(view.Editor.TextArea.Focus());
            Update(window);
            Assert.True(window.Commands["QueryShortcutCtrlF1"].CanExecute(null));

            Press(window, Key.F1, RawInputModifiers.Control, PhysicalKey.F1, null);
            await WaitUntilAsync(window, () => !State(after).IsExecuting);
            Assert.Equal(["sp_helptext N'dbo.GetOrders'"], second.Sent);

            view.Editor.Select(0, 0);
            Update(window);
            Press(window, Key.F1, RawInputModifiers.Control, PhysicalKey.F1, null);
            await WaitUntilAsync(window, () => !State(after).IsExecuting);
            Assert.Equal(["sp_helptext N'dbo.GetOrders'", "sp_helptext"], second.Sent);

            // The configured shortcut replaces help in the new editor; the editor text is unchanged.
            Assert.Single(opened);
            Assert.Empty(first.Sent);
            Assert.Equal("EXEC dbo.GetOrders;", view.Editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void S23_UnconfiguredCtrlF1OpensHelpInsideAndOutsideQueryEditors()
    {
        using var paths = new TemporaryMessageSettings();
        var session = new FakeQuerySession();
        var window = new MainWindow(null, paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        var opened = new List<Uri>();
        window.OpenHelpLink = uri =>
        {
            opened.Add(uri);
            return Task.CompletedTask;
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            Assert.Null(dock.ActiveDockable);

            // Outside any query editor.
            window.Focus();
            Update(window);
            Press(window, Key.F1, RawInputModifiers.Control, PhysicalKey.F1, null);
            var help = Assert.Single(opened);
            Assert.EndsWith("/docs/README.md", help.AbsoluteUri, StringComparison.Ordinal);

            // Inside a query editor with Ctrl+F1 left empty (the default).
            var tab = OpenQuery(window, dock);
            FocusEmptyEditor(window, tab);
            Press(window, Key.F1, RawInputModifiers.Control, PhysicalKey.F1, null);
            Assert.Equal([help, help], opened);
            Assert.Empty(session.Sent);
            Assert.Equal(string.Empty, Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text);
        }
        finally { window.Close(); }
    }

    private static void FocusEmptyEditor(MainWindow window, Document tab)
    {
        FindDock(window).ActiveDockable = tab;
        Update(window);
        var view = Assert.IsType<QueryDocumentView>(tab.Content);
        Assert.True(view.Editor.TextArea.Focus());
        Update(window);
    }
}
