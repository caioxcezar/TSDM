namespace Tsdm.Core;

/// <summary>Output formats available as Query Results defaults (QE-008 §5).</summary>
public enum QueryTextOutputFormat
{
    ColumnAligned,
    CommaDelimited,
    TabDelimited,
    SpaceDelimited,
    CustomDelimiter
}

/// <summary>XML character limits available as Query Results defaults (QE-008 §5).</summary>
public enum GridXmlSize
{
    OneMegabyte,
    TwoMegabytes,
    FiveMegabytes,
    Unlimited
}
