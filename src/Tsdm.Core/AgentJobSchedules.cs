using System.Globalization;

namespace Tsdm.Core;

/// <summary>Job Schedule Properties ▸ Schedule type, in the order the dialog lists them (P2-013 §4).</summary>
public enum AgentScheduleType
{
    AgentStart,
    Idle,
    Recurring,
    OneTime
}

/// <summary>Frequency ▸ Occurs for a recurring schedule.</summary>
public enum AgentScheduleFrequency
{
    Daily,
    Weekly,
    Monthly
}

/// <summary>Daily frequency unit (<c>freq_subday_type</c>).</summary>
public enum AgentScheduleSubdayUnit
{
    Once = 1,
    Seconds = 2,
    Minutes = 4,
    Hours = 8
}

/// <summary>Days of a weekly schedule (<c>freq_interval</c> bits for <c>freq_type = 8</c>).</summary>
[Flags]
public enum AgentScheduleDays
{
    None = 0,
    Sunday = 1,
    Monday = 2,
    Tuesday = 4,
    Wednesday = 8,
    Thursday = 16,
    Friday = 32,
    Saturday = 64
}

/// <summary>Which occurrence of the day a relative monthly schedule uses (<c>freq_relative_interval</c>).</summary>
public enum AgentScheduleOrdinal
{
    First = 1,
    Second = 2,
    Third = 4,
    Fourth = 8,
    Last = 16
}

/// <summary>The day a relative monthly schedule uses (<c>freq_interval</c> for <c>freq_type = 32</c>).</summary>
public enum AgentScheduleRelativeDay
{
    Sunday = 1,
    Monday = 2,
    Tuesday = 3,
    Wednesday = 4,
    Thursday = 5,
    Friday = 6,
    Saturday = 7,
    Day = 8,
    Weekday = 9,
    WeekendDay = 10
}

/// <summary>msdb's schedule encoding (<c>sysschedules</c>; P2-013 §4, §9).</summary>
public static class AgentScheduleCodes
{
    public const int OneTime = 1;
    public const int Daily = 4;
    public const int Weekly = 8;
    public const int Monthly = 16;
    public const int MonthlyRelative = 32;
    public const int AgentStart = 64;
    public const int Idle = 128;
    public const int NoEndDate = 99991231;
    public const int EndOfDay = 235959;

    public static int Date(DateOnly date) => date.Year * 10000 + date.Month * 100 + date.Day;

    public static int Time(TimeSpan time) => time.Hours * 10000 + time.Minutes * 100 + time.Seconds;

    /// <summary>A <c>yyyymmdd</c> value as a date; values msdb cannot hold fall back to <paramref name="fallback"/>.</summary>
    public static DateOnly Date(int value, DateOnly fallback) =>
        value / 10000 is >= 1 and <= 9999 && value / 100 % 100 is >= 1 and <= 12 && value % 100 >= 1 &&
        value % 100 <= DateTime.DaysInMonth(value / 10000, value / 100 % 100)
            ? new DateOnly(value / 10000, value / 100 % 100, value % 100)
            : fallback;

    /// <summary>A <c>hhmmss</c> value as a time of day.</summary>
    public static TimeSpan Time(int value) =>
        new(Math.Clamp(value / 10000, 0, 23), Math.Clamp(value / 100 % 100, 0, 59), Math.Clamp(value % 100, 0, 59));
}

/// <summary>The fields of Job Schedule Properties (P2-013 §4). Converts to and from a <c>sysschedules</c> row.</summary>
public sealed class AgentScheduleDefinition
{
    public const int MaximumNameLength = 128;

    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public AgentScheduleType Type { get; set; } = AgentScheduleType.Recurring;

    /// <summary>One time ▸ Date and Time.</summary>
    public DateOnly OneTimeDate { get; set; }
    public TimeSpan OneTimeTime { get; set; }

    public AgentScheduleFrequency Frequency { get; set; } = AgentScheduleFrequency.Weekly;

    /// <summary>Daily ▸ Recurs every <c>n</c> day(s).</summary>
    public int DailyInterval { get; set; } = 1;

    /// <summary>Weekly ▸ Recurs every <c>n</c> week(s) on the checked days.</summary>
    public int WeeklyInterval { get; set; } = 1;
    public AgentScheduleDays WeekDays { get; set; }

