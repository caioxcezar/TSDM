using System.Globalization;
using System.Text;

namespace Tsdm.Core;

/// <summary>What a job step does when it succeeds or fails (<c>on_success_action</c>, <c>on_fail_action</c>; P2-013 §4).</summary>
public enum AgentJobStepAction
{
    QuitWithSuccess = 1,
    QuitWithFailure = 2,
    GoToNextStep = 3,
    GoToStep = 4
}

/// <summary>Job step output options (<c>sysjobsteps.flags</c>; P2-013 §4 Advanced).</summary>
[Flags]
public enum AgentJobStepFlags
{
    None = 0,
    AppendOutputFile = 2,
    IncludeStepOutputInHistory = 4,
    LogToTable = 8,
    AppendToTableLog = 16
}

/// <summary>A job step as stored in <c>msdb.dbo.sysjobsteps</c>.</summary>
public sealed record AgentJobStepRecord(
    int Id,
    string Name,
    string Subsystem,
    string Command,
    string DatabaseName,
    string DatabaseUserName,
    string ProxyName,
    AgentJobStepAction OnSuccessAction,
    int OnSuccessStepId,
    AgentJobStepAction OnFailAction,
    int OnFailStepId,
    int RetryAttempts,
    int RetryInterval,
    string OutputFileName,
    AgentJobStepFlags Flags,
    int CmdExecSuccessCode = 0);

/// <summary>A schedule (<c>msdb.dbo.sysschedules</c>; P2-013 §4). <paramref name="JobCount"/> is how many jobs
/// use it (Pick Schedule for Job ▸ Jobs in schedule).</summary>
public sealed record AgentJobScheduleRecord(
    int Id,
    string Name,
    bool Enabled,
    int FreqType,
    int FreqInterval,
    int FreqSubdayType,
    int FreqSubdayInterval,
    int FreqRelativeInterval,
    int FreqRecurrenceFactor,
    int ActiveStartDate,
    int ActiveEndDate,
    int ActiveStartTime,
    int ActiveEndTime,
    int JobCount = 0);

/// <summary>When a job completion notification or automatic deletion runs (<c>notify_level_*</c>,
/// <c>delete_level</c>; P2-013 §4 Notifications).</summary>
public enum AgentJobNotifyLevel
{
    Never = 0,
    OnSuccess = 1,
    OnFailure = 2,
    OnCompletion = 3
}

/// <summary>One row of the Job Properties ▸ Alerts list (P2-013 §4).</summary>
public sealed class AgentJobAlertEntry(AgentAlertDefinition alert, AgentAlertDefinition? original)
{
    public AgentAlertDefinition Alert { get; set; } = alert ?? throw new ArgumentNullException(nameof(alert));
    public AgentAlertDefinition? Original { get; } = original;
    public bool IsNew => Original is null;
}

/// <summary>A job as read from msdb for Job Properties and Script Job as (P2-013 §4, §9).</summary>
public sealed record AgentJobRecord(
    Guid JobId,
    string Name,
    bool Enabled,
    string Description,
    string Category,
    string Owner,
    int StartStepId,
    int NotifyLevelEventLog,
    int NotifyLevelEmail,
    int NotifyLevelPage,
    int DeleteLevel,
    string EmailOperator,
    string PageOperator,
    DateTime? Created,
    DateTime? Modified,
    DateTime? LastExecuted,
    IReadOnlyList<AgentJobStepRecord> Steps,
    IReadOnlyList<AgentJobScheduleRecord> Schedules,
    IReadOnlyList<AgentAlertDefinition>? Alerts = null);

/// <summary>Lists the New Job dialog offers: the login that becomes the default owner, job categories,
/// databases, CmdExec proxies, operators and whether the login can alter alerts.</summary>
public sealed record AgentJobDefaults(
    string Owner,
    IReadOnlyList<string> Categories,
    IReadOnlyList<string> Databases,
    IReadOnlyList<string> CmdExecProxies,
    IReadOnlyList<string>? Operators = null,
    bool CanAlterAlerts = true);

/// <summary>Job step subsystems. New steps offer T-SQL and CmdExec; other existing types stay read-only
/// (P2-013 §10).</summary>
public static class AgentJobSubsystems
{
    public const string TSql = "TSQL";
    public const string CmdExec = "CmdExec";

    public static IReadOnlyList<string> Creatable { get; } = [TSql, CmdExec];

    public static bool IsCreatable(string subsystem) =>
        Creatable.Contains(subsystem, StringComparer.OrdinalIgnoreCase);

    /// <summary>The App resource with the type's display name, e.g. <c>Transact-SQL script (T-SQL)</c>.</summary>
    public static string LabelKey(string subsystem) => subsystem.ToUpperInvariant() switch
    {
        "TSQL" => "AgentStepTypeTSql",
        "CMDEXEC" => "AgentStepTypeCmdExec",
        "POWERSHELL" => "AgentStepTypePowerShell",
        "SSIS" => "AgentStepTypeSsis",
        _ => "AgentStepTypeOther"
    };
}

