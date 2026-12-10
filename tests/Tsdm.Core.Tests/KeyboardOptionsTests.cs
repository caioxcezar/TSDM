using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class KeyboardOptionsTests
{
    [Fact]
    public void DLG010_08_QueryShortcutsDefaultsAndBatchFormatting()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
            var settings = new SettingsStore(paths, _ => { });

            Assert.Equal("sp_help", QueryShortcutCatalog.GetProcedure(settings, QueryShortcutCatalog.Slots.Single(s => s.Shortcut == "Alt+F1")));
            Assert.Equal("sp_who", QueryShortcutCatalog.GetProcedure(settings, QueryShortcutCatalog.Slots.Single(s => s.Shortcut == "Ctrl+1")));
            Assert.Equal("sp_lock", QueryShortcutCatalog.GetProcedure(settings, QueryShortcutCatalog.Slots.Single(s => s.Shortcut == "Ctrl+2")));
            Assert.Equal(string.Empty, QueryShortcutCatalog.GetProcedure(settings, QueryShortcutCatalog.Slots.Single(s => s.Shortcut == "Ctrl+3")));

            // Fixed slots cannot be modified.
            Assert.False(QueryShortcutCatalog.SetProcedure(settings, "Alt+F1", "sp_custom"));
            Assert.Equal("sp_help", QueryShortcutCatalog.GetProcedure(settings, QueryShortcutCatalog.Slots.Single(s => s.Shortcut == "Alt+F1")));

            // Snapshot taken before edit does not see later edits.
            var before = QueryShortcutCatalog.Snapshot(settings);
            Assert.Equal(string.Empty, before["QueryShortcut3"]);

            Assert.True(QueryShortcutCatalog.SetProcedure(settings, "Ctrl+3", "  sp_whoisactive  "));
            Assert.Equal(string.Empty, before["QueryShortcut3"]);

            var after = QueryShortcutCatalog.Snapshot(settings);
            Assert.Equal("sp_whoisactive", after["QueryShortcut3"]);

            // SH-007 §9 batch formatting: quotes schema-qualified procedure arguments while keeping valid T-SQL verbatim.
            Assert.Equal("sp_help N'dbo.Orders'", QueryShortcutCatalog.BuildBatch("sp_help", "dbo.Orders"));
            Assert.Equal("sp_help Orders", QueryShortcutCatalog.BuildBatch("sp_help", "Orders"));
            Assert.Equal("sp_who", QueryShortcutCatalog.BuildBatch("sp_who", null));
            Assert.Equal("sp_who", QueryShortcutCatalog.BuildBatch("sp_who", string.Empty));
            Assert.Equal("sp_who", QueryShortcutCatalog.BuildBatch("sp_who", "   "));
            Assert.Equal("sp_whoisactive @get_plans = 1", QueryShortcutCatalog.BuildBatch("sp_whoisactive", "@get_plans = 1"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("sp_help", "dbo.Orders", "sp_help N'dbo.Orders'")]
    [InlineData("sp_help", "Sales.GetOrders", "sp_help N'Sales.GetOrders'")]
    [InlineData("sp_help", "[dbo].[Orders]", "sp_help N'[dbo].[Orders]'")]
    [InlineData("sp_help", "[Sales].[Order Details]", "sp_help N'[Sales].[Order Details]'")]
    [InlineData("sp_help", "\"dbo\".\"Orders\"", "sp_help N'\"dbo\".\"Orders\"'")]
    [InlineData("sp_help", "[dbo].[O'Brien]", "sp_help N'[dbo].[O''Brien]'")]
    [InlineData("sp_help", "[a.b]", "sp_help N'[a.b]'")]
    [InlineData("sp_help", "\"a.b\"", "sp_help N'\"a.b\"'")]
    [InlineData("sp_help", "tempdb.dbo.Orders", "sp_help N'tempdb.dbo.Orders'")]
    [InlineData("sp_help", "Order", "sp_help N'Order'")]
    [InlineData("sp_help", "  dbo.Orders  ", "sp_help N'dbo.Orders'")]
    [InlineData("sp_help", "'dbo.Orders'", "sp_help 'dbo.Orders'")]
    [InlineData("sp_help", "N'dbo.Orders'", "sp_help N'dbo.Orders'")]
    [InlineData("sp_help", "@objname = 'dbo.Orders'", "sp_help @objname = 'dbo.Orders'")]
    [InlineData("sp_helptext", "dbo.GetOrders", "sp_helptext N'dbo.GetOrders'")]
    [InlineData("EXEC sp_helptext", "[dbo].[GetOrders]", "EXEC sp_helptext N'[dbo].[GetOrders]'")]
    [InlineData("sp_MyProc", "1, [a.b]", "sp_MyProc 1, [a.b]")]
    [InlineData("SELECT TOP 100 * FROM", "dbo.Orders", "SELECT TOP 100 * FROM dbo.Orders")]
    [InlineData("EXEC", "dbo.GetOrders", "EXEC dbo.GetOrders")]
    [InlineData("sp_lock", "55, 56", "sp_lock 55, 56")]
    [InlineData("SELECT * FROM dbo.Orders WHERE Name =", "O'Brien", "SELECT * FROM dbo.Orders WHERE Name = O'Brien")]
    public void SH007_09_BuildBatchQuotesSchemaQualifiedProcedureArgumentsWithoutBreakingRawQueries(
        string configuredText,
        string selectedText,
        string expected)
    {
        Assert.Equal(expected, QueryShortcutCatalog.BuildBatch(configuredText, selectedText));
    }

    [Fact]
    public void SH007_07_AssignReplacesConflictAndPersistsOverridesOnly()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
            var settings = new SettingsStore(paths, _ => { });
            var map = DefaultKeyBindings.CreateMap();

            // At defaults, ComputeOverrides returns null so settings.json stays clean.
            Assert.Null(KeyboardOptions.ComputeOverrides(map));

            // Rebinding ExecuteQuery to F9 in QueryEditor puts F9 first for display.
            Assert.True(map.Assign("ExecuteQuery", KeyChord.Parse("F9"), KeyBindingScopes.QueryEditor));
            Assert.Equal("F9", map.GetDisplayShortcut("ExecuteQuery"));

            // Conflict detection finds ExecuteQuery holding F9 in QueryEditor.
            var conflicts = map.GetConflictingBindings(KeyChord.Parse("F9"), KeyBindingScopes.QueryEditor, "ParseQuery");
            Assert.Single(conflicts, entry => entry.Command == "ExecuteQuery");

            // Assigning F9 to ParseQuery with replaceConflicts removes F9 from ExecuteQuery.
            Assert.True(map.Assign("ParseQuery", KeyChord.Parse("F9"), KeyBindingScopes.QueryEditor, replaceConflicts: true));
            Assert.Equal("F9", map.GetDisplayShortcut("ParseQuery"));
            Assert.Equal("F5", map.GetDisplayShortcut("ExecuteQuery"));

            // Persist and reload into a fresh map.
            KeyboardOptions.SaveToSettings(map, settings);
            Assert.True(KeyboardOptions.HasAnyModification(settings));

            var reloadedSettings = new SettingsStore(paths, _ => { });
            reloadedSettings.Reload();
            var reloadedMap = new KeyBindingMap();
            KeyboardOptions.ApplyFromSettings(reloadedMap, reloadedSettings);
            Assert.Equal("F9", reloadedMap.GetDisplayShortcut("ParseQuery"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void SH007_01_PresenterModeIsNotRebindable()
    {
        var map = DefaultKeyBindings.CreateMap();
        Assert.False(KeyBindingMap.IsRebindable("PresenterMode"));
        Assert.False(map.Assign("PresenterMode", KeyChord.Parse("F11"), KeyBindingScopes.Global));
        Assert.False(map.Remove("PresenterMode", KeyChord.Parse("Ctrl+Shift+F5"), KeyBindingScopes.Global));
        Assert.False(map.Assign("NewQuery", KeyChord.Parse("Ctrl+Shift+F5"), KeyBindingScopes.Global));
        Assert.Equal("Ctrl+Shift+F5", map.GetDisplayShortcut("PresenterMode"));
    }

    [Fact]
    public void SH007_12_ResetKeyBindingsRestoresAllDefaultsAndClearsPersistence()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
            var settings = new SettingsStore(paths, _ => { });
            var map = DefaultKeyBindings.CreateMap();

            Assert.True(map.Remove("ExecuteQuery", KeyChord.Parse("F5"), KeyBindingScopes.QueryEditor));
            Assert.True(map.Assign("ExecuteQuery", KeyChord.Parse("F9"), KeyBindingScopes.QueryEditor));
            KeyboardOptions.SaveToSettings(map, settings);
            Assert.NotNull(settings.Get(SettingsStore.KeyboardBindings));

            KeyboardOptions.ResetKeyBindings(map, settings);
            Assert.Null(settings.Get(SettingsStore.KeyboardBindings));
            Assert.Equal(DefaultKeyBindings.Entries, map.Entries);
            Assert.Equal("F5", map.GetDisplayShortcut("ExecuteQuery"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void CommandListIsSortedAlphabeticallyAndFilterable()
    {
        var commands = KeyboardOptions.GetAllCommandIds();
        Assert.Equal(commands.OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToArray(), commands);
        Assert.Contains("ExecuteQuery", commands);
        Assert.Contains("QueryShortcutSpHelp", commands);

        var filtered = KeyboardOptions.FilterCommands(commands, "execute");
        Assert.Contains("ExecuteQuery", filtered);
        Assert.All(filtered, name => Assert.Contains("execute", name, StringComparison.OrdinalIgnoreCase));
    }
}
