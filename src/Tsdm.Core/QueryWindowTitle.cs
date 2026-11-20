namespace Tsdm.Core;

/// <summary>Connection part of the main window title for a query document (SH-001).
/// <paramref name="FileName"/> replaces the tab title when the tab shows more than the file name.</summary>
public sealed record QueryWindowTitle(string Server, string Database, bool Modified, string? FileName = null);