/// <summary>One editable job step. Go-to targets are references to other steps, so ids follow the list order.</summary>
public sealed class AgentJobStepDefinition
{
    public string Name { get; set; } = "";
    public string Subsystem { get; set; } = AgentJobSubsystems.TSql;
    public string Command { get; set; } = "";
    public string DatabaseName { get; set; } = "master";
    public string DatabaseUserName { get; set; } = "";
    public string ProxyName { get; set; } = "";
    public AgentJobStepAction OnSuccessAction { get; set; } = AgentJobStepAction.GoToNextStep;
    public AgentJobStepDefinition? OnSuccessStep { get; set; }
    public AgentJobStepAction OnFailAction { get; set; } = AgentJobStepAction.QuitWithFailure;
    public AgentJobStepDefinition? OnFailStep { get; set; }
    public int RetryAttempts { get; set; }
    public int RetryInterval { get; set; }
    public string OutputFileName { get; set; } = "";
    public AgentJobStepFlags Flags { get; set; }
    public int CmdExecSuccessCode { get; set; }

    public bool IsTSql => string.Equals(Subsystem, AgentJobSubsystems.TSql, StringComparison.OrdinalIgnoreCase);

    /// <summary>A step loaded from a type TSDM cannot create (PowerShell, SSIS, ...) is shown read-only (P2-013 §10).</summary>
    public bool IsReadOnly => !AgentJobSubsystems.IsCreatable(Subsystem);

    /// <summary>A copy for the step dialog; go-to targets keep pointing at the job's steps.</summary>
    public AgentJobStepDefinition Clone() => (AgentJobStepDefinition)MemberwiseClone();

    public void CopyFrom(AgentJobStepDefinition other)
    {
        ArgumentNullException.ThrowIfNull(other);
        Name = other.Name;
        Subsystem = other.Subsystem;
        Command = other.Command;
        DatabaseName = other.DatabaseName;
        DatabaseUserName = other.DatabaseUserName;
        ProxyName = other.ProxyName;
        OnSuccessAction = other.OnSuccessAction;
        OnSuccessStep = other.OnSuccessStep;
        OnFailAction = other.OnFailAction;
        OnFailStep = other.OnFailStep;
        RetryAttempts = other.RetryAttempts;
        RetryInterval = other.RetryInterval;
        OutputFileName = other.OutputFileName;
        Flags = other.Flags;
        CmdExecSuccessCode = other.CmdExecSuccessCode;
    }
}

/// <summary>Job Properties state: General fields and the ordered step list (P2-013 §4, §7.3). Builds the
/// script OK runs: <c>sp_add_job</c>… for a new job, only the changes for an existing one.</summary>
public sealed class AgentJobModel
{
    public const string DefaultCategory = "[Uncategorized (Local)]";
    public const int MaximumNameLength = 128;

    private readonly Dictionary<AgentJobStepDefinition, (int Id, AgentJobStepDefinition Snapshot)> _original = [];
    private readonly List<AgentJobScheduleEntry> _removedSchedules = [];
    private readonly List<AgentJobAlertEntry> _removedAlerts = [];
    private AgentJobRecord? _record;

    public bool IsNew => _record is null;
    public Guid? JobId => _record?.JobId;
    public string OriginalName => _record?.Name ?? "";
    public AgentJobRecord? Record => _record;