    /// <summary>Monthly: <c>Day n of every m month(s)</c>, or (relative) <c>The first Monday of every m month(s)</c>.</summary>
    public bool MonthlyRelative { get; set; }
    public int MonthDay { get; set; } = 1;
    public int MonthInterval { get; set; } = 1;
    public AgentScheduleOrdinal RelativeOrdinal { get; set; } = AgentScheduleOrdinal.First;
    public AgentScheduleRelativeDay RelativeDay { get; set; } = AgentScheduleRelativeDay.Monday;
    public int RelativeMonthInterval { get; set; } = 1;

    /// <summary>Daily frequency: <c>Occurs once at</c> (<see cref="AgentScheduleSubdayUnit.Once"/>) or every
    /// <c>n</c> hours / minutes / seconds between <see cref="StartTime"/> and <see cref="EndTime"/>.</summary>
    public AgentScheduleSubdayUnit SubdayUnit { get; set; } = AgentScheduleSubdayUnit.Once;
    public int SubdayInterval { get; set; } = 1;
    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; } = new(23, 59, 59);

    /// <summary>Duration: Start date and the optional End date (null = No end date).</summary>
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }

    /// <summary>New Job Schedule: recurring, weekly on <paramref name="today"/>'s weekday at midnight, starting
    /// today with no end date †.</summary>
    public static AgentScheduleDefinition CreateDefault(DateOnly today) => new()
    {
        OneTimeDate = today,
        StartDate = today,
        WeekDays = Day(today.DayOfWeek)
    };

    public static AgentScheduleDays Day(DayOfWeek day) => (AgentScheduleDays)(1 << (int)day);

    public AgentScheduleDefinition Clone() => (AgentScheduleDefinition)MemberwiseClone();

    /// <summary>Reads a stored schedule; unknown frequency codes read as a weekly schedule with no day.</summary>
    public static AgentScheduleDefinition FromRecord(AgentJobScheduleRecord record, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(record);
        var start = AgentScheduleCodes.Date(record.ActiveStartDate, today);
        var definition = CreateDefault(start);
        definition.Name = record.Name;
        definition.Enabled = record.Enabled;
        definition.WeekDays = AgentScheduleDays.None;
        definition.OneTimeTime = AgentScheduleCodes.Time(record.ActiveStartTime);
        definition.StartTime = definition.OneTimeTime;
        definition.EndTime = AgentScheduleCodes.Time(record.ActiveEndTime);
        definition.EndDate = record.ActiveEndDate is AgentScheduleCodes.NoEndDate or <= 0
            ? null : AgentScheduleCodes.Date(record.ActiveEndDate, start);
        if (Enum.IsDefined((AgentScheduleSubdayUnit)record.FreqSubdayType))
            definition.SubdayUnit = (AgentScheduleSubdayUnit)record.FreqSubdayType;
        if (definition.SubdayUnit != AgentScheduleSubdayUnit.Once)
            definition.SubdayInterval = Math.Max(1, record.FreqSubdayInterval);
        var factor = Math.Max(1, record.FreqRecurrenceFactor);
        switch (record.FreqType)
        {
            case AgentScheduleCodes.AgentStart:
                definition.Type = AgentScheduleType.AgentStart;
                break;
            case AgentScheduleCodes.Idle:
                definition.Type = AgentScheduleType.Idle;
                break;
            case AgentScheduleCodes.OneTime:
                definition.Type = AgentScheduleType.OneTime;
                break;
            case AgentScheduleCodes.Daily:
                definition.Frequency = AgentScheduleFrequency.Daily;
                definition.DailyInterval = Math.Max(1, record.FreqInterval);
                break;
            case AgentScheduleCodes.Monthly:
                definition.Frequency = AgentScheduleFrequency.Monthly;
                definition.MonthDay = Math.Clamp(record.FreqInterval, 1, 31);
                definition.MonthInterval = factor;
                break;
            case AgentScheduleCodes.MonthlyRelative:
                definition.Frequency = AgentScheduleFrequency.Monthly;
                definition.MonthlyRelative = true;
                if (Enum.IsDefined((AgentScheduleOrdinal)record.FreqRelativeInterval))
                    definition.RelativeOrdinal = (AgentScheduleOrdinal)record.FreqRelativeInterval;
                if (Enum.IsDefined((AgentScheduleRelativeDay)record.FreqInterval))
                    definition.RelativeDay = (AgentScheduleRelativeDay)record.FreqInterval;
                definition.RelativeMonthInterval = factor;
                break;
            default:
                definition.Frequency = AgentScheduleFrequency.Weekly;
                definition.WeekDays = (AgentScheduleDays)(record.FreqInterval & 127);
                definition.WeeklyInterval = factor;
                break;
        }
        return definition;
    }

    /// <summary>The <c>sysschedules</c> row for these fields. Fields the type does not use are zero, as
    /// <c>sp_add_schedule</c> expects.</summary>
    public AgentJobScheduleRecord ToRecord(int id = 0, int jobCount = 0)
    {
        var (type, interval, relative, factor) = Type switch
        {
            AgentScheduleType.AgentStart => (AgentScheduleCodes.AgentStart, 0, 0, 0),
            AgentScheduleType.Idle => (AgentScheduleCodes.Idle, 0, 0, 0),
            AgentScheduleType.OneTime => (AgentScheduleCodes.OneTime, 0, 0, 0),
            _ => Frequency switch
            {
                AgentScheduleFrequency.Daily => (AgentScheduleCodes.Daily, DailyInterval, 0, 0),
                AgentScheduleFrequency.Monthly when MonthlyRelative =>
                    (AgentScheduleCodes.MonthlyRelative, (int)RelativeDay, (int)RelativeOrdinal, RelativeMonthInterval),
                AgentScheduleFrequency.Monthly => (AgentScheduleCodes.Monthly, MonthDay, 0, MonthInterval),
                _ => (AgentScheduleCodes.Weekly, (int)WeekDays, 0, WeeklyInterval)
            }
        };
        var recurring = Type == AgentScheduleType.Recurring;
        var oneTime = Type == AgentScheduleType.OneTime;
        var subday = recurring ? SubdayUnit : AgentScheduleSubdayUnit.Once;
        var startDate = oneTime ? OneTimeDate : StartDate;
        var startTime = oneTime ? OneTimeTime : recurring ? StartTime : TimeSpan.Zero;
        return new AgentJobScheduleRecord(
            id,
            Name.Trim(),
            Enabled,
            type,
            interval,
            recurring ? (int)subday : 0,
            subday == AgentScheduleSubdayUnit.Once ? 0 : SubdayInterval,
            relative,
            factor,
            AgentScheduleCodes.Date(startDate),
            recurring && EndDate is { } end ? AgentScheduleCodes.Date(end) : AgentScheduleCodes.NoEndDate,
            AgentScheduleCodes.Time(startTime),
            recurring && subday != AgentScheduleSubdayUnit.Once ? AgentScheduleCodes.Time(EndTime) : AgentScheduleCodes.EndOfDay,
            jobCount);
    }

    /// <summary>Null when OK may close the dialog; otherwise the Core resource key of the problem.</summary>
    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(Name))
            return "AgentScheduleNameRequired";
        if (Name.Trim().Length > MaximumNameLength)
            return "AgentScheduleNameTooLong";
        if (Type != AgentScheduleType.Recurring)
            return null;
        if (Frequency == AgentScheduleFrequency.Weekly && WeekDays == AgentScheduleDays.None)
            return "AgentScheduleWeekDayRequired";
        if (EndDate is { } end && end < StartDate)
            return "AgentScheduleEndBeforeStart";
        if (SubdayUnit != AgentScheduleSubdayUnit.Once && EndTime <= StartTime)
            return "AgentScheduleEndTimeBeforeStart";
        return null;
    }
}

