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
   - Until P-24 adds them, `:r`, `:connect`, `:on error`, `:error`, `:out`, `:exit`, `:quit` and
     `!!` also produce the "Command is not supported." warning and are skipped.
4. The editor cannot answer interactive prompts and takes no command-line arguments
   (documented); `:connect -P` without a value fails rather than prompting.
5. Execute, Parse and (P2-001) estimated plan work in this mode (documented: executing,
   parsing, showplan are supported).
6. `:connect` changes are reflected in the status bar and title; the original connection is
   restored when the run ends †.

## 8. Keyboard shortcuts
None dedicated (rebindable command `Query.SqlCmdMode`).

## 9. SQL it runs
User batches after substitution. Nothing else.

## 10. Linux adaptation
- `!!` runs through `/bin/sh -c` (the reference uses the Windows command processor). Scripts
  written for Windows shells will not run unchanged; the Messages tab says which shell was used
  on the first `!!` of a run.
- Because `!!` executes local commands, an option "Allow `!!` commands" (default on, with a
  one-time confirmation per file †) can disable them.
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
