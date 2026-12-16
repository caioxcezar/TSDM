# QE-002 Text editing and syntax coloring

## 1. ID & name
`QE-002` Text editing and syntax coloring

## 2. Purpose
Defines the code editor component: T-SQL tokenization and colors, editing commands (comment,
indent, case), outlining, brace matching, bookmarks, go-to-line, drag and drop, and view options.

## 3. Phase / Priority
Phase 1. Priority: must for coloring, comment/uncomment, indent, undo/redo, go to line, line
numbers, word wrap, brace matching. Should for outlining, bookmarks, column selection, white
space view, incremental search. Could for clipboard ring, hidden text.

## 4. Layout
The editor pane of QE-001. Margins left to right: indicator margin (16 px; bookmark glyphs),
line numbers (optional), change bar (4 px), outlining margin (12 px; `⊟`/`⊞` boxes and vertical
guides). The change bar marks lines edited since the last save in yellow and lines
edited and then saved during the session in green † (theme resources `ChangeBarUnsavedBrush` and
`ChangeBarSavedBrush`). TSDM has no Git tracking mode, so the captured `Tracking mode` drop-down
does not apply. The current line is highlighted with a background tint and no border †. Default font: bundled Cascadia Mono at 10 pt (F-24). There is one editor font for all editors
(documented).

### 4.1 Editor margin bar (version 22)
The margin bar sits at the bottom of each editor pane, above the results pane. It is 20 px high
when the cells fit on one row, as shown in the version 22 screenshots
(`screenshot_20261116_004745.png`, `…004803.png`, `color-theme-options.png`,
`Grid Results and GitHub Copilot.png`).

```
| [100 % ▾] | ⊗ 6  ⚠ 0  ↑ ↓ | ◀━━━ horizontal scrollbar ━━━▶ | Ln: 11  Ch: 1 | (299 chars, 13 lines) | TABS | LF | UTF-8 |
```

| Item | Content | Behavior |
| --- | --- | --- |
| Zoom | `100 %` drop-down: 20, 50, 70, 100, 150, 200, 400 % | Per editor; Ctrl+wheel also zooms. |
| Issues | `✔ No issues found`, or `⊗ <errors>  ⚠ <warnings>` | From IntelliSense (QE-004). Click opens the Error List. |
| ↑ ↓ | buttons | Jump to previous / next issue in the document. |
| Horizontal scrollbar | — | Hidden when word wrap is on (documented). |
| Caret | `Ln: <n>  Ch: <n>` | 1-based line and character. Double-click opens Go To Line. |
| Selection | `(<chars> chars, <lines> lines)` | Shown only while text is selected. |
| Whitespace | `TABS` or `SPC` | Use the first indented nonblank line, or the editor's tab option when the document has no indentation. |
| Line endings | `CRLF`, `LF`, `CR`, or `MIXED` | Shows the detected file format or the chosen save format. Click offers Convert to CRLF / LF on the next save (TSDM addition). |
| Encoding | e.g. `UTF-8`, `Windows 1252` | Click opens Advanced Save Options (QE-001). |

The issues cell displays `Analysis unavailable` until Q-35 supplies issue counts, navigation, and
the Error List. In a narrow editor, the caret, selection, indentation, line endings, and encoding
cells wrap below the scrollbar row so the file-format controls remain visible and actionable.

## 5. Controls

### Default colors (light theme)
The first nine rows are the documented default categories and colors; the rest are †.

| Category | Foreground | Notes |
| --- | --- | --- |
| Keyword | blue | `SELECT`, `FROM`, `CREATE`, data type names |
| SQL string | red | `'text'`, `N'text'` |
| Comment | dark green | `-- line` and `/* block */` (block comments nest) |
| System function | magenta | `GETDATE`, `COUNT`, `@@ROWCOUNT` |
| System table, view, table-valued function; schemas `sys` and `INFORMATION_SCHEMA` | green | `sys.objects` |
| SQL Server stored procedure | maroon | `sp_help`, `sp_executesql`, `xp_…` |
| Operator | dark gray | `+ - * / = < > ( ) , .` and word operators `AND OR NOT IN LIKE BETWEEN EXISTS JOIN …` † |
| SQLCMD command | black on silver background | P2-008 |
| Line numbers, template parameter | teal | `<name, type, default>` |
| Identifier, plain text | black | |
| Number | black † | |
| Quoted identifier `[x]`, `"x"` | black † | |
| Variable `@x` | black † | |
| Matching brace highlight | gray background † | |
| Selected text | system selection colors | |
| Syntax error squiggle | red wavy underline | QE-004 |

