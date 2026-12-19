namespace Tsdm.Core;

public sealed class WizardNavigation
{
    private readonly Func<bool>[] _validate;
    private readonly Func<bool>[] _included;
    private readonly bool _hasExecution;
    private readonly bool _finishFromSummary;
    private int _lastVisited;

    /// <param name="included">Optional per-page inclusion: a page whose function returns false is skipped by
    /// Next and Back, cannot be visited and is not validated (pages shown only for some choices).</param>
    public WizardNavigation(IEnumerable<Func<bool>> validate, int initialStep = 0, bool hasExecution = true,
        bool finishFromSummary = false, IEnumerable<Func<bool>?>? included = null)
    {
        _validate = validate.ToArray();
        if (_validate.Length == 0)
            throw new ArgumentException(null, nameof(validate));
        if (initialStep < 0 || initialStep >= _validate.Length)
            throw new ArgumentOutOfRangeException(nameof(initialStep));

        var inclusion = included?.ToArray() ?? [];
        if (inclusion.Length is not 0 && inclusion.Length != _validate.Length)
            throw new ArgumentException(null, nameof(included));
        _included = _validate.Select((_, index) => index < inclusion.Length && inclusion[index] is { } rule
            ? rule
            : static () => true).ToArray();
        _hasExecution = hasExecution;
        _finishFromSummary = finishFromSummary;
        Current = initialStep;
        _lastVisited = initialStep;
    }

    public int Current { get; private set; }
    public int ExecutionStep => _validate.Length;
    public bool IsRunning { get; private set; }
    public bool IsComplete { get; private set; }

    /// <summary>True while the current page is the last setup page included in this run.</summary>
    public bool IsLastSetupStep => Current < ExecutionStep && NextIncluded(Current) == ExecutionStep;

    public bool CanPrevious => CanVisit(PreviousIncluded(Current));
    public bool CanNext => Current < ExecutionStep && _validate[Current]() &&
        (!IsLastSetupStep || (!_finishFromSummary && CanStart));
    public bool CanFinish => IsComplete || CanStart;
    private bool CanStart => _hasExecution && Current < ExecutionStep &&
        (!_finishFromSummary || IsLastSetupStep) &&
        _validate.Where((_, index) => IsIncluded(index)).All(valid => valid());

    /// <summary>Whether page <paramref name="index"/> belongs to this run with the current choices.</summary>
    public bool IsIncluded(int index) => index >= 0 && index < ExecutionStep && _included[index]();

    public bool CanVisit(int index) => Current < ExecutionStep && index >= 0 &&
        index <= _lastVisited && index != Current && (_hasExecution || index < Current) && IsIncluded(index);

    /// <summary>The page Back returns to: the nearest included page before the current one.</summary>
    public int PreviousStep => PreviousIncluded(Current);

    public void Visit(int index)
    {
        if (CanVisit(index))
            Current = index;
    }

    public void Next()
    {
        if (!CanNext || IsLastSetupStep)
            return;

        Current = NextIncluded(Current);
        _lastVisited = Math.Max(Current, _lastVisited);
    }

    public bool Start()
    {
        if (!CanStart)
            return false;

        Current = ExecutionStep;
        IsRunning = true;
        return true;
    }

    public void Complete()
    {
        if (!IsRunning)
            return;

        IsRunning = false;
        IsComplete = true;
    }

    private int NextIncluded(int from)
    {
        for (var index = from + 1; index < ExecutionStep; index++)
            if (IsIncluded(index))
                return index;
        return ExecutionStep;
    }

    private int PreviousIncluded(int from)
    {
        for (var index = from - 1; index >= 0; index--)
            if (IsIncluded(index))
                return index;
        return -1;
    }
}

public enum WizardActionStatus
{
    InProgress,
    Success,
    Error
}

public sealed record WizardAction(string Name, WizardActionStatus Status,
    IReadOnlyList<OperationError>? Errors = null);

public sealed record WizardProgress(int Percent, string ActionId, WizardAction Action, string? Detail = null);
