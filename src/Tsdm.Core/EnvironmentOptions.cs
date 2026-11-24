namespace Tsdm.Core;

/// <summary>DLG-010 Environment ▸ Visual Experience "Editor appearance" (SH-001 §7, default Match Theme).</summary>
public enum EditorAppearanceOption
{
    MatchTheme,
    Light,
    Dark,
    LightHighContrast,
    DarkHighContrast
}

/// <summary>DLG-010 Connection Dialog "Connection Experience" (default Classic until P2-017).</summary>
public enum ConnectionExperienceOption
{
    Classic,
    Modern
}

/// <summary>DLG-010 Connection Dialog "Layout" (P2-017, default Vertical).</summary>
public enum ConnectionDialogLayoutOption
{
    Vertical,
    Horizontal
}

/// <summary>DLG-010 Environment ▸ Tabs ▸ Document Tabs "Tab layout" (SH-006 §4, default Top).</summary>
public enum DocumentTabLayoutOption
{
    Top,
    Left,
    Right
}

/// <summary>DLG-010 Environment ▸ Tabs ▸ Document Tabs "Tab sorting" (default Alphabetical, disabled with Top).</summary>
public enum DocumentTabSortingOption
{
    Alphabetical,
    None
}

/// <summary>DLG-010 Environment ▸ Tabs ▸ Document Tabs "Dirty indicator" (default Default).</summary>
public enum DocumentDirtyIndicatorOption
{
    Default,
    Dot,
    None
}

/// <summary>DLG-010 Environment ▸ Tabs ▸ Document Tabs "Tab colorization method" (default None).</summary>
public enum DocumentTabColorizationOption
{
    None,
    ByConnection,
    ByDatabase
}

/// <summary>DLG-010 Environment ▸ Windows "These floating windows are owned by the main window" (default Tool Windows).</summary>
public enum FloatingWindowOwnerOption
{
    ToolWindows,
    All,
    None
}
