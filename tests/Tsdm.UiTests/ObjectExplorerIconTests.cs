using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class ObjectExplorerIconTests
{
    [AvaloniaFact]
    public void OE003_EverySpecifiedKeyResolvesToBundledVectorArtwork()
    {
        using var reader = new StreamReader(typeof(ObjectExplorerIconTests).Assembly.GetManifestResourceStream("OE-003.md")!);
        var specified = Regex.Matches(reader.ReadToEnd(), @"^\| `([a-z.]+)` \|", RegexOptions.Multiline)
            .Select(match => match.Groups[1].Value).Append("object").Order();
        var kinds = Enum.GetValues<ObjectExplorerNodeKind>();
        Assert.Equal(specified, kinds.Select(ObjectExplorerIcons.KeyFor).Distinct().Order());

        foreach (var kind in kinds)
        {
            var uri = ObjectExplorerIconAssets.For(kind);
            using var stream = AssetLoader.Open(uri);
            var svg = XElement.Load(stream);
            Assert.Equal("0 0 16 16", (string?)svg.Attribute("viewBox"));
            Assert.Contains(svg.Descendants(), shape => shape.Name.LocalName is "path" or "rect" or "circle");
            Assert.NotNull(ObjectExplorerIconAssets.ImageFor(kind));
        }
    }

    [Theory]
    [InlineData(ObjectExplorerNodeKind.Folder, "folder")]
    [InlineData(ObjectExplorerNodeKind.FileTable, "table")]
    [InlineData(ObjectExplorerNodeKind.ReturnValue, "parameter.output")]
    [InlineData(ObjectExplorerNodeKind.PartitionScheme, "partition")]
    [InlineData(ObjectExplorerNodeKind.PartitionFunction, "partition")]
    [InlineData(ObjectExplorerNodeKind.AgentJob, "agent")]
    [InlineData((ObjectExplorerNodeKind)(-1), "object")]
    public void OE003_SharedNodeConceptsResolveToStableKeys(ObjectExplorerNodeKind kind, string expected) =>
        Assert.Equal(expected, ObjectExplorerIcons.KeyFor(kind));

    [AvaloniaFact]
    public void OE003_UnknownIconKeyFallsBackToObjectImage()
    {
        Assert.Equal(ObjectExplorerIconAssets.ForKey("object"), ObjectExplorerIconAssets.ForKey("not.a.real.icon"));
        Assert.Same(ObjectExplorerIconAssets.ImageForKey("object"), ObjectExplorerIconAssets.ImageForKey("not.a.real.icon"));
    }

    [AvaloniaFact]
    public void OE003_IconImageDoesNotWarnBeforeKeyIsSetAndResolvesDarkThemeOnAttach()
    {
        var messages = new List<string>();
        using var listener = new RecordingTraceListener(messages);
        Trace.Listeners.Add(listener);
        try
        {
            var icon = new ObjectExplorerIconImage { IconKey = "folder" };
            Assert.Empty(messages);
            Assert.Same(ObjectExplorerIconAssets.ImageForKey("folder", ThemeVariant.Light), icon.Source);

            var window = new Window
            {
                Width = 100,
                Height = 100,
                RequestedThemeVariant = ThemeVariant.Dark,
                Content = icon
            };
            window.Show();
            try
            {
                FlushLayout(window);
                Assert.Empty(messages);
                Assert.Same(ObjectExplorerIconAssets.ImageForKey("folder", ThemeVariant.Dark), icon.Source);
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            Trace.Listeners.Remove(listener);
        }
    }

    [AvaloniaFact]
    public async Task OE003_3_4_5_7_TreeViewRendersStateBadgeIconsAndUpdatesFilteredFolderLive()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            FlushLayout(window);
            var model = window.Explorer;
            var tree = Assert.Single(window.GetVisualDescendants().OfType<TreeView>(), t => t.Name == "ObjectExplorerTree");

            var (root, _) = model.ConnectServer(new IconBadgeCatalogConnection(new ServerFacts("srv01", "16.0.4135", "sa")));
            var databasesFolder = root.Children[0];
            var securityFolder = root.Children[1];

            await model.ExpandNodeAsync(databasesFolder);
            var offlineDb = Assert.Single(databasesFolder.Children, node => node.DatabaseName == "Legacy");
            var readOnlyDb = Assert.Single(databasesFolder.Children, node => node.DatabaseName == "Archive");
            var salesDb = Assert.Single(databasesFolder.Children, node => node.DatabaseName == "Sales");

            await model.ExpandNodeAsync(salesDb);
            var tablesFolder = Assert.Single(salesDb.Children, node => node.FolderKind == ObjectExplorerFolderKind.Tables);
            await model.ExpandNodeAsync(tablesFolder);
            var ordersTable = Assert.Single(tablesFolder.Children, node => node.ObjectName == "Orders");
            await model.ExpandNodeAsync(ordersTable);
            var columnsFolder = Assert.Single(ordersTable.Children, node => node.FolderKind == ObjectExplorerFolderKind.Columns);
            await model.ExpandNodeAsync(columnsFolder);

            var pkColumn = columnsFolder.Children[0];
            var plainColumn = columnsFolder.Children[1];

            await model.ExpandNodeAsync(securityFolder);
            var loginsFolder = Assert.Single(securityFolder.Children, node => node.FolderKind == ObjectExplorerFolderKind.Logins);
            await model.ExpandNodeAsync(loginsFolder);
            var disabledLogin = Assert.Single(loginsFolder.Children, node => node.Text == "disabled_app");
            var enabledLogin = Assert.Single(loginsFolder.Children, node => node.Text == "active_app");

            FlushLayout(window);

            // OE-003 #3: Offline database shows offline badge; read-only database shows padlock badge.
            Assert.Same(ObjectExplorerIconAssets.ImageForKey("database.offline"), FindNodeIcon(tree, offlineDb).Source);
            Assert.Same(ObjectExplorerIconAssets.ImageForKey("database.readonly"), FindNodeIcon(tree, readOnlyDb).Source);
            Assert.Same(ObjectExplorerIconAssets.ImageForKey("database"), FindNodeIcon(tree, salesDb).Source);

            // OE-003 #4: Primary key column shows key icon; plain column shows column icon.
            Assert.Same(ObjectExplorerIconAssets.ImageForKey("column.pk"), FindNodeIcon(tree, pkColumn).Source);
            Assert.Same(ObjectExplorerIconAssets.ImageForKey("column"), FindNodeIcon(tree, plainColumn).Source);

            // OE-003 #5: Disabled login shows down-arrow badge.
            Assert.Same(ObjectExplorerIconAssets.ImageForKey("login.disabled"), FindNodeIcon(tree, disabledLogin).Source);
            Assert.Same(ObjectExplorerIconAssets.ImageForKey("login"), FindNodeIcon(tree, enabledLogin).Source);

            // OE-003 #7: Filtered folder shows funnel badge and reverts when cleared.
            var tablesIcon = FindNodeIcon(tree, tablesFolder);
            Assert.Same(ObjectExplorerIconAssets.ImageForKey("folder"), tablesIcon.Source);

            tablesFolder.IsFiltered = true;
            FlushLayout(window);
            Assert.Same(ObjectExplorerIconAssets.ImageForKey("folder.filtered"), tablesIcon.Source);

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_O12_SCREENSHOTS") is { Length: > 0 } outputDir)
            {
                Directory.CreateDirectory(outputDir);
                var captureSize = new PixelSize(1024, 820);
                window.Width = 1024;
                window.Height = 820;
                foreach (var (variant, fileName) in new[]
                {
                    (ThemeVariant.Light, "O-12-light.png"),
                    (ThemeVariant.Dark, "O-12-dark.png")
                })
                {
                    window.RequestedThemeVariant = variant;
                    FlushLayout(window);
                    using var bitmap = new RenderTargetBitmap(captureSize, new Vector(96, 96));
                    bitmap.Render(window);
                    bitmap.Save(Path.Combine(outputDir, fileName), new PngBitmapEncoderOptions());
                }

                window.RequestedThemeVariant = ThemeVariant.Light;
            }

            tablesFolder.IsFiltered = false;
            FlushLayout(window);
            Assert.Same(ObjectExplorerIconAssets.ImageForKey("folder"), tablesIcon.Source);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE003_6_TreeIconsFollowThemeAndRenderAt100_150_200PercentScaling()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            FlushLayout(window);
            var model = window.Explorer;
            var view = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>());

            var (root, _) = model.ConnectServer(new IconBadgeCatalogConnection(new ServerFacts("srv01", "16.0.4135", "sa")));
            var databasesFolder = root.Children[0];
            databasesFolder.IsFiltered = true;
            await model.ExpandNodeAsync(databasesFolder);
            FlushLayout(window);
            var tree = Assert.Single(window.GetVisualDescendants().OfType<TreeView>(), t => t.Name == "ObjectExplorerTree");
            var offlineDb = Assert.Single(databasesFolder.Children, node => node.DatabaseName == "Legacy");
            Assert.NotSame(
                ObjectExplorerIconAssets.ImageForKey("database.offline", ThemeVariant.Light),
                ObjectExplorerIconAssets.ImageForKey("database.offline", ThemeVariant.Dark));

            // A custom theme built on the dark base uses the dark artwork.
            var customDark = new ThemeVariant("IconTestNight", ThemeVariant.Dark);
            foreach (var (variant, artwork) in new[]
            {
                (ThemeVariant.Light, ThemeVariant.Light),
                (ThemeVariant.Dark, ThemeVariant.Dark),
                (customDark, ThemeVariant.Dark),
                (ThemeVariant.Light, ThemeVariant.Light)
            })
            {
                window.RequestedThemeVariant = variant;
                FlushLayout(window);
                Assert.Same(ObjectExplorerIconAssets.ImageForKey("folder.filtered", artwork), FindNodeIcon(tree, databasesFolder).Source);
                Assert.Same(ObjectExplorerIconAssets.ImageForKey("database.offline", artwork), FindNodeIcon(tree, offlineDb).Source);

                foreach (var dpi in new[] { 96d, 144d, 192d })
                {
                    var scale = dpi / 96d;
                    var size = new PixelSize((int)(320 * scale), (int)(400 * scale));
                    using var bitmap = new RenderTargetBitmap(size, new Vector(dpi, dpi));
                    bitmap.Render(view);
                    Assert.Equal(size, bitmap.PixelSize);
                }
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static Image FindNodeIcon(TreeView tree, ObjectExplorerNode node)
    {
        var item = Assert.Single(
            tree.GetVisualDescendants().OfType<TreeViewItem>(),
            container => ReferenceEquals(container.DataContext, node));
        return Assert.Single(
            item.GetVisualDescendants().OfType<Image>(),
            image => image.Name == "ObjectExplorerNodeIcon" && ReferenceEquals(image.DataContext, node));
    }

    private static void FlushLayout(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class RecordingTraceListener(List<string> messages) : TraceListener
    {
        public override void Write(string? message)
        {
            if (message is not null)
                messages.Add(message);
        }

        public override void WriteLine(string? message)
        {
            if (message is not null)
                messages.Add(message);
        }
    }

    private sealed class IconBadgeCatalogConnection(ServerFacts facts) : IObjectExplorerConnection
    {
        private static readonly DatabaseCatalogEntry[] Databases =
        [
            new("master", 1, "ONLINE", false, "MULTI_USER"),
            new("Legacy", 5, "OFFLINE", false, "MULTI_USER"),
            new("Archive", 6, "ONLINE", true, "MULTI_USER"),
            new("Sales", 7, "ONLINE", false, "MULTI_USER")
        ];

        private static readonly TableCatalogEntry[] Tables =
        [
            new("dbo", "Orders", 101, IsMsShipped: false)
        ];

        private static readonly ColumnCatalogEntry[] Columns =
        [
            new("OrderId", 1, "int", null, 4, 10, 0, false, false, IsPrimaryKey: true, IsForeignKey: false, IsComputed: false),
            new("Notes", 2, "nvarchar", null, 200, 0, 0, false, true, IsPrimaryKey: false, IsForeignKey: false, IsComputed: false)
        ];

        private static readonly ServerLoginCatalogEntry[] Logins =
        [
            new("active_app", 10, "S", IsDisabled: false),
            new("disabled_app", 11, "S", IsDisabled: true)
        ];

        public ConnectionProfile Profile { get; } = new(facts.Server, facts.Login);
        public ServerFacts Facts { get; } = facts;

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<ObjectExplorerNodeDescriptor> children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Databases => ObjectExplorerDatabases.CreateDatabasesFolderChildren(Databases),
                ObjectExplorerFolderKind.Database when !string.IsNullOrEmpty(node.DatabaseName) =>
                    ObjectExplorerDatabases.CreateDatabaseChildFolders(node.DatabaseName),
                ObjectExplorerFolderKind.Tables when !string.IsNullOrEmpty(node.DatabaseName) =>
                    ObjectExplorerTablesAndViews.CreateTablesFolderChildren(node.DatabaseName, Tables),
                ObjectExplorerFolderKind.Table when !string.IsNullOrEmpty(node.DatabaseName) =>
                    ObjectExplorerTablesAndViews.CreateTableChildFolders(node.DatabaseName, node.SchemaName, node.ObjectName, node.ObjectId),
                ObjectExplorerFolderKind.Columns =>
                    ObjectExplorerTableChildren.CreateColumns(Columns).ToArray(),
                ObjectExplorerFolderKind.Security =>
                    ObjectExplorerServerSecurity.CreateSecurityChildFolders(),
                ObjectExplorerFolderKind.Logins =>
                    ObjectExplorerServerSecurity.CreateLoginNodes(Logins),
                _ => []
            };

            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
