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
guides). Default font: the desktop's monospace font at 10 pt (the reference default is a
specific Windows font; see Linux adaptation).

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

### Editor view options (DLG-010 ▸ Text Editor ▸ Transact-SQL ▸ General/Tabs) †
| Option | Default |
| --- | --- |
| Line numbers | off |
| Word wrap / show visual glyphs for word wrap | off / off |
| Auto list members, Parameter information | on / on |
| Enable virtual space | off |
| Apply Cut or Copy commands to blank lines when there is no selection | on |
| Tab size / Indent size | 4 / 4 |
| Insert spaces / Keep tabs | Keep tabs |
| Indenting | None / Block / **Smart** |
| Navigation bar | off |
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
1. Collapsible regions are created automatically for: each batch (text between separators);
   multi-line statements; `BEGIN … END`, `BEGIN TRY … END TRY`, `BEGIN CATCH … END CATCH`;
   multi-line block comments.
2. Clicking `⊟` collapses the region to its first line followed by a boxed `...`; hovering the
   box shows the hidden text in a tooltip (first 25 lines †).
3. Commands: Toggle Outlining Expansion, Toggle All Outlining, Stop Outlining, Start Automatic
   Outlining (SH-002 Edit ▸ Outlining).
4. Outlining is on by default (option in Text Editor ▸ Transact-SQL ▸ IntelliSense ▸ "Outline
   statements"); it is disabled together with IntelliSense for scripts over the size limit.
5. Collapsed state is not saved with the file.

### Brace matching (documented as "automatic matching of syntax pairs")
When the caret is next to one of a pair, both are highlighted: `( )`, `BEGIN END`,
`BEGIN TRY END TRY`, `BEGIN CATCH END CATCH`, `CASE END` †. Ctrl+] jumps to the partner.

### Bookmarks (should)
Toggle (Ctrl+K, Ctrl+K) puts a glyph in the indicator margin; next/previous cycle within the
document; Clear removes all in the document after confirmation. A Bookmarks window (Ctrl+K,
Ctrl+W) lists bookmarks across open documents with file, line, and an editable name. Bookmarks
are session-only †.

### Navigation
- Go To Line (Ctrl+G): dialog "Go To Line" with `Line number (1 - <max>):` text box, OK/Cancel;
  out-of-range values disable OK.
- Navigate Backward/Forward maintain a history of caret positions that moved more than 10 lines
  or to another document.
- Incremental search (Ctrl+I): typed characters extend the search from the caret; Ctrl+I again
  finds next; Backspace shortens; Esc/Enter ends; status bar shows the text (SH-005).

### Selection and clipboard
- Stream selection and column (box) selection (Shift+Alt+arrows or Alt+drag). Typing with a box
  selection inserts on every line.
- Copy or Cut with no selection acts on the whole current line (option).
- Drag and drop of selected text moves it; with Ctrl held it copies (documented).
- Dropping an Object Explorer node inserts its name (OE-001). Dropping a file from the file
  manager opens it (QE-001).

### Undo
Unlimited undo/redo per document for the session; saving does not clear history. Typing bursts
are grouped by word.

### View
- White space glyphs (Ctrl+R, Ctrl+W): dots for spaces, arrows for tabs.
- Word wrap toggles soft wrapping at the pane width.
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
- **Font.** Default is the system monospace font (`monospace` alias via fontconfig). The option
  page marks fixed-width fonts in bold as the reference does.
- **Primary selection.** Selecting text also sets the X11/Wayland primary selection and
  middle-click pastes it, as Linux users expect. This is additional to Ctrl+C/Ctrl+V.
- **Input methods.** IBus/Fcitx composition is supported in the editor.

## 11. Acceptance criteria
- [ ] In `SELECT name FROM sys.objects WHERE name = 'x' -- c`, SELECT/FROM/WHERE are blue, `sys.objects` green, `'x'` red, `-- c` dark green, `=` dark gray.
- [ ] `GETDATE()` is magenta and `sp_help` maroon.
- [ ] Nested block comments `/* a /* b */ c */` are colored as one comment.
- [ ] Coloring works in a disconnected editor.
- [ ] Comment Selection on three selected lines prefixes each with `--`; Uncomment removes them; each is a single undo step.
- [ ] Increase/Decrease Indent shift all selected lines by one indent unit.
- [ ] A `BEGIN … END` block spanning several lines can be collapsed and shows its text in a tooltip.
- [ ] Placing the caret after `(` highlights the matching `)`; Ctrl+] moves to it.
- [ ] Ctrl+G accepts a line number and moves the caret there.
- [ ] Shift+Alt+Down creates a column selection; typing inserts on each line.
- [ ] Changing the Keyword color in Options recolors open editors after OK.
- [ ] Line numbers are off by default and appear when the option is enabled.
- [ ] Text can be edited while a query is executing.

## 12. Dependencies
QE-001, SH-007, DLG-010.

## 13. Sources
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
