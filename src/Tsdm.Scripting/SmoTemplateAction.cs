namespace Tsdm.Scripting;

/// <summary>DML and execution template actions supported by <see cref="SmoScripter"/> (OE-006 §4, §5, §9).</summary>
public enum SmoTemplateAction
{
    Select,
    Insert,
    Update,
    Delete,
    Execute
}