Dark theme: same categories with adjusted hues chosen for a 4.5:1 contrast minimum. All colors
are editable in DLG-010 ▸ Environment ▸ Fonts and Colors under "Text Editor".

### Editor view options (DLG-010 ▸ Languages ▸ Transact-SQL ▸ General/Tabs; captured 22.12)
| Option | Default |
| --- | --- |
| Line numbers | **on** |
| Word wrap / show visual glyphs for word wrap | off / off |
| Auto list members, Parameter information | on / on |
| Enable virtual space | off (documented: when off, the caret wraps from line end to the next line start) |
| Apply Cut or Copy commands to blank lines when there is no selection | on |
| Tab size / Indent size | 4 / 4 |
| Insert spaces / Keep tabs | Keep tabs |
| Indenting | None / Block / Smart; **Block** is the version 22 Transact-SQL default (the page notes it differs from Languages ▸ Defaults); the older documentation gave Smart |
| Navigation bar | reference: on; TSDM has no navigation bar, so the option is omitted |
| Show Quick Info on hover | on |
| Enable single-click URL navigation | on |
| Enable single-click URL navigation | on |
| Track changes (change bar) | on |
| Highlight current line | on |

## 6. Menus & context menus
Editor context menu: QE-001 §6. Edit menu commands: SH-002.

## 7. Behavior

### Tokenizer
1. A hand-written lexer classifies tokens per the table; it re-lexes incrementally from the
   edited line to the first line whose end state is unchanged.
2. Keyword and function lists are data files versioned by engine version; the connected
   engine's version selects the list (unknown → latest).
3. Coloring works without a connection.
4. `GO` (the batch separator word, QE-008) alone on a line is colored as a keyword.

### Comment / uncomment (documented)
- **Comment selection** (Ctrl+K, Ctrl+C; toolbar): inserts `--` at the start of every line the
  selection touches (the caret line when there is no selection). Indentation is preserved by
  inserting at the smallest common indent column †.
- **Uncomment selection** (Ctrl+K, Ctrl+U): removes one leading `--` from each touched line that
  has one. Lines without it are unchanged. Block comments are not affected.
- Each is one undo step.

### Indent (documented)
- Increase Indent (toolbar, Tab with a multi-line selection): adds one indent unit to each
  selected line. Decrease Indent (toolbar, Shift+Tab): removes up to one unit.
- Tab with no selection inserts a tab or spaces per options.
- Smart indenting: a new line starts at the previous line's indent; after a line ending in
  `BEGIN` it adds one unit †.

### Case
Make Uppercase (Ctrl+Shift+U) and Make Lowercase (Ctrl+Shift+L) transform the selection.

### Outlining (documented region kinds)
1. Collapsible regions are created automatically, nested in this hierarchy: each **batch** (the
   first batch runs from the start of the file to the first `GO`, then one batch from each `GO`
   to the next or to the end); **blocks** `BEGIN … END`, `BEGIN TRY … END TRY`,
   `BEGIN CATCH … END CATCH`; **multi-line statements**. Single-line statements get no region.
2. Clicking `⊟` collapses the region to its first line followed by a boxed `...`, and the box
   changes to `⊞`; hovering the `...` box shows the hidden code in a tooltip. When regions start
   on the same line, clicking the shared box opens a picker with a collapse or expand action
   for each region, identified by its ending line.
3. Commands: Toggle Outlining Expansion, Toggle All Outlining, Stop Outlining, Start Automatic
   Outlining (SH-002 Edit ▸ Outlining).
4. Outlining is on by default (option Text Editor ▸ Transact-SQL ▸ IntelliSense ▸ "Outline
   statements"); it is disabled together with IntelliSense for scripts over the size limit.
5. Collapsed state is not saved with the file.

### Delimiter matching (documented)
1. Pairs recognized: `( )`, `BEGIN END`, `BEGIN TRY END TRY`, `BEGIN CATCH END CATCH`. Bracketed
   and quoted identifiers and string quotes are not matched.
2. Both members are highlighted when the user types the final letter that completes a pair, in
   either order (typing `END` first and `BEGIN` later works; the completing letter need not be
   the last letter of the word).
3. The highlight disappears as soon as the caret moves.
4. With the caret in either delimiter, Ctrl+] jumps to the partner.

