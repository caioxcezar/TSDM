using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-003 Template Browser library and recent list (issue #140).</summary>
public sealed class TemplateLibraryTests : IDisposable
{
    private static readonly string[] ShippedFolders =
    [
        "Aggregate", "Assembly", "Audit", "Azure SQL Database", "Backup", "Certificate", "Change Data Capture",
        "Change Tracking", "Credential", "Database", "Database Role", "Database Trigger", "Default", "Endpoint",
        "Event Notification", "Extended Property", "External Data Source", "External File Format", "Full-text",
        "Function", "Index", "Linked Server", "Login", "Partition Function", "Partition Scheme", "Recursive Queries",
        "Resource Governor", "Restore", "Rule", "Security Policy", "Server Role", "Server Trigger", "Service Broker",
        "Statistics", "Stored Procedure", "Synonym", "Table", "Trigger", "User", "User-defined Data Type",
        "User-defined Table Type", "User-defined Type", "View", "XML Schema Collections"
    ];

    private readonly string _root = Directory.CreateTempSubdirectory("tsdm-templates-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void P2003_UserRoot_IsTemplatesSqlBelowDataDirectory() =>
        Assert.Equal(Path.Combine("/home/u/.local/share/tsdm", "templates", "sql"),
            TemplateLibrary.UserRootFor("/home/u/.local/share/tsdm"));

    [Fact]
    public void P2003_Shipped_HasTheSpecifiedFoldersAlphabeticallyEachWithTemplates()
    {
        var library = new TemplateLibrary(_root);
        var folders = library.GetChildren("");
        Assert.All(folders, item => Assert.Equal(TemplateItemKind.Folder, item.Kind));
        Assert.Equal(ShippedFolders, folders.Select(item => item.Name));
        Assert.All(folders, folder => Assert.NotEmpty(library.GetChildren(folder.Path)));
        Assert.Contains(library.GetChildren("Database"), item => item.Name == "Create Database");
        Assert.Contains(library.GetChildren("Database"), item => item.Name == "Attach Database");
    }

    [Fact]
    public void P2003_ShippedTemplates_HaveWellFormedParametersAndNoReferenceBranding()
    {
        foreach (var (path, text) in TemplateLibrary.ShippedTemplates)
        {
            Assert.EndsWith(".sql", path, StringComparison.Ordinal);
            var parameters = TemplateParameters.Find(text);
            Assert.NotEmpty(parameters);
            Assert.All(parameters, parameter => Assert.DoesNotContain(' ', parameter.Name));
            Assert.DoesNotContain("SSMS", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Management Studio", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void P2003_06_ReadText_NeverWritesTheUserFolder()
    {
        var library = new TemplateLibrary(_root);
        Assert.Contains("CREATE DATABASE", library.ReadText("Database/Create Database.sql"), StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
    }

    [Fact]
    public void P2003_04_PrepareForEdit_CopiesShippedOnceAndUserCopyWins()
    {
        var library = new TemplateLibrary(_root);
        var file = library.PrepareForEdit("Database/Create Database.sql");
        Assert.Equal(Path.Combine(_root, "Database", "Create Database.sql"), file);
        Assert.Equal(TemplateLibrary.ShippedTemplates["Database/Create Database.sql"], File.ReadAllText(file));

        File.WriteAllText(file, "-- changed");
        Assert.Equal(file, library.PrepareForEdit("Database/Create Database.sql"));
        Assert.Equal("-- changed", new TemplateLibrary(_root).ReadText("Database/Create Database.sql"));
        var item = Assert.Single(library.GetChildren("Database"), i => i.Name == "Create Database");
        Assert.True(item.IsShipped);
        Assert.True(item.HasUserCopy);
        Assert.True(item.IsReadOnly);
    }

    [Fact]
    public void P2003_05_NewFolderAndTemplate_PersistForANewLibrary()
    {
        var library = new TemplateLibrary(_root);
        var folder = library.CreateFolder("", library.UniqueName("", "New Folder", TemplateItemKind.Folder));
        var template = library.CreateTemplate(folder, "Mine");
        Assert.Equal("New Folder", folder);
        Assert.Equal("New Folder/Mine.sql", template);

        var reopened = new TemplateLibrary(_root);
        var item = Assert.Single(reopened.GetChildren(""), i => i.Path == folder);
        Assert.False(item.IsReadOnly);
        var child = Assert.Single(reopened.GetChildren(folder));
        Assert.Equal(new TemplateItem(template, TemplateItemKind.Template, false, true), child);
        Assert.Equal(string.Empty, reopened.ReadText(template));
        Assert.Equal("New Folder (2)", reopened.UniqueName("", "New Folder", TemplateItemKind.Folder));
    }

    [Fact]
    public void P2003_UserFolderInsideShippedFolder_MergesAndSortsFoldersFirst()
    {
        var library = new TemplateLibrary(_root);
        library.CreateTemplate("Database", "A First");
        library.CreateFolder("Database", "Zeta");
        var children = library.GetChildren("Database");
        Assert.Equal("Zeta", children[0].Name);
        Assert.Equal("A First", children[1].Name);
        Assert.Equal(1, library.GetChildren("").Count(item => item.Name == "Database"));
    }

    [Fact]
    public void P2003_RenameDeletePaste_WorkOnUserItemsAndRefuseShippedOnes()
    {
        var library = new TemplateLibrary(_root);
        var template = library.CreateTemplate("", "Draft");
        Assert.Equal("Final.sql", library.Rename(template, "Final"));
        Assert.Equal(TemplateNameError.Exists, library.ValidateName("", "Final", TemplateItemKind.Template));
        Assert.Equal(TemplateNameError.Invalid, library.ValidateName("", "a/b", TemplateItemKind.Template));
        Assert.Equal(TemplateNameError.Empty, library.ValidateName("", "  ", TemplateItemKind.Folder));
        Assert.Null(library.ValidateName("", "Final", TemplateItemKind.Template, renaming: "Final.sql"));

        var copied = library.Paste("Database/Create Database.sql", "", move: false);
        Assert.Equal("Create Database.sql", copied);
        Assert.Equal(library.ReadText("Database/Create Database.sql"), library.ReadText(copied));
        var folder = library.CreateFolder("", "Mine");
        Assert.Equal("Mine/Final.sql", library.Paste("Final.sql", folder, move: true));
        Assert.Null(library.Find("Final.sql"));
        Assert.Throws<InvalidOperationException>(() => library.Paste(folder, folder, move: true));

        Assert.Throws<UnauthorizedAccessException>(() => library.Delete("Database/Create Database.sql"));
        Assert.Throws<UnauthorizedAccessException>(() => library.Rename("Database", "Databases"));
        Assert.Throws<ArgumentException>(() => library.ReadText("../outside.sql"));
        library.Delete(folder);
        Assert.Null(library.Find(folder));
    }

    [Fact]
    public void P2003_RecentList_KeepsTheLastTenNewestFirstAndFollowsRenames()
    {
        var settings = new SettingsStore(new AppPaths(_root, _root, _root, _root), _ => { });
        var library = new TemplateLibrary(Path.Combine(_root, "templates"));
        var paths = library.GetChildren("Table").Concat(library.GetChildren("Index")).Concat(library.GetChildren("View"))
            .Concat(library.GetChildren("User")).Select(item => item.Path).ToArray();
        Assert.True(paths.Length > TemplateRecentList.Capacity);
        foreach (var path in paths)
            TemplateRecentList.Record(settings, path);
        TemplateRecentList.Record(settings, paths[^3]);

        var recent = TemplateRecentList.Read(settings, library).Select(item => item.Path).ToArray();
        Assert.Equal(TemplateRecentList.Capacity, recent.Length);
        Assert.Equal(paths[^3], recent[0]);
        Assert.Equal(paths[^1], recent[1]);

        var mine = library.CreateTemplate("", "Mine");
        TemplateRecentList.Record(settings, mine);
        var renamed = library.Rename(mine, "Ours");
        TemplateRecentList.Rename(settings, mine, renamed);
        Assert.Equal(renamed, TemplateRecentList.Read(settings, library)[0].Path);
        library.Delete(renamed);
        Assert.DoesNotContain(TemplateRecentList.Read(settings, library), item => item.Path == renamed);
    }
}
