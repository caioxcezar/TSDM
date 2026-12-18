namespace Tsdm.Core;

public sealed class WizardNavigation
{
    private readonly Func<bool>[] _validate;
    private readonly bool _hasExecution;
    private readonly bool _finishFromSummary;
    private int _lastVisited;

    public WizardNavigation(IEnumerable<Func<bool>> validate, int initialStep = 0, bool hasExecution = true,
        bool finishFromSummary = false)
    {
        _validate = validate.ToArray();
        if (_validate.Length == 0)
            throw new ArgumentException(null, nameof(validate));
        if (initialStep < 0 || initialStep >= _validate.Length)
            throw new ArgumentOutOfRangeException(nameof(initialStep));

        _hasExecution = hasExecution;
        _finishFromSummary = finishFromSummary;
        Current = initialStep;
        _lastVisited = initialStep;
    }

    public int Current { get; private set; }
    public int ExecutionStep => _validate.Length;
    public bool IsRunning { get; private set; }
    public bool IsComplete { get; private set; }
    public bool CanPrevious => CanVisit(Current - 1);
    public bool CanNext => Current < ExecutionStep && _validate[Current]() &&
        (Current < ExecutionStep - 1 || (!_finishFromSummary && CanStart));
    public bool CanFinish => IsComplete || CanStart;
    private bool CanStart => _hasExecution && Current < ExecutionStep &&
        (!_finishFromSummary || Current == ExecutionStep - 1) && _validate.All(valid => valid());

    public bool CanVisit(int index) => Current < ExecutionStep && index >= 0 &&
        index <= _lastVisited && index != Current && (_hasExecution || index < Current);

    public void Visit(int index)
    {
        if (CanVisit(index))
            Current = index;
    }

    public void Next()
    {
        if (!CanNext || Current == ExecutionStep - 1)
            return;

        Current++;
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
