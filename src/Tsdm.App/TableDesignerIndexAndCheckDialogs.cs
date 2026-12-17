using Avalonia.Controls;
using Avalonia.VisualTree;
using Tsdm.Core;
using IndexDialog = Tsdm.App.TableDesignerDefinitionsDialog<Tsdm.Core.TableDesignerIndexDefinition>;
using CheckDialog = Tsdm.App.TableDesignerDefinitionsDialog<Tsdm.Core.TableDesignerCheckConstraint>;

namespace Tsdm.App;

internal static class TableDesignerIndexAndCheckDialogs
{
    internal static IndexDialog Indexes(Localizer language, TableDesignerModel model, TableDesignerRecreationSource? source)
    {
        var properties = source?.ExtendedProperties ?? [];
        var changes = model.IndexChanges;
        var rows = model.DefinedColumns.Where(row => row.ColumnName.Length > 0).ToArray();
        var names = rows.Select(row => row.ColumnName).ToArray();
        var entries = new List<IndexDialog.Entry>();
        var removed = changes.Where(change => change.Draft == null).Select(change => change.Original!).ToArray();
        var originalKey = (source?.Indexes ?? []).FirstOrDefault(index => index.IsPrimaryKey);
        foreach (var index in source?.Indexes ?? [])
        {
            var original = index with
            {
                Description = properties.FirstOrDefault(property => property.Name == "MS_Description" &&
                    TableDesignerScript.MatchesIndexProperty(index, property))?.Value ?? ""
            };
            var pending = changes.FirstOrDefault(change => change.Original?.Name == index.Name);
            if (pending is { Draft: null } || index.IsPrimaryKey && pending == null && model.GridPrimaryKeyChanged)
                continue;
            entries.Add(new(original, pending?.Draft ?? model.MapLoadedIndex(original)) { Comparison = model.MapLoadedIndex(original) });
        }

        entries.AddRange(changes.Where(change => change.Original == null && change.Draft != null)
            .Select(change => new IndexDialog.Entry(null, change.Draft!)));
        if (model.GridPrimaryKeyChanged && model.PrimaryKeyColumns.Count > 0 && !entries.Any(entry => entry.Draft.IsPrimaryKey))
        {
            var key = new TableDesignerIndexDefinition(TableDesignerScript.PrimaryKeyConstraintName(model.TableName),
                model.PrimaryKeyColumns.Select(row => new TableDesignerIndexColumn(row.ColumnName)).ToArray(),
                IsPrimaryKey: true, IsUnique: true, IsClustered: !entries.Any(entry => entry.Draft.IsClustered));
            // Present grid-defined keys as already edited so opening and closing this dialog has no effect.
            entries.Add(new(originalKey ?? key, key) { Comparison = key });
        }

        IndexDialog? dialog = null;
        dialog = new(language, "DesignerIndexes", entries, removed, index => index.Name, SameIndex,
            () => new(TableDesignerDefinitionForm.NextName("IX_", model.TableName, dialog!.Drafts.Select(index => index.Name)),
                names.Take(1).Select(name => new TableDesignerIndexColumn(name)).ToArray()),
            (form, draft) => EditIndex(form, draft, names, () => dialog!.OtherDrafts));
        return dialog;
    }

    private static bool SameIndex(TableDesignerIndexDefinition original, TableDesignerIndexDefinition draft) =>
        original with { Columns = draft.Columns } == draft && original.Columns.SequenceEqual(draft.Columns);

