using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class GenerateScriptsSelectionTests
{
    [Fact]
    public void DLG009_2_WizardNavigationInitialStepStartsAtChooseObjectsAndAllowsPrevious()
    {
        var nav = new WizardNavigation([() => true, () => true, () => true, () => true], initialStep: 1);

        Assert.Equal(1, nav.Current);
        Assert.True(nav.CanPrevious);
        Assert.True(nav.CanVisit(0));
        Assert.False(nav.CanVisit(2));

        nav.Visit(0);
        Assert.Equal(0, nav.Current);
        Assert.False(nav.CanPrevious);
        Assert.True(nav.CanVisit(1));
    }

    [Fact]
    public void WizardNavigationInitialStepRejectsOutOfRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new WizardNavigation([() => true], initialStep: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new WizardNavigation([() => true], initialStep: 1));
    }

    [Fact]
    public async Task DLG009_3_SpecificObjectsWithNothingCheckedDisablesCanProceed()
    {
        var catalog = new FakeCatalog(
            [GenerateScriptsObjectCategory.Tables, GenerateScriptsObjectCategory.Views],
            new()
            {
                [GenerateScriptsObjectCategory.Tables] =
                [
                    new(GenerateScriptsObjectCategory.Tables, "dbo", "Orders"),
                    new(GenerateScriptsObjectCategory.Tables, "dbo", "Customers")
                ]
            });

        var ct = TestContext.Current.CancellationToken;
        var model = new GenerateScriptsChooseObjectsModel("Sales");
        Assert.Equal(GenerateScriptsSelectionMode.EntireDatabase, model.Mode);
        Assert.True(model.CanProceed);

        await model.LoadCategoriesAsync(catalog, ct);
        model.Mode = GenerateScriptsSelectionMode.SpecificObjects;
        Assert.False(model.CanProceed);

        var tables = Assert.Single(model.Categories, c => c.Category == GenerateScriptsObjectCategory.Tables);
        await model.LoadCategoryChildrenAsync(tables, catalog, ct);
        Assert.False(model.CanProceed);

        model.SetChecked(tables.Children[0], true);
        Assert.True(model.CanProceed);

        model.DeselectAll();
        Assert.False(model.CanProceed);
    }

    [Fact]
    public async Task DLG009_4_CheckingTablesChecksAllAndUncheckingOneMakesParentTriState()
    {
        var catalog = new FakeCatalog(
            [GenerateScriptsObjectCategory.Views, GenerateScriptsObjectCategory.Tables],
            new()
            {
                [GenerateScriptsObjectCategory.Tables] =
                [
                    new(GenerateScriptsObjectCategory.Tables, "dbo", "Orders"),
                    new(GenerateScriptsObjectCategory.Tables, "dbo", "Customers"),
                    new(GenerateScriptsObjectCategory.Tables, "sales", "Invoices")
                ]
            });

        var ct = TestContext.Current.CancellationToken;
        var model = new GenerateScriptsChooseObjectsModel("Sales");
        await model.LoadCategoriesAsync(catalog, ct);

        // Categories follow DLG-009 order regardless of catalog return order.
        Assert.Equal(
            [GenerateScriptsObjectCategory.Tables, GenerateScriptsObjectCategory.Views],
            model.Categories.Select(c => c.Category).ToArray());

        var tables = model.Categories[0];
        await model.LoadCategoryChildrenAsync(tables, catalog, ct);

        // Children are sorted alphabetically by schema.name.
        Assert.Equal(
            ["dbo.Customers", "dbo.Orders", "sales.Invoices"],
            tables.Children.Select(c => c.DisplayName).ToArray());

        // Checking Tables checks every table.
        model.SetChecked(tables, true);
        Assert.Equal(true, tables.IsChecked);
        Assert.All(tables.Children, child => Assert.Equal(true, child.IsChecked));

        // Unchecking one makes parent tri-state (null).
        model.SetChecked(tables.Children[1], false);
        Assert.Null(tables.IsChecked);
        Assert.Equal(true, tables.Children[0].IsChecked);
        Assert.Equal(false, tables.Children[1].IsChecked);
        Assert.Equal(true, tables.Children[2].IsChecked);

        // Snapshot contains only the two checked objects.
        model.Mode = GenerateScriptsSelectionMode.SpecificObjects;
        var snapshot = model.CreateSnapshot();
        Assert.Equal("Sales", snapshot.DatabaseName);
        Assert.Equal(GenerateScriptsSelectionMode.SpecificObjects, snapshot.Mode);
        Assert.Empty(snapshot.UnloadedCheckedCategories);
        Assert.Equal(
            ["dbo.Customers", "sales.Invoices"],
            snapshot.CheckedObjects.Select(o => o.DisplayName).ToArray());

        // Re-checking the unchecked table restores parent to true.
        model.SetChecked(tables.Children[1], true);
        Assert.Equal(true, tables.IsChecked);

        // Unchecking all restores parent to false.
        model.SetChecked(tables, false);
        Assert.Equal(false, tables.IsChecked);
        Assert.All(tables.Children, child => Assert.Equal(false, child.IsChecked));
    }

    [Fact]
    public async Task CheckingUnloadedCategoryPropagatesToLazilyLoadedChildrenAndSnapshot()
    {
        var catalog = new FakeCatalog(
            [GenerateScriptsObjectCategory.Tables, GenerateScriptsObjectCategory.StoredProcedures],
            new()
            {
                [GenerateScriptsObjectCategory.Tables] =
                [
                    new(GenerateScriptsObjectCategory.Tables, "dbo", "Customers"),
                    new(GenerateScriptsObjectCategory.Tables, "dbo", "Orders")
                ]
            });

        var ct = TestContext.Current.CancellationToken;
        var model = new GenerateScriptsChooseObjectsModel("Sales")
        {
            Mode = GenerateScriptsSelectionMode.SpecificObjects
        };
        await model.LoadCategoriesAsync(catalog, ct);

        var tables = model.Categories[0];
        model.SetChecked(tables, true);
        Assert.True(model.CanProceed);

        // Before expanding, snapshot records Tables in UnloadedCheckedCategories.
        var beforeLoad = model.CreateSnapshot();
        Assert.Equal([GenerateScriptsObjectCategory.Tables], beforeLoad.UnloadedCheckedCategories);
        Assert.Empty(beforeLoad.CheckedObjects);

        // Once expanded/loaded, all children inherit checked = true.
        await model.LoadCategoryChildrenAsync(tables, catalog, ct);
        Assert.Equal(true, tables.IsChecked);
        Assert.All(tables.Children, child => Assert.Equal(true, child.IsChecked));

        var afterLoad = model.CreateSnapshot();
        Assert.Empty(afterLoad.UnloadedCheckedCategories);
        Assert.Equal(2, afterLoad.CheckedObjects.Count);
    }

    private sealed class FakeCatalog(
        IReadOnlyList<GenerateScriptsObjectCategory> categories,
        Dictionary<GenerateScriptsObjectCategory, IReadOnlyList<GenerateScriptsObjectItem>> objects)
        : IGenerateScriptsObjectCatalog
    {
        public Task<IReadOnlyList<GenerateScriptsObjectCategory>> GetAvailableCategoriesAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult(categories);

        public Task<IReadOnlyList<GenerateScriptsObjectItem>> GetObjectsAsync(
            GenerateScriptsObjectCategory category,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(objects.TryGetValue(category, out var list) ? list : []);
    }
}
