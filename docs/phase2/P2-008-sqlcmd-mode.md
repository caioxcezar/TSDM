# P2-008 SQLCMD mode

## 1. ID & name
`P2-008` SQLCMD mode in the query editor

## 2. Purpose
Lets an editor run scripts that mix T-SQL with client-side commands (`:setvar`, `:r`,
`:connect`, …) and `$(variable)` substitution, as command-line scripts do.

## 3. Phase / Priority
Phase 2. Priority: should.

## 4. Layout
No new window. A per-editor toggle **SQLCMD Mode** on the Query menu and (optionally) the SQL
Editor toolbar. In this mode, command lines are drawn with a shaded background (documented
default color: black text on silver). The shade covers the command from its `:` or `!!` to the end of the
line; a comment before the command keeps the comment color. The dark theme uses light text on
slate (#E3E7F2 on #404455) † (OQ-048).

## 5. Controls
| Control | Behavior |
| --- | --- |
| Query ▸ SQLCMD Mode | Check item; toggles the active editor. |
| Option "By default, open new queries in SQLCMD mode" | DLG-010 ▸ Query Execution ▸ General (documented). |

## 6. Menus & context menus
Query menu item only.

## 7. Behavior
1. Turning the mode on disables IntelliSense for that editor (documented limitation) and
   enables command coloring. The text is unchanged.
2. Syntax rules (documented): a command must be the first statement on its line; one command
   per line; it may be preceded by white space or a comment; commands inside comments are
   ignored; commands start with `:`; `GO` needs no colon; operating-system commands start with
   `!!`; variable names are case-sensitive in the reference (TSDM follows that).
3. Supported commands (documented list):

   | Command | Effect |
   | --- | --- |
   | `GO [count]` | Batch separator (QE-003). |
   | `:setvar <var> <value>` | Defines a scripting variable (value optionally quoted). |
   | `$(var)` | Replaced before a batch is sent; undefined → error "'var' scripting variable not defined." and the batch is not sent. Environment variables are also visible. |
   | `:r <filename>` | Inserts and processes another script file at that point (nested up to 32 levels †; relative paths resolve against the including file). |
   | `:connect server[\instance] [-l timeout] [-U user [-P password]]` | Switches the editor's connection for subsequent batches. Without `-U`, integrated authentication is used. |
   | `:on error [exit|ignore]` | `exit` stops the script at the first error (severity ≥ 11); `ignore` (default) continues. |
   | `:error <file>|stderr|stdout`, `:out <file>|stderr|stdout` | Redirect error messages / results to a file; `stdout` = results pane, `stderr` = Messages. |
   | `:exit` / `:quit`, `:exit(statement)` | Stop the script; the statement form runs the statement first. |
   | `!! <command>` | Runs an operating-system command on the **client** machine and shows its output in the results. |

   Other command-line commands (`:ed`, `:list`, `:reset`, `:perftrace`, `:serverlist`,
   `:listvar`, `:xml`, `:help`) produce a warning "Command is not supported." and are skipped.
   TSDM details (P-23):
   - Variables start empty on every Execute or Parse; a `:setvar` applies to the lines after it.
     `:setvar <var>` without a value removes the variable. A value with spaces must be quoted;
     `""` inside quotes is one `"`. Another malformed `:setvar` reports "Incorrect syntax was
     encountered while parsing :setvar." and stops the run †.
   - `$(var)` is replaced on every non-command line, including inside literals and comments, as
     the command-line tool does †. `:setvar` values are substituted too.
   - An undefined variable stops the script: batches before it have run, its batch and later
     batches are not sent, and the run ends with errors (the reference reports a fatal scripting
     error) †. The message links to the editor line.
   - Command lines are removed from the batch text but keep their line, so server line numbers
     still map to editor lines.
   - Commands act when the run reaches them, before the batch that contains their line is sent
     (as the command-line tool reads them).
   - `:r`: the file's text is inserted in place and processed like the script (commands,
     variables, `GO`). A saved editor resolves relative paths against its file's folder, an
     unsaved one against the home folder †. Server errors in included text link to the `:r` line †.
     An unreadable file reports "Cannot read the :r file `<path>`: `<reason>`." and nesting past
     32 levels reports "The :r file `<path>` is nested more than 32 levels deep."; both stop the run †.
   - `:on error exit` stops after the first batch that fails (an error of severity 11 or more),
     with "The script stopped because of :on error exit." †; `:on error ignore` restores the default.
   - `:exit` and `:quit` stop reading the script; the batch they are in is not sent. `:exit()`
     sends it and stops; `:exit(statement)` adds the statement to it, sends it and stops. The
     editor has no exit code, so the value is not used †.
   - `:out` / `:error` with a file create or truncate it each time they name it †, and close it
     when the run ends. Results go to the file as column-aligned text (the Results to Text layout);
     errors as `Msg n, Level s, State t, Line l` and the message. `:out stderr` writes results as
     text into Messages; `:error stdout` keeps errors in Messages because the grid has no text
     pane †; `stdout` / `stderr` otherwise restore the defaults. A file that cannot be opened
     reports "Cannot open the output file `<path>`: `<reason>`." and stops the run †.
   - `!!` output lines appear in Messages as plain text, standard-error lines as errors; the exit
     code is ignored †. The command runs in the script's folder.
   - `:connect`: the batch that contains it and the batches after it run on a new session that
     uses the editor's connection settings (encryption, certificate trust, timeouts) and Query
     Options; `-l` sets the login timeout. Messages shows "Connected to `<server>`." †. The
     session closes at the next `:connect` or when the run ends. A failure reports "Cannot
     connect to `<server>`: `<reason>`" and stops the run †.
