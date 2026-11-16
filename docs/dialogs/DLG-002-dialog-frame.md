# DLG-002 Common dialog frame

## 1. ID & name
`DLG-002` Common dialog frame (task dialog, wizard frame, error box)

## 2. Purpose
The shared window frames used by every properties dialog, task dialog and wizard, so each
feature spec only describes its pages. Includes the Script button, the connection/progress
panels, the wizard frame and the standard error box.

## 3. Phase / Priority
Phase 1. Priority: must.

## 4. Layout

### 4.1 Task dialog (properties and "New …" dialogs)
Resizable, default 704×632 †, minimum 600×480, non-modal to the main window (several can be
open; the main window stays usable) †.

```
+-- <Title> ----------------------------------------------------------- [_][□][X] +
| Select a page       | [📜 Script ▾]  [❓ Help]                                   |  toolbar
| 🔧 General          |------------------------------------------------------------|
| 🔧 Files            |                                                            |
| 🔧 Filegroups       |                  (current page content)                    |
| 🔧 Options          |                                                            |
|                     |                                                            |
|---------------------|                                                            |
| Connection          |                                                            |
|  Server:            |                                                            |
|  srv01              |                                                            |
|  Connection:        |                                                            |
|  sa                 |                                                            |
|  🔗 View connection |                                                            |
|     properties      |                                                            |
|---------------------|                                                            |
| Progress            |                                                            |
|  ✔ Ready            |                                                            |
+---------------------+------------------------------------------------------------+
|                                                           [  OK  ]  [ Cancel ]   |
+----------------------------------------------------------------------------------+
```

Left column 190 px: **Select a page** list (icon + page name; single selection), **Connection**
panel, **Progress** panel. The "page list on the left, pages on the right" structure is stated
in the project brief; the Script button is documented (tutorial: Script ▸ Script Action to New
Query Window / to Clipboard). The Connection and Progress panels are `UNSPECIFIED (OQ-045)` best
guess.

### 4.2 Wizard frame
Fixed 740×640 †, modal. From the reference screenshots of a wizard:

```
+-- <Wizard title> ---------------------------------------------- [_][□][X] +
| [icon]  <Page title, large bold>                                           |
+--------------------+--------------------------------------------------------+
| Introduction       |                                              [❓ Help] |
| Choose Objects     |  <one-line instruction, bold>                          |
| ▌Set Scripting Opt.|                                                        |
| Summary            |  (page content)                                        |
| Save Scripts       |                                                        |
+--------------------+--------------------------------------------------------+
|                         [ < Previous ] [ Next > ] [ Finish ] [ Cancel ]     |
+-----------------------------------------------------------------------------+
```
Step list on the left: visited steps are links, the current step is highlighted, future steps
are gray text.

### 4.3 Error box
Layout from the version 22 screenshot `research/screenshots/ssms-connection-error-certificate-chain.png`:
```
+-- <operation title> ------------------------------------------ [X] +
| ⛔  Create failed for Database 'Sales'.                             |
|     Additional information:                                        |
|      ↳ An exception occurred while executing a Transact-SQL        |
|        statement or batch.                                         |
|         ↳ Database 'Sales' already exists. Choose a different      |
|           database name. (Error: 1801)                             |
|                                                                    |
| [❓ Help ▾] [📋 Copy message] [Show details]                 [ OK ] |
+--------------------------------------------------------------------+
```
Title = the operation (`Connect to Server`, `Delete Object`, …). Heading = outer failure;
**Additional information:** = nested chain down to the server message with its error number.
Footer: `Help ▾` (online help for the error), `Copy message` (copies all text), `Show details`
(expands technical details: error number, severity, state, procedure, line, stack), `OK`.

## 5. Controls

### Task dialog
| Control | Type | Label | Default | Enabled when | Behavior |
| --- | --- | --- | --- | --- | --- |
| Page list | list | `Select a page` | first page | always | Switching pages keeps unsaved edits on all pages. Pages with validation errors show a red marker †. |
| Script | split button | `Script` | — | dialog can generate T-SQL | Click = default action (Script Action to New Query Window). Arrow menu in section 6. |
| Help | button | `Help` | — | always | Online help for the current page. |
| Server | read-only text | `Server:` | connection's server | — | |
| Connection | read-only text | `Connection:` | login name | — | |
| View connection properties | link | same | — | always | Read-only property grid dialog: server, version, edition, login, SPID, authentication, encryption, collation. |
| Progress | icon + text | `Ready` / `Executing (n%)` / `Error` † | `Ready` | — | During OK shows a spinner and a `Stop action now` link †. |
| OK | default button | `OK` | — | page validation passes | Applies all pages, closes on success. |
| Cancel | button | `Cancel` | — | always | Closes without applying; no confirmation. |