/// <summary>The schedule summary (Job Schedule Properties ▸ Summary and the Schedules page Description column;
/// P2-013 §4, #3).</summary>
public static class AgentScheduleDescription
{
    private static readonly AgentScheduleDays[] WeekOrder =
    [
        AgentScheduleDays.Monday, AgentScheduleDays.Tuesday, AgentScheduleDays.Wednesday, AgentScheduleDays.Thursday,
        AgentScheduleDays.Friday, AgentScheduleDays.Saturday, AgentScheduleDays.Sunday
    ];

    public static string Describe(Localizer language, AgentJobScheduleRecord record)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(record);
        var definition = AgentScheduleDefinition.FromRecord(record, DateOnly.FromDateTime(DateTime.Today));
        switch (definition.Type)
        {
            case AgentScheduleType.AgentStart:
                return language["AgentScheduleSummaryAgentStart"];
            case AgentScheduleType.Idle:
                return language["AgentScheduleSummaryIdle"];
            case AgentScheduleType.OneTime:
                return language.Format("AgentScheduleSummaryOneTime", Date(language, definition.OneTimeDate),
                    Time(definition.OneTimeTime));
        }

        var recurrence = definition.Frequency switch
        {
            AgentScheduleFrequency.Daily => Every(language, definition.DailyInterval, "AgentScheduleSummaryDaily",
                "AgentScheduleSummaryEveryDays"),
            AgentScheduleFrequency.Monthly when definition.MonthlyRelative => language.Format(
                definition.RelativeMonthInterval == 1 ? "AgentScheduleSummaryMonthlyRelative" : "AgentScheduleSummaryEveryMonthsRelative",
                definition.RelativeMonthInterval, language[OrdinalKey(definition.RelativeOrdinal)],
                language[RelativeDayKey(definition.RelativeDay)]),
            AgentScheduleFrequency.Monthly => language.Format(
                definition.MonthInterval == 1 ? "AgentScheduleSummaryMonthly" : "AgentScheduleSummaryEveryMonths",
                definition.MonthInterval, definition.MonthDay),
            _ => language.Format(
                definition.WeeklyInterval == 1 ? "AgentScheduleSummaryWeekly" : "AgentScheduleSummaryEveryWeeks",
                definition.WeeklyInterval, Days(language, definition.WeekDays))
        };
        var daily = definition.SubdayUnit == AgentScheduleSubdayUnit.Once
            ? language.Format("AgentScheduleSummaryAt", Time(definition.StartTime))
            : language.Format(SubdayKey(definition.SubdayUnit), definition.SubdayInterval, Time(definition.StartTime),
                Time(definition.EndTime));
        var duration = definition.EndDate is { } end
            ? language.Format("AgentScheduleSummaryBetween", Date(language, definition.StartDate), Date(language, end))
            : language.Format("AgentScheduleSummaryStarting", Date(language, definition.StartDate));
        return language.Format("AgentScheduleSummaryRecurring", recurrence, daily, duration);
    }

    /// <summary>The Core resource key for a weekday name, e.g. <c>AgentScheduleDayMonday</c>.</summary>
    public static string DayKey(AgentScheduleDays day) => "AgentScheduleDay" + day.ToString();

    public static string OrdinalKey(AgentScheduleOrdinal ordinal) => "AgentScheduleOrdinal" + ordinal.ToString();

    public static string RelativeDayKey(AgentScheduleRelativeDay day) => day switch
    {
        AgentScheduleRelativeDay.Day => "AgentScheduleRelativeDay",
        AgentScheduleRelativeDay.Weekday => "AgentScheduleRelativeWeekday",
        AgentScheduleRelativeDay.WeekendDay => "AgentScheduleRelativeWeekendDay",
        _ => DayKey(Enum.Parse<AgentScheduleDays>(day.ToString()))
    };

    /// <summary>The weekdays Monday first, as the dialog lists them.</summary>
    public static IReadOnlyList<AgentScheduleDays> WeekDays => WeekOrder;

    private static string Every(Localizer language, int interval, string one, string many) =>
        interval == 1 ? language[one] : language.Format(many, interval);

    private static string Days(Localizer language, AgentScheduleDays days) =>
        string.Join(language["AgentScheduleSummaryDaySeparator"],
            WeekOrder.Where(day => days.HasFlag(day)).Select(day => language[DayKey(day)]));

    private static string SubdayKey(AgentScheduleSubdayUnit unit) => unit switch
    {
        AgentScheduleSubdayUnit.Hours => "AgentScheduleSummaryEveryHours",
        AgentScheduleSubdayUnit.Minutes => "AgentScheduleSummaryEveryMinutes",
        _ => "AgentScheduleSummaryEverySeconds"
    };

    /// <summary>Times read as 24-hour <c>HH:mm:ss</c>, as msdb stores them.</summary>
    public static string Time(TimeSpan time) => time.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);

    public static string Date(Localizer language, DateOnly date) => date.ToString("d", language.Culture);
}

/// <summary>A schedule on the Schedules page: one already attached to the job, one picked to attach, or a new
/// one to create (P2-013 §7.4).</summary>
public sealed class AgentJobScheduleEntry
{
    internal AgentJobScheduleEntry(AgentJobScheduleRecord schedule, AgentJobScheduleRecord? original, bool attached)
    {
        Schedule = schedule;
        Original = original;
        IsAttached = attached;
    }

    /// <summary>The schedule as it will be saved; <see cref="AgentJobScheduleRecord.Id"/> is 0 for a new one.</summary>
    public AgentJobScheduleRecord Schedule { get; set; }

    /// <summary>The stored schedule for an attached or picked one; null for a new one.</summary>
    public AgentJobScheduleRecord? Original { get; }

    /// <summary>True when the job already uses the schedule in msdb.</summary>
    public bool IsAttached { get; }

    public bool IsNew => Original is null;
}