    public string Name { get; set; } = "";
    public string Owner { get; set; } = "";
    public string Category { get; set; } = DefaultCategory;
    public string Description { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public List<AgentJobStepDefinition> Steps { get; } = [];
    public AgentJobStepDefinition? StartStep { get; set; }
    /// <summary>The Schedules page list: attached, picked and new schedules (P2-013 §7.4).</summary>
    public List<AgentJobScheduleEntry> Schedules { get; } = [];
    /// <summary>The Alerts page list: alerts that execute this job (P2-013 §4).</summary>
    public List<AgentJobAlertEntry> Alerts { get; } = [];
    /// <summary>Notifications page: event log level (default 2 = When the job fails; P2-013 §4).</summary>
    public int NotifyLevelEventLog { get; set; } = (int)AgentJobNotifyLevel.OnFailure;
    public int NotifyLevelEmail { get; set; }
    public string EmailOperator { get; set; } = "";
    public int NotifyLevelPage { get; set; }
    public string PageOperator { get; set; } = "";
    public int DeleteLevel { get; set; }
    public IReadOnlyList<string> Categories { get; private set; } = [DefaultCategory];
    public IReadOnlyList<string> Databases { get; private set; } = ["master"];
    public IReadOnlyList<string> CmdExecProxies { get; private set; } = [];
    public IReadOnlyList<string> Operators { get; private set; } = [];
    public bool CanAlterAlerts { get; private set; } = true;

    /// <summary>Fills the model for New Job (<paramref name="record"/> null) or Job Properties.</summary>
    public void Load(AgentJobDefaults defaults, AgentJobRecord? record)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        _record = record;
        Categories = defaults.Categories.Count > 0 ? defaults.Categories : [DefaultCategory];
        Databases = defaults.Databases.Count > 0 ? defaults.Databases : ["master"];
        CmdExecProxies = defaults.CmdExecProxies;
        Operators = defaults.Operators ?? [];
        CanAlterAlerts = defaults.CanAlterAlerts;
        Steps.Clear();
        _original.Clear();
        Schedules.Clear();
        _removedSchedules.Clear();
        Alerts.Clear();
        _removedAlerts.Clear();
        if (record is null)
        {
            Name = "";
            Owner = defaults.Owner;
            Category = DefaultCategory;
            Description = "";
            Enabled = true;
            StartStep = null;
            NotifyLevelEventLog = (int)AgentJobNotifyLevel.OnFailure;
            NotifyLevelEmail = (int)AgentJobNotifyLevel.Never;
            EmailOperator = "";
            NotifyLevelPage = (int)AgentJobNotifyLevel.Never;
            PageOperator = "";
            DeleteLevel = (int)AgentJobNotifyLevel.Never;
            return;
        }

        Name = record.Name;
        Owner = record.Owner;
        Category = string.IsNullOrEmpty(record.Category) ? DefaultCategory : record.Category;
        Description = record.Description;
        Enabled = record.Enabled;
        NotifyLevelEventLog = record.NotifyLevelEventLog;
        NotifyLevelEmail = record.NotifyLevelEmail;
        EmailOperator = record.EmailOperator;
        NotifyLevelPage = record.NotifyLevelPage;
        PageOperator = record.PageOperator;
        DeleteLevel = record.DeleteLevel;
        Schedules.AddRange(record.Schedules.Select(schedule => new AgentJobScheduleEntry(schedule, schedule, attached: true)));
        if (record.Alerts is { Count: > 0 } alerts)
            Alerts.AddRange(alerts.Select(alert => new AgentJobAlertEntry(alert, alert)));
        var ordered = record.Steps.OrderBy(step => step.Id).ToList();
        var byId = new Dictionary<int, AgentJobStepDefinition>();
        foreach (var step in ordered)
        {
            var definition = new AgentJobStepDefinition
            {
                Name = step.Name,
                Subsystem = step.Subsystem,
                Command = step.Command,
                DatabaseName = step.DatabaseName,
                DatabaseUserName = step.DatabaseUserName,
                ProxyName = step.ProxyName,
                OnSuccessAction = step.OnSuccessAction,
                OnFailAction = step.OnFailAction,
                RetryAttempts = step.RetryAttempts,
                RetryInterval = step.RetryInterval,
                OutputFileName = step.OutputFileName,
                Flags = step.Flags,
                CmdExecSuccessCode = step.CmdExecSuccessCode
            };
            byId[step.Id] = definition;
            Steps.Add(definition);
        }
        foreach (var step in ordered)
        {
            var definition = byId[step.Id];
            definition.OnSuccessStep = Target(step.OnSuccessAction, step.OnSuccessStepId);
            definition.OnFailStep = Target(step.OnFailAction, step.OnFailStepId);
            if (definition.OnSuccessAction == AgentJobStepAction.GoToStep && definition.OnSuccessStep is null)
                definition.OnSuccessAction = AgentJobStepAction.GoToNextStep;
            if (definition.OnFailAction == AgentJobStepAction.GoToStep && definition.OnFailStep is null)
                definition.OnFailAction = AgentJobStepAction.QuitWithFailure;
        }
        StartStep = byId.GetValueOrDefault(record.StartStepId) ?? Steps.FirstOrDefault();
        for (var index = 0; index < Steps.Count; index++)
            _original[Steps[index]] = (ordered[index].Id, Steps[index].Clone());

        AgentJobStepDefinition? Target(AgentJobStepAction action, int id) =>
            action == AgentJobStepAction.GoToStep ? byId.GetValueOrDefault(id) : null;
    }

    /// <summary>The step's id: its 1-based position.</summary>
    public int StepId(AgentJobStepDefinition step) => Steps.IndexOf(step) + 1;

    /// <summary>New... adds below the selected step, or at the end without a selection (P2-013 §7.3).</summary>
    public void AddStep(AgentJobStepDefinition step, int? selectedIndex)
    {
        ArgumentNullException.ThrowIfNull(step);
        Steps.Insert(selectedIndex is { } index && index >= 0 && index < Steps.Count ? index + 1 : Steps.Count, step);
        StartStep ??= Steps[0];
    }

    /// <summary>Insert... adds above the selected step, or first without a selection (P2-013 §7.3).</summary>
    public void InsertStep(AgentJobStepDefinition step, int? selectedIndex)
    {
        ArgumentNullException.ThrowIfNull(step);
        Steps.Insert(selectedIndex is { } index && index >= 0 && index < Steps.Count ? index : 0, step);
        StartStep ??= Steps[0];
    }

