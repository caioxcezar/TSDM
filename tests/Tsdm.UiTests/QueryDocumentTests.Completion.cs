using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    [AvaloniaFact]
    public async Task QE004_01_TypingSelectFromDboDot_OpensCompletionListWithTablesAndViews()
    {
        var (window, view, doc) = await OpenConnectedCompletionEditorAsync();
        try
        {
            TypeText(window, "SELECT * FROM dbo.");

            Assert.True(view.Editor.CompletionPopup.IsOpen);
            Assert.Equal(
                ["ActiveCustomers", "Customers", "Order Details", "Orders"],
                view.Editor.CompletionPopup.Items.Select(i => i.Label).ToArray());
            Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(view.Editor.CompletionPopup.ListBox)));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QE004_02_TypingAliasDot_ShowsItsTableColumns(bool dark)
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            const string from = "SELECT * FROM dbo.Customers c\nWHERE ";
            view.Editor.Text = from;
            view.Editor.CaretOffset = from.Length;
            Update(window);

            TypeText(window, "c.");
            Update(window);

            Assert.Equal(from + "c.", view.Editor.Text);
            Assert.True(view.Editor.CompletionPopup.IsOpen);
            Assert.Equal(["CustomerId", "Name"], view.Editor.CompletionPopup.Items.Select(i => i.Label).ToArray());

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_Q31_DIR") is { Length: > 0 } directory)
            {
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                Directory.CreateDirectory(directory);
                var theme = dark ? "dark" : "light";
                bitmap.Save(Path.Combine(directory, $"Q-31-{theme}.png"), new PngBitmapEncoderOptions());
            }

            TypeText(window, "Na");
            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, "\t");
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(from + "c.Name", view.Editor.Text);
            Assert.False(view.Editor.CompletionPopup.IsOpen);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(Key.Space, RawInputModifiers.Control, PhysicalKey.Space)]
    [InlineData(Key.Right, RawInputModifiers.Alt, PhysicalKey.ArrowRight)]
    public async Task QE004_04_CompleteWordShortcutInsertsUniquePrefixWithoutList(
        Key key, RawInputModifiers modifiers, PhysicalKey physicalKey)
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            view.Editor.Text = "SELECT * FROM dbo.Cust";
            view.Editor.CaretOffset = view.Editor.Text.Length;
            Assert.False(view.Editor.CompletionPopup.IsOpen);

            window.KeyPress(key, modifiers, physicalKey, key == Key.Space ? " " : null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("SELECT * FROM dbo.Customers", view.Editor.Text);
            Assert.Equal(view.Editor.Text.Length, view.Editor.CaretOffset);
            Assert.False(view.Editor.CompletionPopup.IsOpen);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(Key.Space, RawInputModifiers.Control, PhysicalKey.Space, "SELECT c.N|ame FROM dbo.Customers c", "SELECT c.Name FROM dbo.Customers c", "SELECT c.Name")]
    [InlineData(Key.Right, RawInputModifiers.Alt, PhysicalKey.ArrowRight, "SELECT c.N|ame FROM dbo.Customers c", "SELECT c.Name FROM dbo.Customers c", "SELECT c.Name")]
    [InlineData(Key.Space, RawInputModifiers.Control, PhysicalKey.Space, "SELECT c.\"Na|me\" FROM dbo.Customers AS c", "SELECT c.Name FROM dbo.Customers AS c", "SELECT c.Name")]
    [InlineData(Key.Right, RawInputModifiers.Alt, PhysicalKey.ArrowRight, "SELECT c.\"Na|me\" FROM dbo.Customers AS c", "SELECT c.Name FROM dbo.Customers AS c", "SELECT c.Name")]
    [InlineData(Key.Space, RawInputModifiers.Control, PhysicalKey.Space, "SELECT * FROM dbo.Cust|omers", "SELECT * FROM dbo.Customers", "SELECT * FROM dbo.Customers")]
    [InlineData(Key.Right, RawInputModifiers.Alt, PhysicalKey.ArrowRight, "SELECT * FROM dbo.Cust|omers", "SELECT * FROM dbo.Customers", "SELECT * FROM dbo.Customers")]
    public async Task QE004_04_CompleteWordShortcutMidIdentifierReplacesFullIdentifierWithoutDuplicatingSuffix(
        Key key, RawInputModifiers modifiers, PhysicalKey physicalKey, string markedSql, string expectedSql, string expectedCaretPrefix)
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            var offset = markedSql.IndexOf('|', StringComparison.Ordinal);
            view.Editor.Text = markedSql.Remove(offset, 1);
            view.Editor.CaretOffset = offset;
            Assert.False(view.Editor.CompletionPopup.IsOpen);

            window.KeyPress(key, modifiers, physicalKey, key == Key.Space ? " " : null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(expectedSql, view.Editor.Text);
            Assert.Equal(expectedCaretPrefix.Length, view.Editor.CaretOffset);
            Assert.False(view.Editor.CompletionPopup.IsOpen);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_04_CompleteWordMenuShowsListForAmbiguousPrefix()
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            const string sql = "SELECT * FROM dbo.Order";
            view.Editor.Text = sql;
            view.Editor.CaretOffset = sql.Length;
            var menu = Assert.Single(window.GetLogicalDescendants().OfType<MenuItem>(), item => item.Name == "CompleteWord");

            Assert.True(menu.Command!.CanExecute(null));
            menu.Command.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(sql, view.Editor.Text);
            Assert.True(view.Editor.CompletionPopup.IsOpen);
            Assert.Equal(["Order Details", "Orders"], view.Editor.CompletionPopup.Items.Select(i => i.Label).ToArray());
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_03_TabInsertsHighlightedItem_AndEscClosesWithoutInserting()
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            // Typing "SELECT * FROM dbo.Cu" highlights Customers; Tab inserts it and closes popup.
            TypeText(window, "SELECT * FROM dbo.Cu");
            Assert.True(view.Editor.CompletionPopup.IsOpen);
            Assert.Equal("Customers", view.Editor.CompletionPopup.SelectedItem?.Label);

            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, "\t");
            Dispatcher.UIThread.RunJobs();

            Assert.False(view.Editor.CompletionPopup.IsOpen);
            Assert.Equal("SELECT * FROM dbo.Customers", view.Editor.Text);

            // Opening again and pressing Esc closes without inserting.
            TypeText(window, ";\nSELECT * FROM dbo.Or");
            Assert.True(view.Editor.CompletionPopup.IsOpen);

            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();

            Assert.False(view.Editor.CompletionPopup.IsOpen);
            Assert.Equal("SELECT * FROM dbo.Customers;\nSELECT * FROM dbo.Or", view.Editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_14_AcceptingNameWithSpace_InsertsBracketQuotedIdentifier()
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            TypeText(window, "SELECT * FROM dbo.Order");
            Assert.True(view.Editor.CompletionPopup.IsOpen);
            Assert.Equal("Order Details", view.Editor.CompletionPopup.SelectedItem?.Label);

            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, "\t");
            Dispatcher.UIThread.RunJobs();

            Assert.False(view.Editor.CompletionPopup.IsOpen);
            Assert.Equal("SELECT * FROM dbo.[Order Details]", view.Editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_EnterAndCommitCharacters_InsertSelectedItem()
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            TypeText(window, "SELECT * FROM dbo.Cu");
            Assert.True(view.Editor.CompletionPopup.IsOpen);

            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(view.Editor.CompletionPopup.IsOpen);
            Assert.Equal("SELECT * FROM dbo.Customers", view.Editor.Text);

            // Semicolon commits the highlighted item and inserts the semicolon.
            view.Editor.Text = string.Empty;
            view.Editor.CaretOffset = 0;
            TypeText(window, "SELECT * FROM dbo.Ac;");
            Assert.False(view.Editor.CompletionPopup.IsOpen);
            Assert.Equal("SELECT * FROM dbo.ActiveCustomers;", view.Editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_NavigationKeys_MoveSelectionAndCtrlMakesPopupTranslucent()
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            TypeText(window, "SELECT * FROM dbo.");
            Assert.True(view.Editor.CompletionPopup.IsOpen);
            Assert.Equal(0, view.Editor.CompletionPopup.SelectedIndex);

            window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, view.Editor.CompletionPopup.SelectedIndex);
            Assert.Equal("Customers", view.Editor.CompletionPopup.SelectedItem?.Label);

            window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, view.Editor.CompletionPopup.SelectedIndex);

            // Holding Ctrl makes the popup translucent (QE-004 §7.6 †).
            window.KeyPress(Key.LeftCtrl, RawInputModifiers.Control, PhysicalKey.ControlLeft, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(view.Editor.CompletionPolicy.CtrlHeldOpacity, view.Editor.CompletionPopup.ContainerOpacity);

            window.KeyRelease(Key.LeftCtrl, RawInputModifiers.None, PhysicalKey.ControlLeft, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1.0, view.Editor.CompletionPopup.ContainerOpacity);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_ListMembersCommand_OpensCompletionList()
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            view.Editor.Text = "SELECT * FROM dbo.";
            view.Editor.CaretOffset = view.Editor.Text.Length;
            view.Editor.TextArea.Focus();
            Dispatcher.UIThread.RunJobs();

            Assert.False(view.Editor.CompletionPopup.IsOpen);
            Assert.True(window.Commands["ListMembers"].CanExecute(null));
            window.Commands["ListMembers"].Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.True(view.Editor.CompletionPopup.IsOpen);
            Assert.Contains(view.Editor.CompletionPopup.Items, i => i.Label == "Customers");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE004_DisconnectedEditor_DoesNotOpenCompletionList()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.Editor.TextArea.Focus();
            Dispatcher.UIThread.RunJobs();

            TypeText(window, "SELECT * FROM dbo.");
            Assert.False(view.Editor.CompletionPopup.IsOpen);
            Assert.False(window.Commands["ListMembers"].CanExecute(null));
            Assert.False(window.Commands["CompleteWord"].CanExecute(null));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_CompletionListRendersInLightAndDarkThemes()
    {
        var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_Q30_DIR");
        foreach (var (variant, suffix) in new[] { (Avalonia.Styling.ThemeVariant.Light, "light"), (Avalonia.Styling.ThemeVariant.Dark, "dark") })
        {
            var (window, view, _) = await OpenConnectedCompletionEditorAsync();
            try
            {
                window.RequestedThemeVariant = variant;
                Update(window);

                TypeText(window, "SELECT * FROM dbo.");
                Assert.True(view.Editor.CompletionPopup.IsOpen);
                window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
                Update(window);

                if (!string.IsNullOrWhiteSpace(captureDir))
                {
                    using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                    bitmap.Render(window);
                    Directory.CreateDirectory(captureDir);
                    bitmap.Save(Path.Combine(captureDir, $"Q-30-{suffix}.png"), new PngBitmapEncoderOptions());
                }
            }
            finally { window.Close(); }
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QE004_UseListsDatabasesAndSelectListOffersFromColumns(bool dark)
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            var theme = dark ? "dark" : "light";
            Update(window);

            TypeText(window, "USE S");
            Update(window);

            Assert.Equal("USE S", view.Editor.Text);
            Assert.True(view.Editor.CompletionPopup.IsOpen);
            Assert.Equal(["Sales", "master"], view.Editor.CompletionPopup.Items.Select(i => i.Label).ToArray());
            CaptureCompletion(window, $"Q-30-use-{theme}.png");
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();

            const string prefix = "USE Sales;\nSELECT ";
            view.Editor.Text = prefix + " FROM dbo.Customers";
            view.Editor.CaretOffset = prefix.Length;
            Update(window);
            TypeText(window, "N");
            Update(window);

            Assert.True(view.Editor.CompletionPopup.IsOpen);
            var first = view.Editor.CompletionPopup.Items[0];
            Assert.Equal(("Name", SqlCompletionItemKind.Column), (first.Label, first.Kind));
            CaptureCompletion(window, $"Q-30-columns-{theme}.png");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_543_TypingSelectInParenthesizedJoinAndExactAliasDot_CommitsExpectedText()
    {
        var (window, view, _) = await OpenConnectedCompletionEditorAsync();
        try
        {
            const string joinPrefix = "SELECT *\nFROM TBpalete_usado palt (NOLOCK)\nINNER JOIN (\n    ";
            view.Editor.Text = joinPrefix;
            view.Editor.CaretOffset = joinPrefix.Length;
            Update(window);

            TypeText(window, "sele");
            Update(window);

            Assert.True(view.Editor.CompletionPopup.IsOpen);
            Assert.Equal("SELECT", view.Editor.CompletionPopup.SelectedItem?.Label);

            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, "\t");
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(joinPrefix + "SELECT", view.Editor.Text);
            Assert.False(view.Editor.CompletionPopup.IsOpen);

            // Exact alias + '.' keeps the alias rather than replacing it with a prefix-matching column or function.
            const string aliasPrefix = "SELECT *\nFROM dbo.Customers c\nINNER JOIN (SELECT 1 AS Id) sub ON ";
            view.Editor.Text = aliasPrefix;
            view.Editor.CaretOffset = aliasPrefix.Length;
            Update(window);

            TypeText(window, "c");
            Update(window);
            Assert.True(view.Editor.CompletionPopup.IsOpen);
            Assert.Equal("c", view.Editor.CompletionPopup.SelectedItem?.Label);

            TypeText(window, ".");
            Update(window);
            Assert.Equal(aliasPrefix + "c.", view.Editor.Text);
            Assert.True(view.Editor.CompletionPopup.IsOpen);
            Assert.Equal(["CustomerId", "Name"], view.Editor.CompletionPopup.Items.Select(i => i.Label).ToArray());

            TypeText(window, "CustomerId = sub");
            Update(window);
            Assert.True(view.Editor.CompletionPopup.IsOpen);
            Assert.Equal("sub", view.Editor.CompletionPopup.SelectedItem?.Label);

            TypeText(window, ".");
            Update(window);
            Assert.Equal(aliasPrefix + "c.CustomerId = sub.", view.Editor.Text);
        }
        finally { window.Close(); }
    }

    private static void CaptureCompletion(MainWindow window, string fileName)
    {
        if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_Q30_CONTEXTS_DIR") is not { Length: > 0 } directory)
            return;
        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
        bitmap.Render(window);
        Directory.CreateDirectory(directory);
        bitmap.Save(Path.Combine(directory, fileName), new PngBitmapEncoderOptions());
    }

    private async Task<(MainWindow Window, QueryDocumentView View, QueryDocument Doc)> OpenConnectedCompletionEditorAsync()
    {
        var metadataSource = new FakeIntelliSenseMetadataSource
        {
            OnLoadDatabaseAsync = (db, _, _) => Task.FromResult(BuildRichCompletionDatabaseMetadata(db))
        };
        var session = new FakeQuerySession
        {
            Database = "Sales",
            MetadataSource = metadataSource
        };

        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        var dock = FindDock(window);
        var tab = OpenQuery(window, dock);
        var doc = State(tab);
        var view = Assert.IsType<QueryDocumentView>(tab.Content);

        var cache = doc.MetadataCache;
        Assert.NotNull(cache);
        await cache.WaitForIdleAsync(TestContext.Current.CancellationToken);
        view.Editor.TextArea.Focus();
        Dispatcher.UIThread.RunJobs();
        Update(window);

        return (window, view, doc);
    }

    private static void TypeText(MainWindow window, string text)
    {
        foreach (var ch in text)
        {
            window.KeyTextInput(ch.ToString());
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static IntelliSenseDatabaseMetadata BuildRichCompletionDatabaseMetadata(string db) =>
        new(
            db,
            [new IntelliSenseSchema(1, "dbo"), new IntelliSenseSchema(2, "billing")],
            [
                new IntelliSenseObject(10, 1, "dbo", "Customers", IntelliSenseObjectKind.UserTable),
                new IntelliSenseObject(11, 1, "dbo", "Orders", IntelliSenseObjectKind.UserTable),
                new IntelliSenseObject(12, 1, "dbo", "Order Details", IntelliSenseObjectKind.UserTable),
                new IntelliSenseObject(13, 1, "dbo", "ActiveCustomers", IntelliSenseObjectKind.View),
                new IntelliSenseObject(14, 1, "dbo", "uspGetOrders", IntelliSenseObjectKind.StoredProcedure),
                new IntelliSenseObject(15, 1, "dbo", "uspGetBillOfMaterials", IntelliSenseObjectKind.StoredProcedure),
                new IntelliSenseObject(20, 2, "billing", "Invoices", IntelliSenseObjectKind.UserTable)
            ],
            new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>>(
                new Dictionary<int, IReadOnlyList<IntelliSenseColumn>>
                {
                    [10] =
                    [
                        new IntelliSenseColumn(10, 1, "CustomerId", 56, "int", 4, 10, 0, false),
                        new IntelliSenseColumn(10, 2, "Name", 231, "nvarchar", 100, 0, 0, false)
                    ]
                }),
            new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>>(
                new Dictionary<int, IReadOnlyList<IntelliSenseParameter>>
                {
                    [15] =
                    [
                        new IntelliSenseParameter(15, 1, "@StartProductID", 56, "int", 4, 10, 0, false),
                        new IntelliSenseParameter(15, 2, "@CheckDate", 61, "datetime", 8, 23, 3, false)
                    ]
                }),
            []);
}
