namespace Tsdm.Core;

/// <summary>Dedicated database session the Table Designer uses to apply a save (DLG-008 §7 Save and change
/// script 10).</summary>
public interface ITableDesignerSession : IAsyncDisposable
{
    /// <summary>Runs <paramref name="batches"/> in order inside one transaction and commits; on any error the
    /// transaction is rolled back and the error is rethrown. <paramref name="commandTimeoutSeconds"/> overrides the
    /// connection's command time-out when set (Designers ▸ Table Options).</summary>
    Task ExecuteInTransactionAsync(
        IReadOnlyList<string> batches,
        int? commandTimeoutSeconds,
        CancellationToken cancellationToken = default);
}

/// <summary>Resolves the Table Designer save time-out from the Designers ▸ Table Options settings (DLG-008 §7 10).</summary>
public static class TableDesignerSaveOptions
{
    /// <summary>The transaction time-out when "Override connection string time-out value for table designer
    /// updates" is on; null keeps the connection's own time-out.</summary>
    public static int? CommandTimeoutSeconds(SettingsStore? settings)
    {
        var overrideTimeout = settings?.Get(SettingsStore.DesignerOverrideConnectionTimeout)
            ?? SettingsStore.DesignerOverrideConnectionTimeout.DefaultValue;
        if (!overrideTimeout)
            return null;
        var seconds = settings?.Get(SettingsStore.DesignerTransactionTimeoutSeconds)
            ?? SettingsStore.DesignerTransactionTimeoutSeconds.DefaultValue;
        return Math.Max(0, seconds);
    }
}