### Wizard
| Control | Label | Enabled when | Behavior |
| --- | --- | --- | --- |
| Previous | `< Previous` | not on first page, not executing | |
| Next | `Next >` | current page valid and not last | |
| Finish | `Finish` | all required pages valid (may be enabled before the last page) or run complete | Runs with current settings, or closes after completion. |
| Cancel | `Cancel` | always | Confirms "Are you sure you want to cancel?" only while executing †. |
| Help | `Help` | always | |
| Step list | links | visited steps | Jump back to a visited step. |

## 6. Menus & context menus
**Script ▾** menu (first two documented; others †):
1. `Script Action to New Query Window` (Ctrl+Shift+N)
2. `Script Action to File...` (Ctrl+Shift+F)
3. `Script Action to Clipboard` (Ctrl+Shift+C)
4. `Script Action to Job` (Ctrl+Shift+M) — P2-013 only; hidden before.

## 7. Behavior
1. **Opening.** A task dialog opens its own connection (same parameters as the Object Explorer
   server) and loads the first page; other pages load on first visit. While loading, the page
   shows a spinner; load failure shows the error box and closes the dialog.
2. **Title.** `<Object type> Properties - <name>` for existing objects (e.g.
   `Database Properties - Sales`), `New <Object type>` for new ones, or
   `<Type> - New` (e.g. `Login - New`) where the feature spec says so.
3. **Dirty tracking.** The dialog tracks which properties changed. OK with no changes just
   closes.
4. **Script.** Generates the T-SQL that OK would run for the *current, unapplied* state of all
   pages and sends it to the chosen target. Nothing is executed and the dialog stays open
   (documented: "any changes made in the window also reflect in the script"). With no changes,
   the status text says `There is no action to be scripted.` †
5. **OK.** Validates all pages (first failing page is selected, field focused, message shown);
   executes the generated batches in order on the dialog's connection; on success closes and
   refreshes the affected Object Explorer folder; on failure shows the error box, keeps the
   dialog open with edits intact. Already-executed batches are not rolled back unless the
   feature spec says the action is transactional.
6. **Read-only state.** If the login lacks permission to alter the object, controls are
   disabled and OK is disabled; viewing still works.
7. **Position.** Option "Remember task dialog position" (documented, default false): when on,
   each dialog type reopens at its last position and size.
8. **Property grids** inside pages follow SH-008 (Categorized/Alphabetic buttons, gray
   read-only rows, description pane). This matches the source's description of property pages.
9. **Keyboard.** Tab order: page list → toolbar → page content → OK → Cancel.
10. **Multiple instances.** Opening Properties twice for the same object focuses the existing
    dialog †.
11. **Wizard execution page.** A grid `Action | Result` with a status icon per row
    (`In progress`, `Success`, `Error` — Result is a link opening the error box), an overall
    progress bar, and `Save Report` (writes the grid as text/HTML).

## 8. Keyboard shortcuts
Enter OK (when focus is not in a multi-line control) · Esc Cancel · Ctrl+PageDown/PageUp † next/
previous page · F1 Help · Script menu shortcuts as listed · wizard: Alt+N Next, Alt+P Previous,
Alt+F Finish.

## 9. SQL it runs
Defined by each feature spec. The frame itself runs only the session facts batch for "View
connection properties".

## 10. Linux adaptation
Dialogs are ordinary top-level windows with the main window as transient parent, so tiling and
stacking window managers place them sensibly. Position restore is skipped on Wayland (SH-006).

## 11. Acceptance criteria
- [ ] Every task dialog shows the page list on the left with the Connection and Progress panels under it, and Script, Help, OK, Cancel in the stated places.
- [ ] Changing a value and choosing Script ▸ Script Action to New Query Window opens an editor with the corresponding statement and leaves the dialog open and unapplied.
- [ ] Script ▸ Script Action to Clipboard puts the same text on the clipboard.
- [ ] OK with invalid input selects the offending page and shows a message; nothing is executed.
- [ ] A server error on OK appears in the error box with the server's message and error number; the dialog stays open.
- [ ] The error box footer shows Help, Copy message, Show details and OK; Copy message copies the full message chain.
- [ ] Cancel closes immediately without changes.
- [ ] The main window remains usable while a task dialog is open.
- [ ] Wizards show the step list on the left with the current step highlighted, and Previous/Next/Finish/Cancel at the bottom.
- [ ] A login without ALTER permission sees the values but cannot press OK.

## 12. Dependencies
SH-008 (property grid), OE-006 (script targets), QE-001.

## 13. Sources
- https://learn.microsoft.com/ssms/tutorials/scripting-ssms (Script button on task dialogs; screenshots `scriptdbbackup.PNG`, `scriptactiontoclipboard.png`)
- https://learn.microsoft.com/ssms/property-pages-in-sql-server-management-studio
- https://learn.microsoft.com/ssms/menu-help/options-sql-server-object-explorer-commands (remember task dialog position)
- https://learn.microsoft.com/ssms/scripting/generate-and-publish-scripts-wizard (wizard frame screenshots `intro.png`, `script-specific-objects.png`, `save.png`)
- Screenshot `research/screenshots/ssms-connection-error-certificate-chain.png` (error box).
