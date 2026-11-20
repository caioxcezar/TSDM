namespace Tsdm.Core;

public sealed record ServerError(int Number, byte Severity, byte State, string? Procedure, int Line);

public sealed record OperationError(string Message, int Depth = 0, ServerError? Server = null, string? StackTrace = null);
