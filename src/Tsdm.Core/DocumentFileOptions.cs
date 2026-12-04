namespace Tsdm.Core;

/// <summary>What to do with an open document whose file changed on disk (DLG-010 Environment ▸ Documents, QE-001 §7).</summary>
public enum ExternalChangeHandling
{
    /// <summary>Detection is off: leave the document alone.</summary>
    Ignore,

    /// <summary>The document has no unsaved changes and auto-reload is on: reload without asking.</summary>
    Reload,

    /// <summary>Ask the user whether to reload.</summary>
    Prompt
}

/// <summary>Format to write on save and whether the user must first confirm a switch to Unicode.</summary>
/// <param name="Format">Format to write when no confirmation is needed.</param>
/// <param name="UnicodeFormat">Format to write when the user agrees to save as Unicode.</param>
/// <param name="RequiresUnicodeConfirmation">True when <see cref="Format"/> cannot hold every character of the text.</param>
public sealed record SaveFormatDecision(TextFileFormat Format, TextFileFormat UnicodeFormat, bool RequiresUnicodeConfirmation);

/// <summary>DLG-010 Environment ▸ Documents preferences applied when opening, watching and saving files
/// (QE-001 §7 Opening files, Saving).</summary>
public sealed record DocumentFileOptions(
    bool DetectExternalChanges,
    bool AutoReloadUnmodified,
    bool AllowEditingReadOnly,
    bool OpenUsingActiveDocumentDirectory,
    bool CheckLineEndingsOnLoad,
    bool SaveAsUnicodeWhenNeeded,
    TextFileEncoding? SaveEncoding)
{
    /// <summary>Encoding used when text cannot be saved in the document's code page (DLG-010 † UTF-8 with signature).</summary>
    public static readonly TextFileEncoding UnicodeEncoding = TextFileEncoding.Utf8Bom;

    public static DocumentFileOptions Defaults { get; } = FromSettings(null);

    public static DocumentFileOptions FromSettings(SettingsStore? settings)
    {
        T Get<T>(Setting<T> setting) => settings == null ? setting.DefaultValue : settings.Get(setting);
        return new DocumentFileOptions(
            Get(SettingsStore.DocumentsDetectExternalChanges),
            Get(SettingsStore.DocumentsAutoReloadUnmodified),
            Get(SettingsStore.DocumentsAllowEditingReadOnly),
            Get(SettingsStore.DocumentsOpenUsingActiveDirectory),
            Get(SettingsStore.DocumentsCheckLineEndings),
            Get(SettingsStore.DocumentsSaveAsUnicodeWhenNeeded),
            Get(SettingsStore.DocumentsSaveWithSpecificEncoding)
                ? TextEncodingCatalog.FromSettingValue(Get(SettingsStore.DocumentsSaveEncoding)) ?? TextFileEncoding.Windows1252
                : null);
    }

    /// <summary>Decides how to handle an external change to a document with or without unsaved changes.</summary>
    public ExternalChangeHandling GetExternalChangeHandling(bool hasUnsavedChanges) =>
        !DetectExternalChanges ? ExternalChangeHandling.Ignore
        : AutoReloadUnmodified && !hasUnsavedChanges ? ExternalChangeHandling.Reload
        : ExternalChangeHandling.Prompt;

    /// <summary>Folder the File ▸ Open chooser starts in: the active document's folder when enabled and known,
    /// otherwise the last folder used.</summary>
    public string? ResolveOpenDirectory(string? activeDocumentPath, string? lastDirectory) =>
        OpenUsingActiveDocumentDirectory && Path.GetDirectoryName(activeDocumentPath) is { Length: > 0 } active
            ? active
            : lastDirectory;

    /// <summary>True when a freshly loaded file should trigger the line-ending normalization prompt.</summary>
    public bool ShouldPromptForLineEndings(TextFileFormat loaded)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        return CheckLineEndingsOnLoad && loaded.HasMixedLineEndings;
    }

    /// <summary>True when a file opened from <paramref name="path"/> must be shown read-only.</summary>
    public bool ShouldOpenReadOnly(string? path) => !AllowEditingReadOnly && IsReadOnlyFile(path);

    /// <summary>Resolves the format to write for <paramref name="text"/>, applying "Save files with a specific
    /// encoding" and "Save documents as Unicode when data cannot be saved in codepage".</summary>
    public SaveFormatDecision ResolveSaveFormat(TextFileFormat current, string text)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(text);
        var format = SaveEncoding is { } encoding ? current with { Encoding = encoding } : current;
        var unicode = format with { Encoding = UnicodeEncoding };
        if (TextEncodingCatalog.CanEncode(text, format.Encoding))
            return new SaveFormatDecision(format, unicode, RequiresUnicodeConfirmation: false);
        return SaveAsUnicodeWhenNeeded
            ? new SaveFormatDecision(unicode, unicode, RequiresUnicodeConfirmation: false)
            : new SaveFormatDecision(format, unicode, RequiresUnicodeConfirmation: true);
    }

    /// <summary>True when <paramref name="path"/> names an existing file the current user cannot write.</summary>
    public static bool IsReadOnlyFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;
        try
        {
            var attributes = File.GetAttributes(path);
            return (attributes & FileAttributes.Directory) == 0 && (attributes & FileAttributes.ReadOnly) != 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Grants the owner write permission so a read-only file can be overwritten (Save of read-only file ▸ Overwrite).</summary>
    public static void MakeWritable(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
            return;
        }
        File.SetUnixFileMode(path, File.GetUnixFileMode(path) | UnixFileMode.UserWrite);
    }
}