4. The editor cannot answer interactive prompts and takes no command-line arguments
   (documented); `:connect -P` without a value fails rather than prompting.
5. Execute, Parse and (P2-001) estimated plan work in this mode (documented: executing,
   parsing, showplan are supported).
6. `:connect` changes are reflected in the status bar and title; the original connection is
   restored when the run ends †. TSDM keeps the editor's own connection in the status bar and
   title during the run and reports the switch in Messages instead; database changes on the
   other server do not change the editor's database †.

## 8. Keyboard shortcuts
None dedicated (rebindable command `Query.SqlCmdMode`).

## 9. SQL it runs
User batches after substitution. Nothing else.

## 10. Linux adaptation
- `!!` runs through `/bin/sh -c` (the reference uses the Windows command processor). Scripts
  written for Windows shells will not run unchanged; the Messages tab says which shell was used
  on the first `!!` of a run: "!! commands run with /bin/sh." †.
- Because `!!` executes local commands, an option "Allow `!!` commands" (default on, with a
  one-time confirmation per file †) can disable them. TSDM asks once per editor before its first
  `!!` run: "This script runs commands on this computer, starting with: `<command>`. Run !!
  commands in this editor?" with Run / Skip †. Skip leaves every `!!` of that run out with
  "Skipped the !! command: `<command>`" and asks again on the next run. The Options setting is
  not added yet.
- `:r` and `:out` paths: `~` expands to the home directory; backslashes in relative paths are
  treated as separators for script portability †.

## 11. Acceptance criteria
- [ ] Query ▸ SQLCMD Mode toggles the mode for the active editor only and command lines get a shaded background.
- [ ] `:setvar db Sales` followed by `USE $(db)` switches to Sales.
- [ ] An undefined `$(x)` reports the undefined-variable error and does not send the batch.
- [ ] `:r other.sql` runs the included file's batches in place.
- [ ] `:on error exit` stops the script at the first failing batch.
- [ ] `!! echo hi` shows `hi` in the results.
- [ ] `:connect otherserver` runs the following batches on that server.
- [ ] IntelliSense is off while the mode is on.
- [ ] With the mode off, a line `:setvar a b` is sent to the server and produces a syntax error.

## 12. Dependencies
QE-002, QE-003, QE-004, QE-005, DLG-010.

## 13. Sources
- https://learn.microsoft.com/sql/tools/sqlcmd/edit-sqlcmd-scripts-query-editor
- https://learn.microsoft.com/ssms/menu-help/options-query-execution
- https://learn.microsoft.com/ssms/scripting/color-coding-in-query-editors
- https://learn.microsoft.com/ssms/scripting/troubleshooting-intellisense