### Bookmarks (should; documented)
1. Toggle (Ctrl+K, Ctrl+K) adds or removes a bookmark glyph on the caret line.
2. Next / previous (Ctrl+K, Ctrl+N / Ctrl+K, Ctrl+P) move through **enabled** bookmarks in all
   open documents, wrapping at the ends, opening the file if needed.
3. Clear (Ctrl+K, Ctrl+L) asks for confirmation and removes all bookmarks of the active document;
   it cannot be undone.
4. **Bookmarks window** (Ctrl+K, Ctrl+W): toolbar `Toggle a bookmark on the current line`,
   `New folder`, `Move the caret to previous bookmark`, `… next bookmark`, `… previous bookmark in
   the current folder`, `… next bookmark in the current folder`, `Disable/Enable All Bookmarks`,
   `Delete`. Rows: check box (enabled), name, file, line. Bookmarks can be dragged into folders;
   selecting a folder enables the in-folder buttons. Right-click: Delete, Rename,
   Disable/Enable Bookmark, Disable/Enable All Bookmarks.
5. A **Text Editor** toolbar (View ▸ Toolbars ▸ Text Editor) offers Toggle, Previous, Next and
   Clear bookmark buttons, plus Complete Word.
6. Bookmarks last for the session (TSDM decision; not persisted to disk).

### Navigation
- Go To Line (Ctrl+G, Edit ▸ Go To): dialog "Go To Line" with `Line number (1 - <max>):` text
  box, OK/Cancel; out-of-range values disable OK.
- Ctrl+PageUp / Ctrl+PageDown move the caret to the top / bottom of the window; Ctrl+Up /
  Ctrl+Down scroll without moving the caret (documented).
- Navigate Backward/Forward maintain a history of caret positions that moved more than 10 lines
  or to another document.
- Incremental search (Ctrl+I, Edit ▸ Advanced ▸ Incremental Search): searches downward from the
  caret as characters are typed and highlights the first match; skips hidden text; uses the
  Match case setting of the last search; the pointer shows a binocular-with-arrow icon; the
  status bar shows the text (SH-005). Ctrl+I again finds next; Backspace shortens; Esc/Enter
  ends.

### Selection and clipboard
- Stream selection and column (box) selection (Shift+Alt+arrows or Alt+drag). Typing with a box
  selection inserts on every line.
- Edit ▸ Multiple Carets adds the next occurrence or all occurrences of the selected text.
  With no selection it starts from the SQL word at the caret. Matching is case-sensitive.
  Separate carets in one editor pane share typing, paste and deletion. Each simultaneous edit
  is one undo operation. Move Last Caret Down moves the newest caret one line down, and
  rotation changes the primary caret in document order. Esc returns to a single caret.
- Copy or Cut with no selection acts on the whole current line (option).
- Drag and drop of selected text moves it, within an editor or between editors; with Ctrl held
  it copies (documented).
- Tabify Selection / Untabify Selection (Edit ▸ Advanced) convert runs of spaces to tabs and back
  using the tab size (documented).
- URLs in the text are underlined and open on click when "Enable single-click URL navigation" is
  on (documented, default on).
- Dropping an Object Explorer node inserts its name (OE-001). Dropping a file from the file
  manager opens it (QE-001).

### Undo
Unlimited undo/redo per document for the session; saving does not clear history. Typing bursts
are grouped by word. A run of word characters (letters, digits, `_`, `@`, `#`, `$`) typed at consecutive
positions is one undo step, as is a run of spaces and tabs. Every other typed character is its own
step, and a caret move, a replaced selection or any other edit starts a new one †.

### View
- White space glyphs (Ctrl+R, Ctrl+W): dots for spaces, arrows for tabs.
- Word wrap toggles soft wrapping at the pane width and removes the horizontal scrollbar
  (documented).
- Split view: drag the splitter above the vertical scrollbar; double-click the splitter between
  panes to return to one pane (documented).
- Printing never prints line numbers unless `Include line numbers` is checked in the Print
  dialog (documented).
- Full screen: Shift+Alt+Enter.

### Editing during execution
The text stays editable while the query runs; edits do not affect the running batches.

