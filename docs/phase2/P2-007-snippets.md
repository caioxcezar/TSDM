# P2-007 Code snippets

## 1. ID & name
`P2-007` T-SQL code snippets

## 2. Purpose
Inserts predefined T-SQL blocks at the caret (expansion snippets) or around the selection
(surround-with snippets), with editable placeholders, and manages snippet folders.

## 3. Phase / Priority
Phase 2. Priority: could.

## 4. Layout
**Snippet picker** (inline popup at the caret):
```
Insert Snippet: Table > |
                +------------------------+
                | 🗎 Create Table        |
                | 🗎 Drop Table          |
                | 🗎 Add a Column        |
                +------------------------+
```
First level lists folders (Function, Index, Login, Role, Schema, Stored Procedure, Synonym,
Table, Trigger, User, User Defined Data Type, User Defined Table Type, User Defined Type, View,
My Code Snippets †); selecting a folder drills in (breadcrumb `Folder >`); selecting a snippet
inserts it. Folders with no snippet of the requested kind are hidden, except My Code Snippets,
which is always listed. The filter matches anywhere in a name, case-insensitively, and selects the
first name that starts with it.

**Code Snippets Manager** (Tools menu, Ctrl+K, Ctrl+B):
```
+-- Code Snippets Manager ------------------------------------- [X] +
| Language: [SQL                 ▾]                                 |
| Location: [~/.local/share/tsdm/snippets/My Code Snippets        ] |
| +-------------------------+  Description: Creates a table.        |
| | ⊞ 📁 Function           |  Shortcut:                            |
| | ⊟ 📁 Table              |  SnippetTypes: Expansion              |
| |     🗎 Create Table     |  Author:                              |
| | ⊞ 📁 My Code Snippets   |                                       |
| +-------------------------+                                       |
| [ Add... ] [ Remove ]                                             |
| [ Import... ]                               [ OK ] [ Cancel ]     |
+-------------------------------------------------------------------+
```
(Add, Import and the My Code Snippets folder are documented.)

## 5. Controls
| Control | Behavior |
| --- | --- |
| Picker | Type to filter; Enter/Tab selects; Backspace on empty filter goes up a level; Esc cancels. |
| Placeholders | After insertion, replaceable fields are highlighted; Tab / Shift+Tab move between them; typing replaces all linked occurrences; Enter or Esc ends placeholder mode. |
| Add... | Registers a folder of `.snippet` files. |
| Import... | Copies selected `.snippet` files into My Code Snippets (or a chosen folder). |
| Remove | Unregisters a user-added folder (shipped folders cannot be removed). |

## 6. Menus & context menus
Editor context menu and Edit ▸ IntelliSense: `Insert Snippet...` (Ctrl+K, Ctrl+X),
`Surround With...` (Ctrl+K, Ctrl+S).

## 7. Behavior
1. **Insert Snippet** inserts the snippet body at the caret, indented to the caret column.
2. **Surround With** lists only surround-with snippets (documented set: `Begin`, `If`, `While`)
   and wraps the selected lines in the block, re-indenting them one level.
   TSDM ships them in a `Surround With` folder that Insert Snippet hides, because it has no
   expansion snippet. The `Surround With:` picker lists them directly and then the user folders.
   The lines the selection touches are wrapped; a selection that ends at the start of a line leaves
   that line out, and with no selection the caret line is wrapped. The block starts at the first
   line's indentation. The lines lose their shared indentation and gain one indent unit (a tab, or
   spaces when Insert spaces is on). `If` and `While` start with the condition `1 = 1` selected as a
   placeholder †.
3. Snippet file format: the reference uses an XML `.snippet` schema with Title, Shortcut,
   Description, Author, SnippetTypes (Expansion / SurroundsWith), Declarations (Literal: ID,
   ToolTip, Default) and a Code element with `$ID$` markers, `$selected$` and `$end$`. TSDM
   reads that format (language `SQL`) so users can bring their own files, and ships original
   snippet content. In an expansion, `$selected$` inserts nothing. A literal declared
   `Editable="false"` inserts its default as plain text. Markers that name no declared literal stay as
   text, and a doubled delimiter (`$$`) inserts one delimiter.
4. Invalid snippet files are skipped on import with a message naming the file and reason.
   Import... copies valid files into the selected user folder, or My Code Snippets, replacing a file
   of the same name †. One message lists every rejected file as `<file>: <reason>` †. Add...
   records folders in `$XDG_DATA_HOME/tsdm/snippets/registered-folders.txt`, one path per line, and
   lists each one after My Code Snippets under its folder name. Remove unregisters the selected added
   folder and leaves its files on disk; shipped folders and My Code Snippets cannot be removed †.
   Location shows the selected folder's path, or `(built into TSDM)` for shipped folders. The
   Language list holds only `SQL`.
5. Snippets work with or without a connection and in SQLCMD mode.
6. Insertion is one undo step.

## 8. Keyboard shortcuts
Ctrl+K, Ctrl+X insert · Ctrl+K, Ctrl+S surround · Ctrl+K, Ctrl+B manager · Tab/Shift+Tab
between placeholders.

## 9. SQL it runs
None.

## 10. Linux adaptation
User snippets in `$XDG_DATA_HOME/tsdm/snippets/`. File names are matched case-sensitively.

## 11. Acceptance criteria
- [ ] Ctrl+K, Ctrl+X shows the folder list; choosing Table ▸ Create Table inserts a CREATE TABLE block with highlighted placeholders.
- [ ] Tab moves between placeholders and typing replaces linked occurrences together.
- [ ] Ctrl+K, Ctrl+S with lines selected offers Begin, If, While and wraps the selection.
- [ ] Importing a valid `.snippet` file makes it appear under My Code Snippets and in the picker.
- [ ] An invalid file is rejected with a message.
- [ ] Insertion is undone by a single Ctrl+Z.

## 12. Dependencies
QE-001, QE-002, SH-002.

## 13. Sources
- https://learn.microsoft.com/ssms/scripting/transact-sql-code-snippets
- https://learn.microsoft.com/ssms/scripting/add-transact-sql-snippets
- https://learn.microsoft.com/ssms/scripting/insert-transact-sql-snippets
- https://learn.microsoft.com/ssms/scripting/insert-surround-with-transact-sql-snippets
- https://learn.microsoft.com/ssms/scripting/complete-transact-sql-snippets
