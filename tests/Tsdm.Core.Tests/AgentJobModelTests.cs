using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-013 Job Properties model (issue #185).</summary>
public sealed class AgentJobModelTests
{
    private static readonly AgentJobDefaults Defaults = new("sa", ["[Uncategorized (Local)]"], ["master"], []);

    private static AgentJobStepDefinition Step(string name) => new() { Name = name, Command = "SELECT 1;" };

    private static AgentJobRecord Record(params AgentJobStepRecord[] steps) => new(
        Guid.Parse("00000000-0000-0000-0000-0000000000aa"), "Job", true, "", "[Uncategorized (Local)]", "sa", 1, 2, 0, 0, 0,
        "", "", null, null, null, steps, []);

    private static AgentJobStepRecord StepRecord(int id, string name, AgentJobStepAction fail = AgentJobStepAction.QuitWithFailure,
        int failStep = 0) =>
        new(id, name, "TSQL", "SELECT 1;", "master", "", "", AgentJobStepAction.GoToNextStep, 0, fail, failStep, 0, 0, "",
            AgentJobStepFlags.None);

    [Fact]
    public void P2013_4_NewAddsBelowTheSelectionAndInsertAddsAbove()
    {
        var model = new AgentJobModel();
        model.Load(Defaults, null);
        var a = Step("A");
        model.AddStep(a, null);
        Assert.Same(a, model.StartStep);
        model.AddStep(Step("C"), null);
        model.AddStep(Step("B"), 0);
        Assert.Equal(["A", "B", "C"], model.Steps.Select(step => step.Name));
        model.InsertStep(Step("Z"), 2);
        model.InsertStep(Step("First"), null);
        Assert.Equal(["First", "A", "B", "Z", "C"], model.Steps.Select(step => step.Name));
        Assert.Equal(2, model.StepId(a));
    }

    [Fact]
    public void P2013_DeletingAStepResetsGoToTargetsAndTheStartStep()
    {
        var model = new AgentJobModel();
        model.Load(Defaults, null);
        var a = Step("A");
        var b = Step("B");
        model.AddStep(a, null);
        model.AddStep(b, 0);
        a.OnFailAction = AgentJobStepAction.GoToStep;
        a.OnFailStep = b;
        model.StartStep = b;
        model.DeleteStep(1);
        Assert.Equal((AgentJobStepAction.QuitWithFailure, null), (a.OnFailAction, a.OnFailStep));
        Assert.Same(a, model.StartStep);
        Assert.Equal(0, model.MoveStep(0, -1));
    }

    [Fact]
    public void P2013_ValidationAndStepNamesAreCaseInsensitive()
    {
        var model = new AgentJobModel();
        model.Load(Defaults, null);
        Assert.Equal("AgentJobNameRequired", model.Validate());
        model.Name = new string('x', 129);
        Assert.Equal("AgentJobNameTooLong", model.Validate());
        model.Name = "Job";
        model.Owner = " ";
        Assert.Equal("AgentJobOwnerRequired", model.Validate());
        model.Owner = "sa";
        Assert.Null(model.Validate());
        var step = Step("Load");
        model.AddStep(step, null);
        Assert.False(model.IsStepNameAvailable("LOAD", null));
        Assert.True(model.IsStepNameAvailable("load", step));
    }

    [Fact]
    public void P2013_10_CreateScriptAddsTheJobStepsScheduleAndServerInOneTransaction()
    {
        var model = new AgentJobModel();
        model.Load(Defaults, Record(StepRecord(1, "One", AgentJobStepAction.GoToStep, 2), StepRecord(2, "It's two")) with
        {
            StartStepId = 2,
            Schedules = [new(9, "Weekly", true, 8, 2, 1, 0, 0, 1, 20261116, 99991231, 20000, 235959)]
        });
        var script = model.BuildCreateScript();
        Assert.StartsWith("SET XACT_ABORT ON;\nBEGIN TRY\nBEGIN TRANSACTION;\nDECLARE @jobId uniqueidentifier;\nEXEC msdb.dbo.sp_add_job @job_name = N'Job'", script, StringComparison.Ordinal);
        Assert.Contains("@step_name = N'It''s two'", script, StringComparison.Ordinal);
        Assert.Contains("@on_fail_action = 4,\n    @on_fail_step_id = 2", script, StringComparison.Ordinal);
        Assert.Contains("EXEC msdb.dbo.sp_update_job @job_id = @jobId,\n    @start_step_id = 2;", script, StringComparison.Ordinal);
        Assert.Contains("@freq_type = 8,\n    @freq_interval = 2", script, StringComparison.Ordinal);
        Assert.Contains("EXEC msdb.dbo.sp_attach_schedule @job_id = @jobId,\n    @schedule_id = @scheduleId;", script, StringComparison.Ordinal);
        Assert.EndsWith("COMMIT TRANSACTION;\nEND TRY\nBEGIN CATCH\nIF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;\nTHROW;\nEND CATCH;\n", script, StringComparison.Ordinal);
        Assert.Equal("EXEC msdb.dbo.sp_delete_job @job_name = N'Job',\n    @delete_unused_schedule = 1;\n", AgentJobModel.BuildDropScript("Job"));
    }

    [Fact]
    public void P2013_EditScriptChangesOnlyWhatChanged()
    {
        var model = new AgentJobModel();
        model.Load(Defaults, Record(StepRecord(1, "One"), StepRecord(2, "Two"), StepRecord(3, "Three")));
        Assert.False(model.HasChanges);
        Assert.Equal("", model.BuildScript());

        model.Steps[1].Command = "SELECT 2;";
        var script = model.BuildScript();
        Assert.Contains("EXEC msdb.dbo.sp_update_jobstep @job_id = N'00000000-0000-0000-0000-0000000000aa',\n    @step_id = 2,\n    @command = N'SELECT 2;';", script, StringComparison.Ordinal);
        Assert.DoesNotContain("sp_update_job ", script, StringComparison.Ordinal);

        // Moving step 3 first keeps steps 1 and 2 and re-adds step 3 at id 1.
        model.MoveStep(2, -2);
        script = model.BuildScript();
        Assert.Contains("sp_delete_jobstep @job_id = N'00000000-0000-0000-0000-0000000000aa',\n    @step_id = 3;", script, StringComparison.Ordinal);
        Assert.Contains("@step_name = N'Three',\n    @step_id = 1,", script, StringComparison.Ordinal);
        // The start step is still "One", now at id 2.
        Assert.Contains("@start_step_id = 2;", script, StringComparison.Ordinal);
    }
}
