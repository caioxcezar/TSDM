using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>P2-013 Job Properties: General, Steps and the step dialog; Script Job as (issue #185).</summary>
public partial class AgentJobTests
{
    private static readonly TaskDialogConnection JobFacts =
        new("srv01", "sa", "16.0.1000.6", "Developer", 55, "SQL", "TRUE", "SQL_Latin1_General_CP1_CI_AS");

    private static AgentJobRecord NightlyRecord() => new(
        Guid.Parse("8d4c1f8e-0000-4000-8000-000000000001"), "Nightly", true, "nightly work", "Database Maintenance", "sa", 1,
        2, 0, 0, 0, "", "", new DateTime(2026, 11, 1, 9, 0, 0), new DateTime(2026, 11, 2, 9, 0, 0), null,
        [
            new(1, "Backup Sales", "TSQL", "BACKUP DATABASE [Sales] TO DISK = N'/backup/Sales.bak';", "master", "", "",
                AgentJobStepAction.GoToNextStep, 0, AgentJobStepAction.GoToStep, 2, 0, 0, "", AgentJobStepFlags.None),
            new(2, "Notify", "CmdExec", "echo done", "", "", "", AgentJobStepAction.QuitWithSuccess, 0,
                AgentJobStepAction.QuitWithFailure, 0, 1, 5, "/tmp/notify.log", AgentJobStepFlags.AppendOutputFile)
        ],
        [new(7, "Weekly", true, 8, 2, 1, 0, 0, 1, 20261116, 99991231, 20000, 235959)]);

    private static async Task<(MainWindow Window, FakeAgentJobSession Jobs, ObjectExplorerView View, ObjectExplorerNode Folder)>
        OpenJobsAsync()
    {
        var session = new AgentFakeSession(agentXps: true);
        session.Records["Nightly"] = NightlyRecord();
        var window = CreateWindow(session);
        var jobs = new FakeAgentJobSession(NightlyRecord());
        window.OpenAgentJobSession = (_, _) => Task.FromResult(new TaskDialogSession<IAgentJobSession>(jobs, JobFacts, CanAlter: true));
        window.Show();
        var (view, _, folder) = await ConnectAndExpandJobsAsync(window, session);
        return (window, jobs, view, folder);
    }

    private static async Task<TaskDialogWindow<IAgentJobSession>> WaitForJobDialogAsync(MainWindow window)
    {
        await WaitUntilAsync(window, () => window.OwnedWindows.OfType<TaskDialogWindow<IAgentJobSession>>().Any());
        var dialog = window.OwnedWindows.OfType<TaskDialogWindow<IAgentJobSession>>().Single();
        await WaitUntilAsync(dialog, () => Find<TextBox>(dialog, "AgentJobOwner").Text is { Length: > 0 });
        return dialog;
    }

    [AvaloniaFact]
    public async Task P2013_2_NewJobShowsTheDocumentedPagesAndGeneralFields()
    {
        var (window, jobs, view, folder) = await OpenJobsAsync();
        try
        {
            window.Explorer.SelectedNode = folder;
            Execute(view, folder, "ObjectExplorerNewAgentJob");
            var dialog = await WaitForJobDialogAsync(window);
            Assert.Equal("New Job", dialog.Title);
            Assert.Equal(["General", "Steps", "Schedules", "Alerts", "Notifications"],
                Find<ListBox>(dialog, "TaskPages").Items.Cast<TaskDialogPage<IAgentJobSession>>().Select(page => page.Title));
            Assert.Equal("", Find<TextBox>(dialog, "AgentJobName").Text);
            Assert.Equal("sa", Find<TextBox>(dialog, "AgentJobOwner").Text);
            Assert.Equal("[Uncategorized (Local)]", Find<ComboBox>(dialog, "AgentJobCategory").SelectedItem);
            Assert.True(Find<CheckBox>(dialog, "AgentJobEnabled").IsChecked);
            Assert.Contains("Last executed: Never", Find<TextBlock>(dialog, "AgentJobInfo").Text, StringComparison.Ordinal);

            // OK without a name points at the name.
            Click(dialog, "TaskOK");
            await WaitUntilAsync(dialog, () => Find<TextBlock>(dialog, "TaskValidation").Text is { Length: > 0 });
            Assert.Equal("Enter a name for the job.", Find<TextBlock>(dialog, "TaskValidation").Text);
            Assert.Empty(jobs.Scripts);

            Find<TextBox>(dialog, "AgentJobName").Text = "Nightly cleanup";
            Find<TextBox>(dialog, "AgentJobDescription").Text = "Deletes old rows";
            dialog.SelectPage(1);
            Update(dialog);
            var steps = Assert.Single(dialog.GetLogicalDescendantsOfType<AgentJobStepsPage>());
            steps.ShowStepDialog = dialog =>
            {
                dialog.StepName.Text = "Purge";
                dialog.Command.Text = "DELETE FROM dbo.Log WHERE At < DATEADD(day, -30, SYSDATETIME());";
                dialog.Database.SelectedItem = "Sales";
                return Task.FromResult(dialog.Accept());
            };
            await steps.AddAsync(insert: false);
            Click(dialog, "TaskOK");
            await WaitUntilAsync(dialog, () => jobs.Scripts.Count == 1);
            var script = jobs.Scripts[0];
            Assert.Contains("EXEC msdb.dbo.sp_add_job @job_name = N'Nightly cleanup'", script, StringComparison.Ordinal);
            Assert.Contains("@description = N'Deletes old rows'", script, StringComparison.Ordinal);
            Assert.Contains("@step_name = N'Purge'", script, StringComparison.Ordinal);
            Assert.Contains("@database_name = N'Sales'", script, StringComparison.Ordinal);
            Assert.Contains("EXEC msdb.dbo.sp_add_jobserver", script, StringComparison.Ordinal);
            await WaitUntilAsync(window, () => !dialog.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2013_4_NewAddsBelowTheSelectedStepAndInsertAddsAbove(bool dark)
    {
        var (window, jobs, view, folder) = await OpenJobsAsync();
        window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            var job = Assert.Single(folder.Children, child => child.Text == "Nightly");
            window.Explorer.SelectedNode = job;
            Execute(view, job, "ObjectExplorerProperties");
            var dialog = await WaitForJobDialogAsync(window);
            Assert.Equal("Job Properties - Nightly", dialog.Title);
            Assert.Equal("nightly work", Find<TextBox>(dialog, "AgentJobDescription").Text);
            Assert.Equal("Database Maintenance", Find<ComboBox>(dialog, "AgentJobCategory").SelectedItem);
            Capture(dialog, dark ? "P-34-general-dark.png" : "P-34-general-light.png");
            dialog.SelectPage(1);
            Update(dialog);

            var steps = Assert.Single(dialog.GetLogicalDescendantsOfType<AgentJobStepsPage>());
            Assert.Equal(["Backup Sales", "Notify"], StepNames(steps));
            Assert.Equal("1:Backup Sales", Find<ComboBox>(dialog, "AgentJobStartStep").SelectedItem);
            var counter = 0;
            steps.ShowStepDialog = step =>
            {
                counter++;
                step.StepName.Text = "Added " + counter;
                step.Command.Text = "SELECT 1;";
                return Task.FromResult(step.Accept());
            };

            // New... below the selection; Insert... above it.
            steps.List.SelectedIndex = 0;
            Click(dialog, "AgentJobStepNew");
            await WaitUntilAsync(dialog, () => StepNames(steps).Count == 3);
            Assert.Equal(["Backup Sales", "Added 1", "Notify"], StepNames(steps));
            Assert.Equal("Added 1", ((AgentJobStepDefinition)steps.List.SelectedItem!).Name);
            Click(dialog, "AgentJobStepInsert");
            await WaitUntilAsync(dialog, () => StepNames(steps).Count == 4);
            Assert.Equal(["Backup Sales", "Added 2", "Added 1", "Notify"], StepNames(steps));

            // The go-to target follows its step to its new id.
            var backup = Assert.IsType<AgentJobStepDefinition>(steps.List.Items[0]);
            Assert.Equal("Go to step: [4] Notify", AgentJobPropertiesDialog.ActionText(
                ((DesktopApp)Avalonia.Application.Current!).Language, ModelOf(steps), backup.OnFailAction, backup.OnFailStep));

            // Move and Delete.
            steps.List.SelectedIndex = 3;
            Click(dialog, "AgentJobStepMoveUp");
            Assert.Equal(["Backup Sales", "Added 2", "Notify", "Added 1"], StepNames(steps));
            steps.List.SelectedIndex = 1;
            Click(dialog, "AgentJobStepDelete");
            Assert.Equal(["Backup Sales", "Notify", "Added 1"], StepNames(steps));
            Capture(dialog, dark ? "P-34-steps-dark.png" : "P-34-steps-light.png");

            Click(dialog, "TaskOK");
            await WaitUntilAsync(dialog, () => jobs.Scripts.Count == 1);
            var script = jobs.Scripts[0];
            Assert.Contains("sp_add_jobstep @job_id = N'8d4c1f8e-0000-4000-8000-000000000001',\n    @step_name = N'Added 1',\n    @step_id = 3", script, StringComparison.Ordinal);
            Assert.DoesNotContain("sp_delete_jobstep", script, StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2013_4_StepDialogValidatesAndShowsTheDocumentedFields()
    {
        var (window, jobs, view, folder) = await OpenJobsAsync();
        try
        {
            var job = Assert.Single(folder.Children, child => child.Text == "Nightly");
            window.Explorer.SelectedNode = job;
            Execute(view, job, "ObjectExplorerProperties");
            var dialog = await WaitForJobDialogAsync(window);
            dialog.SelectPage(1);
            Update(dialog);
            var steps = Assert.Single(dialog.GetLogicalDescendantsOfType<AgentJobStepsPage>());
            AgentJobStepDialog? shown = null;
            steps.ShowStepDialog = step =>
            {
                shown = step;
                return Task.FromResult(false);
            };
            steps.List.SelectedIndex = 1;
            await steps.EditAsync();
            var editor = Assert.IsType<AgentJobStepDialog>(shown);
            Assert.Equal("Job Step Properties - Notify", editor.Title);
            Assert.Equal(["Transact-SQL script (T-SQL)", "Operating system (CmdExec)"], editor.StepType.Items.Cast<string>());
            Assert.Equal("Operating system (CmdExec)", editor.StepType.SelectedItem);
            Assert.False(editor.Database.IsEnabled);
            Assert.True(editor.RunAs.IsEnabled);
            Assert.Equal(["Go to the next step", "Quit the job reporting success", "Quit the job reporting failure", "Go to step: [1] Backup Sales"],
                editor.OnSuccess.Items.Cast<string>());
            Assert.Equal("Quit the job reporting success", editor.OnSuccess.SelectedItem);
            Assert.Equal(1, editor.RetryAttempts.Value);
            Assert.Equal(5, editor.RetryInterval.Value);
            Assert.True(editor.AppendOutput.IsChecked);
            Assert.False(editor.LogToTable.IsEnabled);

            // A duplicate name is refused; T-SQL enables the database and Parse.
            editor.StepName.Text = "backup sales";
            Assert.False(editor.Accept());
            Assert.Equal("The job already has a step named 'backup sales'.", editor.Validation.Text);
            editor.StepType.SelectedIndex = 0;
            Assert.True(editor.Database.IsEnabled);
            Assert.True(editor.ParseButton.IsVisible);
            editor.Command.Text = "SELECT FROM;";
            editor.ParseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(dialog, () => editor.ParseResult.Text is { Length: > 0 });
            Assert.Equal("Incorrect syntax near the keyword 'FROM'.", editor.ParseResult.Text);
            Assert.Equal(["SELECT FROM;"], jobs.Parsed);
            dialog.Close();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2013_10_ScriptJobAsCreateOpensTheRecreateScript()
    {
        var (window, _, view, folder) = await OpenJobsAsync();
        try
        {
            var job = Assert.Single(folder.Children, child => child.Text == "Nightly");
            window.Explorer.SelectedNode = job;
            var scriptAs = Assert.Single(view.BuildNodeContextMenuItems(job).OfType<MenuItem>(), item => item.Name == "ObjectExplorerScriptJobAs");
            var create = scriptAs.Items.OfType<MenuItem>().Single(item => item.Name == "ScriptAsCreateTo");
            create.Command!.Execute(null);
            await WaitUntilAsync(window, () => ActiveScript(window) is not null);
            var sql = ActiveScript(window)!;
            Assert.Contains("EXEC msdb.dbo.sp_add_job @job_name = N'Nightly'", sql, StringComparison.Ordinal);
            Assert.Contains("@step_name = N'Backup Sales'", sql, StringComparison.Ordinal);
            Assert.Contains("@on_fail_action = 4,\n    @on_fail_step_id = 2", sql, StringComparison.Ordinal);
            Assert.Contains("EXEC msdb.dbo.sp_add_schedule @schedule_name = N'Weekly'", sql, StringComparison.Ordinal);
            Assert.Contains("EXEC msdb.dbo.sp_attach_schedule @job_id = @jobId,\n    @schedule_id = @scheduleId;", sql, StringComparison.Ordinal);
            Assert.Contains("EXEC msdb.dbo.sp_add_jobserver", sql, StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    private static string? ActiveScript(MainWindow window) =>
        window.GetVisualDescendants().OfType<QueryDocumentView>().Select(view => view.Editor.Text)
            .FirstOrDefault(text => text.Contains("sp_add_job", StringComparison.Ordinal));

    private static List<string> StepNames(AgentJobStepsPage steps) =>
        steps.List.Items.Cast<AgentJobStepDefinition>().Select(step => step.Name).ToList();

    private static AgentJobModel ModelOf(AgentJobStepsPage steps) =>
        (AgentJobModel)typeof(AgentJobStepsPage).GetField("_model", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(steps)!;

    private static T Find<T>(Window window, string name) where T : Control =>
        window.GetLogicalDescendantsOfType<T>().First(control => control.Name == name);

    private sealed class FakeAgentJobSession(AgentJobRecord record) : IAgentJobSession
    {
        public List<string> Scripts { get; } = [];
        public List<string> Parsed { get; } = [];
        public List<AgentJobScheduleRecord> OwnerSchedules { get; } = [];
        public List<string> OwnerQueries { get; } = [];

        public List<string> Operators { get; } = ["DBA On-Call", "Night Ops"];
        public bool CanAlterAlerts { get; set; } = true;
        public AgentAlertCatalog AlertCatalog { get; set; } = new(
            ["master", "Sales"],
            ["Nightly"],
            ["DBA On-Call", "Night Ops"],
            [new("SQLServer:General Statistics", "User Connections", "")]);

        public Task<IReadOnlyList<AgentJobScheduleRecord>> LoadOwnerSchedulesAsync(string owner, CancellationToken cancellationToken = default)
        {
            OwnerQueries.Add(owner);
            return Task.FromResult<IReadOnlyList<AgentJobScheduleRecord>>(OwnerSchedules.ToList());
        }

        public Task<AgentAlertCatalog> LoadAlertCatalogAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(AlertCatalog);

        public Task<AgentJobDefaults> LoadDefaultsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AgentJobDefaults("sa", ["[Uncategorized (Local)]", "Database Maintenance"],
                ["master", "Sales"], ["shell_proxy"], Operators.ToList(), CanAlterAlerts));

        public Task<AgentJobRecord?> LoadJobAsync(string jobName, CancellationToken cancellationToken = default) =>
            Task.FromResult(jobName == record.Name ? record : null);

        public Task ExecuteAsync(string script, CancellationToken cancellationToken = default)
        {
            Scripts.Add(script);
            return Task.CompletedTask;
        }

        public Task<string?> ParseAsync(string command, CancellationToken cancellationToken = default)
        {
            Parsed.Add(command);
            return Task.FromResult<string?>(command.Contains("SELECT FROM", StringComparison.Ordinal)
                ? "Incorrect syntax near the keyword 'FROM'." : null);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

internal static class LogicalTreeTestExtensions
{
    internal static IEnumerable<T> GetLogicalDescendantsOfType<T>(this Avalonia.LogicalTree.ILogical root) =>
        Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(root).OfType<T>();
}
