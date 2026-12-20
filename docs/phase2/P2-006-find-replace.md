# P2-006 Find and Replace

## 1. ID & name
`P2-006` Find and Replace (Quick Find, Quick Replace, Find in Files, Replace in Files)

## 2. Purpose
Text search and replace in the current document, selection, all open documents or files on
disk, with wildcard and regular-expression support and result lists.

## 3. Phase / Priority
Phase 2. Priority: should for Quick Find/Replace; could for the in-files variants.
(Phase 1 already has the toolbar Find box and incremental search.)

## 4. Layout
The source describes a Find and Replace window with four views. The tutorial screenshot shows
the compact in-editor form (Find line with a down arrow that reveals the Replace line). TSDM
implements Quick Find/Replace as an in-editor panel at the top-right of the editor and the
in-files views as a dockable tool window.

```
                                   +---------------------------------------------+
  (editor text)                    | ▾ [Find...                    ▾] [→] [X]    |
                                   |   [Replace...                 ▾] [⇄] [⇉]    |
                                   |   [Aa] [ab|] [.*]   [Current Document   ▾]  |
                                   +---------------------------------------------+
```
`▾` at the left toggles the Replace row. Buttons: Find Next `→`, Close, Replace Next `⇄`,
Replace All `⇉`; toggles Match case `Aa`, Match whole word, Use regular expressions `.*`; scope
list.

Find in Files window (documented fields): `Find what`, `Replace with`, `Look in` + `[...]`
(Choose Search Folders), `[x] Include sub-folders`, Find options (Match case, Match whole word,
Use: Regular expressions | Wildcards), `Look at these file types` (`*.sql;*.txt`), Result
options (Find Results 1 | 2 window, Display file names only), buttons Find All, Replace All,
Skip File, Stop.

## 5. Controls
| Control | Behavior |
| --- | --- |
| Find what | Editable combo with history (20). Pre-filled with the selection or the word at the caret. |
| Replace with | Same; supports `$1`-style group references in regex mode. |
| Look in / scope | `Current Document`, `Selection`, `All Open Documents`; in-files: `Current Project`, `Entire Solution`, custom folder sets (documented list). |
| Match case, Match whole word, Search up, Search hidden text | Documented options; Search up only in the tool-window form. |
| Use | `Regular expressions` or `Wildcards` (`*`, `?`, `#`, `[set]`, `[!set]`) (documented). The in-editor panel offers only the `.*` toggle (§4); the `Use` list with Wildcards belongs to the Find in Files window. |

## 6. Menus & context menus
Edit ▸ Find and Replace ▸ Quick Find, Quick Replace, Find in Files, Replace in Files.
Find Results window context menu: `Go To Location` · `Copy` · `Clear All`.

## 7. Behavior
1. Ctrl+F opens the panel focused on Find; Ctrl+H with Replace shown. Enter = Find Next;
   Shift+Enter = previous; Esc closes and returns focus to the editor with the match selected.
   Find what is filled from a single-line selection, else from the word at the caret
   (`Automatically populate Find What with text from editor`, checked by default). A selection
   spanning lines leaves Find what unchanged and sets the scope to `Selection`
   (`Automatically limit search to selection`, checked by default). TSDM has no Options page for
   these two settings yet and uses the defaults. Enter in Replace with = Replace Next.
2. All matches in the visible document are highlighted †; search wraps around with a status bar
   notice "Find reached the starting point of the search." †
3. No match: Find box turns red and the status bar says the text was not found.
4. Replace replaces the current match and moves to the next. Replace All reports
   "`<n>` occurrence(s) replaced." and is one undo step per document.
5. F3 / Shift+F3 repeat the last search without the panel; Ctrl+F3 searches for the selection.
6. Find in Files runs in the background, streaming lines `path(line): text` into **Find
   Results 1/2** (documented two result windows); double-click opens the file at the line; Stop cancels. Replace in Files opens each file as modified
   unless "Keep modified files open after Replace All" is off, in which case files are saved
   directly after a confirmation.
7. Regular expressions use the .NET-compatible flavor (the current reference behavior);
   the source page on regex syntax lists the older syntax and is superseded. `^` and `$` match at
   line starts and ends; Match case and Match whole word apply to the matched text; a selection
   scope is searched as if it were the whole text. In Replace with, `$1`, `${name}`, `$&` and `$$`
   expand per match (Replace Next and Replace All); in plain and wildcard modes the replacement
   is literal. Best guesses †: matches of zero length are skipped; a malformed expression turns
   Find what red and the status bar shows "The search pattern is not valid: `<reason>`"; a
   match that runs longer than 1 second ends the search as if nothing more matched; with the
   toggle on, text taken from the editor into Find what is escaped so it matches literally.
   Wildcards †: `*` is the shortest run of characters and `?` one character, both within one
   line; `#` is one digit; `[!set]` never matches a line break; an unclosed `[` is literal.
8. Searching works in the editor, text results, Messages and Output windows; not in grids.
9. A reported reference bug (text cannot be copied in the Find/Replace box) must not be
   reproduced: Ctrl+C/Ctrl+V work inside the boxes.

## 8. Keyboard shortcuts
Ctrl+F · Ctrl+H · Ctrl+Shift+H (Replace in Files) · F3 / Shift+F3 · Ctrl+F3 / Ctrl+Shift+F3 ·
Alt+C match case · Alt+W whole word · Alt+E regex · Alt+R replace · Alt+A replace all ·
Alt+F3, S stop.

## 9. SQL it runs
None.

## 10. Linux adaptation
Find in Files default file types `*.sql;*.txt`; folder search follows symlinks only when they
stay inside the chosen root; hidden (dot) files are skipped by default.

## 11. Acceptance criteria
- [ ] Ctrl+F opens the find panel with the current selection pre-filled; Enter selects the next match.
- [ ] The Replace row appears with the toggle or Ctrl+H; Replace All reports the count and is undone by one Ctrl+Z.
- [ ] Match case and whole word change the matches found.
- [ ] A regular expression with a capture group and `$1` in the replacement works.
- [ ] Scope `Selection` limits replacement to the selected text.
- [ ] Find in Files lists matches in Find Results 1 and double-click opens the file at that line.
- [ ] Text can be copied from and pasted into the find boxes.

## 12. Dependencies
QE-002, SH-002, SH-006, P2-005 (project scopes).

## 13. Sources
- https://learn.microsoft.com/ssms/scripting/find-and-replace
- https://learn.microsoft.com/ssms/scripting/search-and-replace
- https://learn.microsoft.com/ssms/scripting/find-in-files
- https://learn.microsoft.com/ssms/scripting/replace-in-files
- https://learn.microsoft.com/ssms/scripting/find-results-windows
- https://learn.microsoft.com/ssms/scripting/search-text-with-regular-expressions
- https://learn.microsoft.com/ssms/scripting/search-documents-interactively
- https://learn.microsoft.com/ssms/scripting/search-documents-using-results-lists
- https://learn.microsoft.com/ssms/tutorials/scripting-ssms (screenshot `findandreplace.png`)
- https://learn.microsoft.com/ssms/troubleshoot/enable-copying-find-replace-window