## 8. Keyboard shortcuts
See SH-007 §7.4–7.6. Most used here: Ctrl+K Ctrl+C / Ctrl+K Ctrl+U, Tab / Shift+Tab,
Ctrl+Shift+U / Ctrl+Shift+L, Ctrl+G, Ctrl+], Ctrl+M Ctrl+M, Ctrl+K Ctrl+K, Ctrl+I, Ctrl+Z /
Ctrl+Y, Ctrl+R Ctrl+W.

## 9. SQL it runs
None.

## 10. Linux adaptation
- **Font.** Default is the bundled Cascadia Mono font. The option
  page marks fixed-width fonts in bold as the reference does.
- **Primary selection.** Selecting text also sets the X11/Wayland primary selection and
  middle-click pastes it, as Linux users expect. This is additional to Ctrl+C/Ctrl+V.
- **Input methods.** IBus/Fcitx composition is supported in the editor: committed text is
  inserted at the caret as one undo step, and cancelling a composition leaves the text
  unchanged. Dead keys compose on both backends. Until AvaloniaEdit renders preedit text, the
  composition shows in the input method's candidate window rather than inline at the caret
  (ADR-0001, IME verification; Q-44).

## 11. Acceptance criteria
- [ ] In `SELECT name FROM sys.objects WHERE name = 'x' -- c`, SELECT/FROM/WHERE are blue, `sys.objects` green, `'x'` red, `-- c` dark green, `=` dark gray.
- [ ] `GETDATE()` is magenta and `sp_help` maroon.
- [ ] Nested block comments `/* a /* b */ c */` are colored as one comment.
- [ ] Coloring works in a disconnected editor.
- [ ] Comment Selection on three selected lines prefixes each with `--`; Uncomment removes them; each is a single undo step.
- [ ] Increase/Decrease Indent shift all selected lines by one indent unit.
- [ ] A `BEGIN … END` block spanning several lines can be collapsed and shows its text in a tooltip.
- [ ] Typing the `D` of `END` after a `BEGIN` highlights both words; moving the caret removes the highlight; Ctrl+] from either word jumps to the other.
- [ ] A script with two batches and a BEGIN…END block shows outline boxes on each batch's first line, the BEGIN line and each multi-line statement, and none on single-line statements.
- [ ] The margin bar shows `Ln`/`Ch`, the selection size while text is selected, TABS or SPC, the line-ending style and the encoding.
- [ ] Bookmarks can be grouped into folders in the Bookmarks window and disabled with their check box; next/previous skips disabled ones.
- [ ] Ctrl+G accepts a line number and moves the caret there.
- [ ] Shift+Alt+Down creates a column selection; typing inserts on each line.
- [ ] Changing the Keyword color in Options recolors open editors after OK.
- [ ] Line numbers are shown by default and disappear when the option is turned off.
- [ ] Text can be edited while a query is executing.

## 12. Dependencies
QE-001, SH-007, DLG-010.

## 13. Sources
- Reference captures (version 22.12): `docs/reference-captures/options.md` Languages ▸ Transact-SQL ▸ General / Tabs, Text Editor ▸ General ▸ Display; `menus.md` M-EDIT-ADVANCED-QE, M-EDIT-OUTLINING-QE; `context-menus.md` SHELL-QE-OPEN (line-number margin, bottom margin cells).
- https://learn.microsoft.com/ssms/scripting/color-coding-in-query-editors
- https://learn.microsoft.com/ssms/scripting/code-outlining
- https://learn.microsoft.com/ssms/scripting/automatic-matching-of-syntax-pairs
- https://learn.microsoft.com/ssms/scripting/manage-code-formatting
- https://learn.microsoft.com/ssms/scripting/manage-bookmarks
- https://learn.microsoft.com/ssms/scripting/navigate-code-and-text
- https://learn.microsoft.com/ssms/scripting/search-an-active-document-incrementally
- https://learn.microsoft.com/ssms/scripting/drag-and-drop-text
- https://learn.microsoft.com/ssms/scripting/configure-editors-sql-server-management-studio
- https://learn.microsoft.com/ssms/scripting/change-font-color-size-and-style
- https://learn.microsoft.com/ssms/tutorials/ssms-tricks (comment and indent buttons)
- https://learn.microsoft.com/ssms/scripting/manage-the-editor-and-view-mode
- https://learn.microsoft.com/ssms/scripting/print-code-and-results
- Screenshots in `research/screenshots/`: `screenshot_20261116_004745.png`, `screenshot_20261116_004803.png`, `color-theme-options.png`, `Grid Results and GitHub Copilot.png` (margin bar).
