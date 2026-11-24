namespace Tsdm.Scripting;

/// <summary>DDL scripting actions supported by <see cref="SmoScripter"/> (OE-006 §4, §5, §9).</summary>
public enum SmoDdlAction
{
    Create,
    Alter,
    CreateOrAlter,
    Drop,
    DropAndCreate
}
