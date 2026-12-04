using Avalonia.Controls;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Outcome of the read-only check before saving to an existing file.</summary>
internal enum ReadOnlySaveOutcome
{
    Proceed,
    SaveAs,
    Cancel
}

/// <summary>Applies DLG-010 Environment ▸ Documents save rules shared by query and text documents (QE-001 §7 Saving).</summary>
internal static class DocumentSaveGuard
{
    /// <summary>Warns before writing over a read-only file. Overwrite grants the owner write permission first.</summary>
    internal static async Task<ReadOnlySaveOutcome> CheckReadOnlyAsync(Window owner, Localizer language, string? path)
    {
        if (!DocumentFileOptions.IsReadOnlyFile(path))
            return ReadOnlySaveOutcome.Proceed;

        var choice = await DocumentFilePromptDialog.ReadOnlySave(language, path!)
            .ShowDialog<DocumentFilePromptChoice>(owner);
        switch (choice)
        {
            case DocumentFilePromptChoice.SaveAs:
                return ReadOnlySaveOutcome.SaveAs;
            case DocumentFilePromptChoice.Overwrite:
                try
                {
                    DocumentFileOptions.MakeWritable(path!);
                    return ReadOnlySaveOutcome.Proceed;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    await new ErrorDialog(language["SaveDocument"], language["SaveQueryFailed"],
                        [new OperationError(ex.Message)]).ShowDialog(owner);
                    return ReadOnlySaveOutcome.Cancel;
                }
            default:
                return ReadOnlySaveOutcome.Cancel;
        }
    }

    /// <summary>Resolves the format to write, asking whether to switch to Unicode when the text does not fit
    /// the target encoding. Returns null when the user cancels.</summary>
    internal static async Task<TextFileFormat?> ResolveFormatAsync(Window owner, Localizer language,
        DocumentFileOptions options, TextFileFormat current, string text, string fileDisplayPath)
    {
        var decision = options.ResolveSaveFormat(current, text);
        if (!decision.RequiresUnicodeConfirmation)
            return decision.Format;

        var choice = await DocumentFilePromptDialog.UnicodeSave(language, fileDisplayPath, decision.Format.Encoding)
            .ShowDialog<DocumentFilePromptChoice>(owner);
        return choice switch
        {
            DocumentFilePromptChoice.Yes => decision.UnicodeFormat,
            DocumentFilePromptChoice.No => decision.Format,
            _ => null
        };
    }

    /// <summary>Asks whether to normalize a freshly opened file's mixed line endings. Returns the chosen style or null to keep them.</summary>
    internal static async Task<LineEndingStyle?> AskNormalizeLineEndingsAsync(Window owner, Localizer language,
        DocumentFileOptions options, TextFileFormat loaded, string fileDisplayPath)
    {
        if (!options.ShouldPromptForLineEndings(loaded))
            return null;
        var dialog = DocumentFilePromptDialog.InconsistentLineEndings(language, fileDisplayPath, loaded.LineEnding);
        var choice = await dialog.ShowDialog<DocumentFilePromptChoice>(owner);
        return choice == DocumentFilePromptChoice.Yes ? dialog.SelectedLineEnding : null;
    }
}