    /// <summary>Removes a step. Steps that went to it fall back to the default actions; the start step moves
    /// to the first step †.</summary>
    public void DeleteStep(int index)
    {
        var removed = Steps[index];
        Steps.RemoveAt(index);
        foreach (var step in Steps)
        {
            if (step.OnSuccessStep == removed)
            {
                step.OnSuccessStep = null;
                step.OnSuccessAction = AgentJobStepAction.GoToNextStep;
            }
            if (step.OnFailStep == removed)
            {
                step.OnFailStep = null;
                step.OnFailAction = AgentJobStepAction.QuitWithFailure;
            }
        }
        if (StartStep == removed)
            StartStep = Steps.FirstOrDefault();
    }

    /// <summary>Move step ↑/↓; returns the new index.</summary>
    public int MoveStep(int index, int offset)
    {
        var target = Math.Clamp(index + offset, 0, Steps.Count - 1);
        if (target == index)
            return index;
        var step = Steps[index];
        Steps.RemoveAt(index);
        Steps.Insert(target, step);
        return target;
    }

    /// <summary>New... on the Schedules page: the schedule is created and attached on OK.</summary>
    public AgentJobScheduleEntry AddSchedule(AgentJobScheduleRecord schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        var entry = new AgentJobScheduleEntry(schedule with { Id = 0, JobCount = 0 }, null, attached: false);
        Schedules.Add(entry);
        return entry;
    }

    /// <summary>Pick...: attaches an existing schedule on OK. Picking a schedule removed earlier in the dialog
    /// keeps it attached instead; one already listed is returned as it is.</summary>
    public AgentJobScheduleEntry PickSchedule(AgentJobScheduleRecord schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        if (Schedules.FirstOrDefault(entry => !entry.IsNew && entry.Schedule.Id == schedule.Id) is { } listed)
            return listed;
        var removed = _removedSchedules.FirstOrDefault(entry => entry.Schedule.Id == schedule.Id);
        if (removed is not null)
            _removedSchedules.Remove(removed);
        var entry = removed ?? new AgentJobScheduleEntry(schedule, schedule, attached: false);
        Schedules.Add(entry);
        return entry;
    }