    private static Func<TableDesignerIndexDefinition?> EditIndex(TableDesignerDefinitionForm form,
        TableDesignerIndexDefinition draft, string[] names, Func<IEnumerable<TableDesignerIndexDefinition>> siblings)
    {
        var name = form.Text("DesignerDefinitionName", draft.Name);
        var description = form.Text("DesignerDefinitionDescription", draft.Description);
        var kind = form.Choose("DesignerIndexType", ["DesignerIndex", "DesignerUniqueKey", "DesignerPrimaryKey"],
            draft.IsPrimaryKey ? 2 : draft.IsUniqueConstraint ? 1 : 0);
        var columns = new TableDesignerIndexColumns(form, draft, names);
        var unique = form.Check("DesignerIndexUnique", draft.IsUnique);
        var clustered = form.Check("DesignerIndexClustered", draft.IsClustered);
        var space = form.Text("DesignerIndexDataSpace", draft.DataSpace);
        var fill = form.Field("DesignerIndexFillFactor", new NumericUpDown { Minimum = 0, Maximum = 100, Value = draft.FillFactor });
        var pad = form.Check("DesignerIndexPad", draft.IsPadded);
        var ignore = form.Check("DesignerIndexIgnoreDuplicates", draft.IgnoreDuplicateKeys);
        var disabled = form.Check("DesignerIndexDisabled", draft.IsDisabled);
        var recompute = form.Check("DesignerIndexRecompute", !draft.StatisticsNoRecompute);
        var filter = form.Text("DesignerIndexFilter", draft.Filter);

        return () =>
        {
            var selected = columns.SelectedColumns();
            var expression = Normalize(filter.Text);
            var others = siblings();
            if (selected == null || kind.SelectedIndex != 0 && (expression != null || selected.Any(column => column.IsIncluded)) ||
                kind.SelectedIndex == 2 && others.Any(index => index.IsPrimaryKey) ||
                clustered.IsChecked == true && others.Any(index => index.IsClustered))
                return null;
            return draft with
            {
                Name = name.Text?.Trim() ?? "",
                Description = description.Text ?? "",
                Columns = selected,
                IsPrimaryKey = kind.SelectedIndex == 2,
                IsUniqueConstraint = kind.SelectedIndex == 1,
                IsUnique = kind.SelectedIndex != 0 || unique.IsChecked == true,
                IsClustered = clustered.IsChecked == true,
                FillFactor = (int)(fill.Value ?? 0),
                DataSpace = Normalize(space.Text),
                IsPadded = pad.IsChecked == true,
                IgnoreDuplicateKeys = ignore.IsChecked == true,
                IsDisabled = disabled.IsChecked == true,
                StatisticsNoRecompute = recompute.IsChecked != true,
                Filter = expression
            };
        };
    }

    internal static CheckDialog Checks(Localizer language, TableDesignerModel model, TableDesignerRecreationSource? source, bool addNew)
    {
        var changes = model.CheckChanges;
        var removed = changes.Where(change => change.Draft == null).Select(change => change.Original!).ToArray();
        var entries = new List<CheckDialog.Entry>();
        foreach (var check in source?.CheckConstraints ?? [])
        {
            var original = check with
            {
                Description = source!.ExtendedProperties?.FirstOrDefault(property =>
                    property.Level2Name == check.Name && property.Level2Type == "CONSTRAINT" &&
                    property.Name == "MS_Description")?.Value ?? ""
            };
            var pending = changes.FirstOrDefault(change => change.Original?.Name == check.Name);
            if (pending is not { Draft: null })
                entries.Add(new(original, pending?.Draft ?? original));
        }
        entries.AddRange(changes.Where(change => change.Original == null && change.Draft != null)
            .Select(change => new CheckDialog.Entry(null, change.Draft!)));

        CheckDialog? dialog = null;
        dialog = new(language, "DesignerChecks", entries, removed, check => check.Name, (left, right) => left == right,
            () => new(TableDesignerDefinitionForm.NextName("CK_", model.TableName, dialog!.Drafts.Select(check => check.Name)), ""),
            EditCheck);
        if (addNew)
            dialog.Opened += (_, _) => dialog.GetVisualDescendants().OfType<Button>()
                .Single(button => button.Name == "DesignerAddDefinition").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        return dialog;
    }

    private static Func<TableDesignerCheckConstraint?> EditCheck(TableDesignerDefinitionForm form, TableDesignerCheckConstraint draft)
    {
        var expression = form.Text("DesignerCheckExpression", draft.Definition);
        expression.AcceptsReturn = true;
        expression.MinHeight = 60;
        var name = form.Text("DesignerDefinitionName", draft.Name);
        var description = form.Text("DesignerDefinitionDescription", draft.Description);
        var check = form.Check("DesignerCheckExisting", !draft.IsNotTrusted);
        var enforce = form.Check("DesignerCheckEnforce", !draft.IsDisabled);
        var replicate = form.Check("DesignerCheckReplicate", !draft.IsNotForReplication);
        return () => Normalize(expression.Text) is not { } sql ? null : draft with
        {
            Name = name.Text?.Trim() ?? "",
            Description = description.Text ?? "",
            Definition = sql,
            IsNotTrusted = check.IsChecked != true,
            IsDisabled = enforce.IsChecked != true,
            IsNotForReplication = replicate.IsChecked != true
        };
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