    /// <summary>Edit...: keeps the schedule's id; OK updates only the fields that changed.</summary>
    public void EditSchedule(AgentJobScheduleEntry entry, AgentJobScheduleRecord schedule)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(schedule);
        entry.Schedule = schedule with { Id = entry.Schedule.Id, JobCount = entry.Schedule.JobCount };
    }

    /// <summary>Remove: on OK an attached schedule is detached, and deleted when no other job uses it (P2-013 #5).</summary>
    public void RemoveSchedule(AgentJobScheduleEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (Schedules.Remove(entry) && entry.IsAttached)
            _removedSchedules.Add(entry);
    }

    /// <summary>Add... on the Alerts page: creates the alert bound to this job on OK.</summary>
    public AgentJobAlertEntry AddAlert(AgentAlertDefinition alert)
    {
        ArgumentNullException.ThrowIfNull(alert);
        var entry = new AgentJobAlertEntry(alert, original: null);
        Alerts.Add(entry);
        return entry;
    }

    /// <summary>Edit... on the Alerts page: updates the staged alert; OK emits <c>sp_update_alert</c> and
    /// notification changes.</summary>
    public void EditAlert(AgentJobAlertEntry entry, AgentAlertDefinition alert)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(alert);
        entry.Alert = alert;
    }

    /// <summary>Remove on the Alerts page: dissociates an existing alert from the job on OK, or drops a
    /// newly added one.</summary>
    public void RemoveAlert(AgentJobAlertEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (Alerts.Remove(entry) && !entry.IsNew)
            _removedAlerts.Add(entry);
    }

    /// <summary>True when <paramref name="name"/> is not already used by another alert in this job's list.</summary>
    public bool IsAlertNameAvailable(string name, AgentJobAlertEntry? except) =>
        !Alerts.Any(entry => entry != except && string.Equals(entry.Alert.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>True when <paramref name="name"/> is free among the other steps (case-insensitive, as msdb compares).</summary>
    public bool IsStepNameAvailable(string name, AgentJobStepDefinition? except) =>
        !Steps.Any(step => step != except && string.Equals(step.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Null when General fields are valid; otherwise the App resource key of the problem.</summary>
    public string? ValidateGeneral()
    {
        if (string.IsNullOrWhiteSpace(Name))
            return "AgentJobNameRequired";
        if (Name.Trim().Length > MaximumNameLength)
            return "AgentJobNameTooLong";
        if (string.IsNullOrWhiteSpace(Owner))
            return "AgentJobOwnerRequired";
        return null;
    }

    /// <summary>Null when Notifications fields are valid; otherwise the App resource key of the problem.</summary>
    public string? ValidateNotifications()
    {
        if (NotifyLevelEmail != 0 && string.IsNullOrWhiteSpace(EmailOperator))
            return "AgentJobEmailOperatorRequired";
        if (NotifyLevelPage != 0 && string.IsNullOrWhiteSpace(PageOperator))
            return "AgentJobPageOperatorRequired";
        return null;
    }

    /// <summary>Null when OK may run; otherwise the App resource key of the problem.</summary>
    public string? Validate() => ValidateGeneral() ?? ValidateNotifications();

    /// <summary>True when OK has something to do.</summary>
    public bool HasChanges => IsNew || !string.IsNullOrEmpty(BuildAlterBody());

    /// <summary>The script OK runs (and Script shows) for the current state.</summary>
    public string BuildScript() => IsNew ? BuildCreateScript(copySchedules: false) : Wrap(BuildAlterBody());

    /// <summary>The CREATE script for the current state: <c>sp_add_job</c>, its steps, the start step, the
    /// schedules and <c>sp_add_jobserver</c> (P2-013 #10). Script Job as writes a fresh copy of every schedule
    /// (<c>sp_add_schedule</c> + <c>sp_attach_schedule</c>); New Job's OK (<paramref name="copySchedules"/> false)
    /// attaches picked schedules by id instead.</summary>
    public string BuildCreateScript(bool copySchedules = true)
    {
        var body = new StringBuilder();
        body.AppendLine("DECLARE @jobId uniqueidentifier;");
        Exec(body, "sp_add_job",
            ("job_name", Text(Name.Trim())),
            ("enabled", Bit(Enabled)),
            ("notify_level_eventlog", Number(NotifyLevelEventLog)),
            ("notify_level_email", Number(NotifyLevelEmail)),
            ("notify_level_page", Number(NotifyLevelPage)),
            ("delete_level", Number(DeleteLevel)),
            ("description", Text(Description)),
            ("category_name", Text(Category)),
            ("owner_login_name", Text(Owner.Trim())),
            ("notify_email_operator_name", NotifyLevelEmail != 0 && !string.IsNullOrWhiteSpace(EmailOperator) ? Text(EmailOperator.Trim()) : null),
            ("notify_page_operator_name", NotifyLevelPage != 0 && !string.IsNullOrWhiteSpace(PageOperator) ? Text(PageOperator.Trim()) : null),
            ("job_id", "@jobId OUTPUT"));
        foreach (var step in Steps)
            AddStepStatement(body, step, StepId(step), withTargets: true);
        if (StartStep is { } start && StepId(start) != 1)
            Exec(body, "sp_update_job", ("job_id", "@jobId"), ("start_step_id", Number(StepId(start))));
        AddScheduleStatements(body, "@jobId", copySchedules);
        Exec(body, "sp_add_jobserver", ("job_id", "@jobId"), ("server_name", "N'(local)'"));
        if (!copySchedules)
            AddAlertStatements(body, "@jobId");
        return Wrap(body.ToString());
    }

    private void AddAlertStatements(StringBuilder body, string jobReference)
    {
        foreach (var removed in _removedAlerts)
            body.Append(AgentAlerts.BuildDetachJobScript(removed.Original!.Name));
        foreach (var entry in Alerts)
        {
            var script = AgentAlerts.BuildScript(entry.Original, entry.Alert, jobIdExpression: jobReference);
            if (!string.IsNullOrEmpty(script))
                body.Append(script);
        }
    }

    /// <summary>The Schedules page's changes (P2-013 §7.4): removed schedules are detached with
    /// <c>@delete_unused_schedule = 1</c>, so msdb deletes one only when no other job uses it; new schedules
    /// (and, with <paramref name="copy"/>, every schedule) are added and attached; picked schedules are attached;
    /// edited ones are updated with the fields that changed.</summary>
    private void AddScheduleStatements(StringBuilder body, string job, bool copy)
    {
        foreach (var removed in _removedSchedules)
        {
            Exec(body, "sp_detach_schedule", ("job_id", job), ("schedule_id", Number(removed.Schedule.Id)),
                ("delete_unused_schedule", "1"));
        }
        if (Schedules.Any(entry => copy || entry.IsNew))
            body.AppendLine("DECLARE @scheduleId int;");
        foreach (var entry in Schedules)
        {
            var schedule = entry.Schedule;
            if (copy || entry.IsNew)
            {
                Exec(body, "sp_add_schedule",
                    ("schedule_name", Text(schedule.Name)),
                    ("enabled", Bit(schedule.Enabled)),
                    ("freq_type", Number(schedule.FreqType)),
                    ("freq_interval", Number(schedule.FreqInterval)),
                    ("freq_subday_type", Number(schedule.FreqSubdayType)),
                    ("freq_subday_interval", Number(schedule.FreqSubdayInterval)),
                    ("freq_relative_interval", Number(schedule.FreqRelativeInterval)),
                    ("freq_recurrence_factor", Number(schedule.FreqRecurrenceFactor)),
                    ("active_start_date", Number(schedule.ActiveStartDate)),
                    ("active_end_date", Number(schedule.ActiveEndDate)),
                    ("active_start_time", Number(schedule.ActiveStartTime)),
                    ("active_end_time", Number(schedule.ActiveEndTime)),
                    ("schedule_id", "@scheduleId OUTPUT"));
                Exec(body, "sp_attach_schedule", ("job_id", job), ("schedule_id", "@scheduleId"));
                continue;
            }
            var changes = ChangedScheduleFields(entry.Original!, schedule);
            if (changes.Count > 0)
                Exec(body, "sp_update_schedule", [("schedule_id", Number(schedule.Id)), .. changes]);
            if (!entry.IsAttached)
                Exec(body, "sp_attach_schedule", ("job_id", job), ("schedule_id", Number(schedule.Id)));
        }
    }

    /// <summary>The fields Edit... changed. The stored row is compared as the dialog would write it, so fields
    /// a schedule type ignores (and msdb kept) are not rewritten when they were not edited.</summary>
    private static List<(string, string?)> ChangedScheduleFields(AgentJobScheduleRecord stored, AgentJobScheduleRecord edited)
    {
        var changes = new List<(string, string?)>();
        if (edited with { JobCount = stored.JobCount } == stored)
            return changes;
        var before = AgentScheduleDefinition.FromRecord(stored, DateOnly.FromDateTime(DateTime.Today)).ToRecord(stored.Id);
        if (!string.Equals(stored.Name, edited.Name, StringComparison.Ordinal))
            changes.Add(("new_name", Text(edited.Name)));
        if (stored.Enabled != edited.Enabled)
            changes.Add(("enabled", Bit(edited.Enabled)));
        Compare("freq_type", before.FreqType, edited.FreqType);
        Compare("freq_interval", before.FreqInterval, edited.FreqInterval);
        Compare("freq_subday_type", before.FreqSubdayType, edited.FreqSubdayType);
        Compare("freq_subday_interval", before.FreqSubdayInterval, edited.FreqSubdayInterval);
        Compare("freq_relative_interval", before.FreqRelativeInterval, edited.FreqRelativeInterval);
        Compare("freq_recurrence_factor", before.FreqRecurrenceFactor, edited.FreqRecurrenceFactor);
        Compare("active_start_date", before.ActiveStartDate, edited.ActiveStartDate);
        Compare("active_end_date", before.ActiveEndDate, edited.ActiveEndDate);
        Compare("active_start_time", before.ActiveStartTime, edited.ActiveStartTime);
        Compare("active_end_time", before.ActiveEndTime, edited.ActiveEndTime);
        return changes;

        void Compare(string parameter, int old, int value)
        {
            if (old != value)
                changes.Add((parameter, Number(value)));
        }
    }

    /// <summary>Script Job as ▸ DROP To.</summary>
    public static string BuildDropScript(string jobName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        var body = new StringBuilder();
        Exec(body, "sp_delete_job", ("job_name", Text(jobName)), ("delete_unused_schedule", "1"));
        return body.ToString();
    }

    /// <summary>Only the changes against the loaded job, or empty when nothing changed. Steps are diffed so
    /// unchanged steps keep their output logs: removed (and moved) steps are deleted from the highest id
    /// down, kept steps are updated, new steps are inserted at their final ids, and go-to targets and the
    /// start step are set last, once every id is final.</summary>
    private string BuildAlterBody()
    {
        var record = _record!;
        var body = new StringBuilder();
        var job = $"N'{record.JobId:D}'";

        var general = new List<(string, string?)>();
        if (!string.Equals(Name.Trim(), record.Name, StringComparison.Ordinal))
            general.Add(("new_name", Text(Name.Trim())));
        if (Enabled != record.Enabled)
            general.Add(("enabled", Bit(Enabled)));
        if (!string.Equals(Description, record.Description, StringComparison.Ordinal))
            general.Add(("description", Text(Description)));
        if (!string.Equals(Category, string.IsNullOrEmpty(record.Category) ? DefaultCategory : record.Category, StringComparison.Ordinal))
            general.Add(("category_name", Text(Category)));
        if (!string.Equals(Owner.Trim(), record.Owner, StringComparison.Ordinal))
            general.Add(("owner_login_name", Text(Owner.Trim())));
        if (NotifyLevelEventLog != record.NotifyLevelEventLog)
            general.Add(("notify_level_eventlog", Number(NotifyLevelEventLog)));
        if (NotifyLevelEmail != record.NotifyLevelEmail)
        {
            general.Add(("notify_level_email", Number(NotifyLevelEmail)));
            if (NotifyLevelEmail != 0)
                general.Add(("notify_email_operator_name", Text(EmailOperator.Trim())));
        }
        else if (NotifyLevelEmail != 0 && !string.Equals(EmailOperator.Trim(), record.EmailOperator, StringComparison.Ordinal))
        {
            general.Add(("notify_email_operator_name", Text(EmailOperator.Trim())));
        }
        if (NotifyLevelPage != record.NotifyLevelPage)
        {
            general.Add(("notify_level_page", Number(NotifyLevelPage)));
            if (NotifyLevelPage != 0)
                general.Add(("notify_page_operator_name", Text(PageOperator.Trim())));
        }
        else if (NotifyLevelPage != 0 && !string.Equals(PageOperator.Trim(), record.PageOperator, StringComparison.Ordinal))
        {
            general.Add(("notify_page_operator_name", Text(PageOperator.Trim())));
        }
        if (DeleteLevel != record.DeleteLevel)
            general.Add(("delete_level", Number(DeleteLevel)));
        if (general.Count > 0)
            Exec(body, "sp_update_job", [("job_id", job), .. general]);

        // Kept steps whose relative order did not change stay in place; the rest are removed and added again.
        var survivors = StableSurvivors();
        var removedIds = _original.Where(pair => !survivors.Contains(pair.Key)).Select(pair => pair.Value.Id)
            .OrderDescending().ToList();
        foreach (var id in removedIds)
            Exec(body, "sp_delete_jobstep", ("job_id", job), ("step_id", Number(id)));

        var structureChanged = removedIds.Count > 0 || Steps.Any(step => !survivors.Contains(step));
        var compacted = 0;
        foreach (var step in Steps.Where(survivors.Contains))
        {
            compacted++;
            var changes = ChangedFields(_original[step].Snapshot, step);
            if (changes.Count > 0)
                Exec(body, "sp_update_jobstep", [("job_id", job), ("step_id", Number(compacted)), .. changes]);
        }
        foreach (var step in Steps.Where(step => !survivors.Contains(step)))
            AddStepStatement(body, step, StepId(step), withTargets: false, jobReference: job);
        foreach (var step in Steps)
        {
            var original = survivors.Contains(step) ? _original[step].Snapshot : null;
            var targets = new List<(string, string?)>();
            if (NeedsTarget(step.OnSuccessAction, step.OnSuccessStep, original?.OnSuccessAction, original?.OnSuccessStep, original is null))
            {
                targets.Add(("on_success_action", Number((int)step.OnSuccessAction)));
                targets.Add(("on_success_step_id", Number(TargetId(step.OnSuccessAction, step.OnSuccessStep))));
            }
            if (NeedsTarget(step.OnFailAction, step.OnFailStep, original?.OnFailAction, original?.OnFailStep, original is null))
            {
                targets.Add(("on_fail_action", Number((int)step.OnFailAction)));
                targets.Add(("on_fail_step_id", Number(TargetId(step.OnFailAction, step.OnFailStep))));
            }
            if (targets.Count > 0)
                Exec(body, "sp_update_jobstep", [("job_id", job), ("step_id", Number(StepId(step))), .. targets]);
        }

        var startId = StartStep is { } start ? StepId(start) : 1;
        if (Steps.Count > 0 && (structureChanged || startId != record.StartStepId))
            Exec(body, "sp_update_job", ("job_id", job), ("start_step_id", Number(startId)));
        AddScheduleStatements(body, job, copy: false);
        AddAlertStatements(body, job);
        return body.ToString();

        bool NeedsTarget(AgentJobStepAction action, AgentJobStepDefinition? target, AgentJobStepAction? oldAction,
            AgentJobStepDefinition? oldTarget, bool added)
        {
            if (added)
                return action == AgentJobStepAction.GoToStep;
            if (action != oldAction)
                return true;
            // A go-to target is re-set when it changed, or when ids moved under it.
            return action == AgentJobStepAction.GoToStep && (target != oldTarget || structureChanged);
        }
    }

    /// <summary>The original steps still in the list whose relative order is unchanged: the longest run of
    /// kept steps whose original ids increase along the final order.</summary>
    private HashSet<AgentJobStepDefinition> StableSurvivors()
    {
        var kept = Steps.Where(_original.ContainsKey).ToList();
        var ids = kept.Select(step => _original[step].Id).ToList();
        var length = new int[ids.Count];
        var previous = new int[ids.Count];
        var best = -1;
        for (var i = 0; i < ids.Count; i++)
        {
            length[i] = 1;
            previous[i] = -1;
            for (var j = 0; j < i; j++)
            {
                if (ids[j] < ids[i] && length[j] + 1 > length[i])
                {
                    length[i] = length[j] + 1;
                    previous[i] = j;
                }
            }
            if (best < 0 || length[i] > length[best])
                best = i;
        }
        var result = new HashSet<AgentJobStepDefinition>();
        for (var i = best; i >= 0; i = previous[i])
            result.Add(kept[i]);
        return result;
    }

    private static List<(string, string?)> ChangedFields(AgentJobStepDefinition before, AgentJobStepDefinition after)
    {
        var changes = new List<(string, string?)>();
        Compare("step_name", before.Name, after.Name.Trim());
        Compare("subsystem", before.Subsystem, after.Subsystem);
        Compare("command", before.Command, after.Command);
        Compare("database_name", before.DatabaseName, after.DatabaseName);
        Compare("database_user_name", before.DatabaseUserName, after.DatabaseUserName);
        if (!string.Equals(before.ProxyName, after.ProxyName, StringComparison.Ordinal))
            changes.Add(("proxy_name", string.IsNullOrEmpty(after.ProxyName) ? "N''" : Text(after.ProxyName)));
        Compare("output_file_name", before.OutputFileName, after.OutputFileName);
        if (before.RetryAttempts != after.RetryAttempts)
            changes.Add(("retry_attempts", Number(after.RetryAttempts)));
        if (before.RetryInterval != after.RetryInterval)
            changes.Add(("retry_interval", Number(after.RetryInterval)));
        if (before.Flags != after.Flags)
            changes.Add(("flags", Number((int)after.Flags)));
        if (before.CmdExecSuccessCode != after.CmdExecSuccessCode)
            changes.Add(("cmdexec_success_code", Number(after.CmdExecSuccessCode)));
        return changes;

        void Compare(string parameter, string old, string value)
        {
            if (!string.Equals(old, value, StringComparison.Ordinal))
                changes.Add((parameter, Text(value)));
        }
    }

    private void AddStepStatement(StringBuilder body, AgentJobStepDefinition step, int id, bool withTargets,
        string jobReference = "@jobId")
    {
        var success = withTargets || step.OnSuccessAction != AgentJobStepAction.GoToStep
            ? step.OnSuccessAction : AgentJobStepAction.GoToNextStep;
        var fail = withTargets || step.OnFailAction != AgentJobStepAction.GoToStep
            ? step.OnFailAction : AgentJobStepAction.QuitWithFailure;
        var tsql = step.IsTSql;
        Exec(body, "sp_add_jobstep",
            ("job_id", jobReference),
            ("step_name", Text(step.Name.Trim())),
            ("step_id", Number(id)),
            ("subsystem", Text(step.Subsystem)),
            ("command", Text(step.Command)),
            ("database_name", tsql && !string.IsNullOrEmpty(step.DatabaseName) ? Text(step.DatabaseName) : null),
            ("database_user_name", tsql && !string.IsNullOrEmpty(step.DatabaseUserName) ? Text(step.DatabaseUserName) : null),
            ("proxy_name", !tsql && !string.IsNullOrEmpty(step.ProxyName) ? Text(step.ProxyName) : null),
            ("cmdexec_success_code", !tsql ? Number(step.CmdExecSuccessCode) : null),
            ("on_success_action", Number((int)success)),
            ("on_success_step_id", Number(success == AgentJobStepAction.GoToStep ? TargetId(success, step.OnSuccessStep) : 0)),
            ("on_fail_action", Number((int)fail)),
            ("on_fail_step_id", Number(fail == AgentJobStepAction.GoToStep ? TargetId(fail, step.OnFailStep) : 0)),
            ("retry_attempts", Number(step.RetryAttempts)),
            ("retry_interval", Number(step.RetryInterval)),
            ("output_file_name", string.IsNullOrEmpty(step.OutputFileName) ? null : Text(step.OutputFileName)),
            ("flags", Number((int)step.Flags)));
    }

    private int TargetId(AgentJobStepAction action, AgentJobStepDefinition? target) =>
        action == AgentJobStepAction.GoToStep && target is not null && Steps.Contains(target) ? StepId(target) : 0;

    private static void Exec(StringBuilder body, string procedure, params (string Name, string? Value)[] parameters)
    {
        var present = parameters.Where(parameter => parameter.Value is not null).ToList();
        body.Append("EXEC msdb.dbo.").Append(procedure);
        for (var index = 0; index < present.Count; index++)
        {
            body.Append(index == 0 ? " " : ",\n    ");
            body.Append('@').Append(present[index].Name).Append(" = ").Append(present[index].Value);
        }
        body.AppendLine(";");
    }

    /// <summary>All changes in one transaction: an error in any Agent procedure rolls back the rest.</summary>
    private static string Wrap(string body) => string.IsNullOrEmpty(body) ? "" :
        "SET XACT_ABORT ON;\nBEGIN TRY\nBEGIN TRANSACTION;\n" + body + "COMMIT TRANSACTION;\nEND TRY\nBEGIN CATCH\n" +
        "IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;\nTHROW;\nEND CATCH;\n";

    private static string Text(string value) => $"N'{value.Replace("'", "''", StringComparison.Ordinal)}'";

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Bit(bool value) => value ? "1" : "0";
}

/// <summary>The Job Properties dialog's dedicated connection (P2-013 §4, §9).</summary>
public interface IAgentJobSession : IAsyncDisposable
{
    Task<AgentJobDefaults> LoadDefaultsAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads a job with its steps and schedules, or null when it no longer exists.</summary>
    Task<AgentJobRecord?> LoadJobAsync(string jobName, CancellationToken cancellationToken = default);

    /// <summary>Pick Schedule for Job: the schedules owned by <paramref name="owner"/>, with how many jobs use
    /// each (P2-013 §4).</summary>
    Task<IReadOnlyList<AgentJobScheduleRecord>> LoadOwnerSchedulesAsync(string owner, CancellationToken cancellationToken = default);

    /// <summary>Alert dialog choices (databases, jobs, operators and performance counters) for Alerts ▸ Add.../Edit....</summary>
    Task<AgentAlertCatalog> LoadAlertCatalogAsync(CancellationToken cancellationToken = default);

    /// <summary>Runs the script OK built.</summary>
    Task ExecuteAsync(string script, CancellationToken cancellationToken = default);

    /// <summary>Parse in the step dialog: null when the T-SQL command parses, otherwise the error text.</summary>
    Task<string?> ParseAsync(string command, CancellationToken cancellationToken = default);
}
