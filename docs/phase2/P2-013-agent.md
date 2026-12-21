# P2-013 SQL Server Agent node

## 1. ID & name
`P2-013` SQL Server Agent node (jobs, schedules, alerts, operators, proxies, history)

## 2. Purpose
Shows the engine's job scheduling service in Object Explorer and lets the user create, edit,
start, stop and inspect jobs, and manage the schedules, alerts, operators and proxies jobs use.

## 3. Phase / Priority
Phase 2. Priority: should for Jobs (list, properties, T-SQL steps, schedules, start/stop,
history) and Job Activity Monitor; could for Alerts, Operators, Proxies, Agent Properties and the
Agent error logs. Multiserver administration (master/target servers, the job Targets page) is out
of scope.

## 4. Layout

### Object Explorer subtree
Node text `SQL Server Agent`; with the Agent extended procedures disabled the text becomes
`SQL Server Agent (Agent XPs disabled)` and the icon gets the stopped badge (version 21 and 22
screenshots).

```
⏱ SQL Server Agent
├─ 📁 Jobs                 └─ 📋 <job>
├─ 📊 Job Activity Monitor
├─ 📁 Alerts               └─ 🔔 <alert>
├─ 📁 Operators            └─ 👤 <operator>
├─ 📁 Proxies              └─ 📁 <subsystem> └─ 🪪 <proxy>
└─ 📁 Error Logs           └─ 📄 Current / Archive #n
```

Proxies holds one folder per Agent subsystem in `msdb.dbo.syssubsystems` (`sysproxysubsystem` ⨝
`syssubsystems`), in `subsystem_id` order, then `Unassigned Proxies`.
- `TSQL` gets no folder, because T-SQL job steps cannot run as a proxy.
- Each folder lists the proxies active in that subsystem A–Z. A proxy active in several subsystems
  appears under each one; a proxy active in none appears under `Unassigned Proxies`.
- Folder text TSDM †: `ActiveX Script`, `Operating system (CmdExec)`, `Replication Snapshot`,
  `Replication Transaction-Log Reader`, `Replication Distributor`, `Replication Merge`,
  `Replication Queue Reader`, `SQL Server Analysis Services Query`, `SQL Server Analysis Services
  Command`, `SQL Server Integration Services Package`, `PowerShell`. Any other subsystem shows its
  catalog name. On the 2022 Linux fixture the list is CmdExec, the five replication subsystems,
  the two Analysis Services subsystems and PowerShell.
- One query fills Proxies and all its folders. Refresh on a subsystem folder or `Unassigned Proxies`
  reloads Proxies.

### Job Properties (task dialog, DLG-002)
Title `New Job` or `Job Properties - <name>`. Pages (documented): **General**, **Steps**,
**Schedules**, **Alerts**, **Notifications**, **Targets** (hidden; multiserver).

```
General
| Name:        [NightlyBackups                                  ]                      |
| Owner:       [sa                                     ] [ ... ]                       |
| Category:    [[Uncategorized (Local)]               ▾] [ ... ]                         |
| Description: [                                                ]  (multi-line)        |
| [x] Enabled                                                                          |
| Source: (master server)  Created: …  Last modified: …  Last executed: …              |
| [ View Job History ]                                                                 |
Steps
| Job step list:                                                                       |
| Step | Name           | Type                         | On Success     | On Failure   |
| 1    | Backup Sales   | Transact-SQL script (T-SQL)  | Go to next step| Quit failure |
| Move step: [↑][↓]   Start step: [1:Backup Sales ▾]                                    |
|                                   [ New... ] [ Insert... ] [ Edit... ] [ Delete ]    |
Schedules
| Schedule list:  ID | Name | Enabled | Description                                     |
|                                   [ New... ] [ Pick... ] [ Edit... ] [ Remove ]      |
Alerts
| Alert list:  Name | Type | Enabled                    [ Add... ] [ Edit... ] [ Remove ] |
Notifications
| Actions to perform when the job completes:                                           |
| [ ] E-mail:  [operator ▾]  [When the job fails ▾]                                    |
| [ ] Page:    [operator ▾]  [When the job fails ▾]                                    |
| [ ] Write to the Windows Application event log  [When the job fails ▾]               |
| [ ] Automatically delete job  [When the job succeeds ▾]                              |
```
Field names, buttons and dependencies are documented; layout captured in version 22.12
(D-JOBPROPS): label column left, controls right, `Write to the Windows Application event log`
checked by default with `When the job fails` (on a Linux-hosted engine TSDM still shows the
row; the engine decides where the entry goes). Condition lists: `When the job
succeeds`, `When the job fails`, `When the job completes` (documented values).

### Job Step Properties
Title `New Job Step` / `Job Step Properties - <step>`. Pages **General** and **Advanced**
(documented).

```
General
| Step name: [Backup Sales                                       ]                    |
| Type:      [Transact-SQL script (T-SQL)                        ▾]                   |
| Run as:    [                                                   ▾]                   |
| Database:  [master                                             ▾]                   |
| Command:   +--------------------------------------------------+                    |
|            | BACKUP DATABASE [Sales] TO DISK = N'…'            |                    |
|            +--------------------------------------------------+                    |
|            [ Open... ] [ Select All ] [ Copy ] [ Paste ] [ Parse ]                  |
Advanced
| On success action: [Go to the next step                         ▾]                   |
| Retry attempts: [0 ⇅]   Retry interval (minutes): [0 ⇅]                              |
| On failure action: [Quit the job reporting failure              ▾]                   |
| Transact-SQL script (T-SQL)                                                          |
|   Output file: [                              ] [...] [ View ]                      |
|   [ ] Append output to existing file                                                 |
|   [ ] Log to table  [ View ]   [ ] Append output to existing entry in table         |
|   [ ] Include step output in history                                                 |
|   Run as user: [                               ] [...]                               |
```
Action lists: `Go to the next step`, `Quit the job reporting success`, `Quit the job reporting
failure`, `Go to step: [<n>] <name>` †.
TSDM shows the two pages as tabs †. Run as lists `SQL Server Agent Service Account` and the proxies
granted to CmdExec, and is enabled for CmdExec steps only; Database, Parse and the Log to table /
Include step output in history / Run as user options are for T-SQL steps; CmdExec steps get
`Process exit code of a successful command` †. Step names are unique in the job, compared
case-insensitively. Parse runs the command under `SET PARSEONLY ON` on the dialog's connection.
The Owner and Category `...` buttons and the Output file `...` / `View` buttons are omitted for now †.

### Job Schedule Properties
Title `New Job Schedule` / `Job Schedule Properties - <name>` (documented fields):

```
| Name: [Nightly                  ]   Jobs in schedule: [ ... ]                         |
| Schedule type: [Recurring                       ▾]   [x] Enabled                       |
| One-time occurrence:  Date: [2026-11-16 📅]  Time: [02:00:00 ⇅]                       |
| Frequency:  Occurs: [Weekly ▾]  Recurs every: [1 ⇅] week(s) on                        |
|             [x] Monday [ ] Tuesday … [ ] Sunday                                       |
|             (Monthly: (•) Day [1] of every [1] month(s)  ( ) The [first ▾][Monday ▾]   |
|              of every [1] month(s))                                                   |
| Daily frequency: (•) Occurs once at: [02:00:00]                                       |
|                  ( ) Occurs every: [1 ⇅][hour(s) ▾] Starting at: [..] Ending at: [..]  |
| Duration: Start date: [2026-11-16 📅]   ( ) End date: [ … 📅]  (•) No end date        |
| Summary — Description: Occurs every week on Monday at 02:00:00. Schedule will be used  |
|           starting on 16/11/2026.                                                     |
```
Schedule types (documented): `Start automatically when SQL Server Agent starts`, `Start whenever
the CPUs become idle`, `Recurring`, `One time`. **Pick Schedule for Job** (Pick... button) lists
schedules owned by the job owner with Name, Enabled, Description, Jobs in schedule (link) and a
Properties button (documented).
- TSDM †: Occurs offers `Daily`, `Weekly` and `Monthly`. Monthly is `Day [n] of every [m] month(s)` or
  `The [first|second|third|fourth|last] [Monday…Sunday|day|weekday|weekend day] of every [m] month(s)`.
  Occurs every takes `hour(s)` (1–24), `minute(s)` (1–1440) or `second(s)` (10–86400).
  The schedule type enables its sections:
  One time enables One-time occurrence, and Recurring enables Frequency, Daily frequency and Duration.
  A new schedule is Recurring, weekly on today's weekday, once at 00:00:00, starting today with no end date.
  OK requires a name, at least one weekday for Weekly, an end date no earlier than the start date and an
  ending time later than the starting time.
- The Summary reads `Occurs every week on Monday at 02:00:00. Schedule will be used starting on <date>.` †:
  times as 24-hour `HH:mm:ss`, dates in the UI culture's short format. Other forms are `Occurs every <n> day(s)`,
  `every <n> week(s) on <days>`, `every month on day <d> of that month`, `on the <first> <Monday> of that month`, and
  `every <n> hour(s) between <start> and <end>`. The duration ends `Schedule will be used between <start> and <end>.`
  One time reads `Occurs on <date> at <time>.`, and the other two types repeat their type text with a period.
  The Schedules page and Pick Schedule for Job show the same text in Description.
- The Jobs in schedule `...` button of the schedule dialog is not offered yet. Pick Schedule for Job shows
  Jobs in schedule as a count, omits schedules already in the list, and opens Properties read-only †.

### Alert Properties (could)
Pages **General**, **Response**, **Options** (documented), plus **History**.
- General: Name, Enable, Type (`SQL Server event alert`, `SQL Server performance condition
  alert`; the WMI type is not offered). Event alert: Database name (`<all databases>` or one),
  `(•) Error number` / `( ) Severity`, `[ ] Raise alert when message contains` + Message text.
  Performance condition: Object, Counter, Instance, Alert if counter (`falls below`, `becomes
  equal to`, `rises above`), Value.
- Response: `[ ] Execute job` + job list + New Job... + View Job...; `[ ] Notify operators` + grid
  `Operator | E-mail | Pager` + New Operator... + View Operator....
- Options: Include alert error text in `[ ] E-mail` `[ ] Pager`; Additional notification message
  to send; Delay between responses `Minutes` `Seconds` (0/0 = respond every time).
- TSDM †: Severity lists `001`…`025`; Object / Counter / Instance come from
  `sys.dm_os_performance_counters`, and a stored counter the server no longer reports stays selectable.
  The Response grid lists every operator; an operator with neither box checked has no notification.
  New Job... / View Job... / New Operator... / View Operator... stay disabled until those dialogs
  exist, and the History page is not shown yet. OK and Script use `sp_add_alert` or
  `sp_update_alert` (every field, `@new_name` on rename, `N''` and the empty job id to clear) followed by
  `sp_add_notification` / `sp_update_notification` / `sp_delete_notification` for the operators that
  changed, run in one transaction. Changing alerts needs sysadmin. The Alerts folder lists
  `sysalerts` A–Z with a bell icon; a disabled alert shows the disabled badge.

### Operator Properties (could)
Pages **General**, **Notifications**, **History** (documented). General: Name, Enabled, E-mail
name, Pager e-mail name, Pager on duty schedule (Monday…Sunday check boxes with Workday begin /
Workday end times). Notifications: `(•) Alerts ( ) Jobs` and a list with E-mail / Pager check
boxes. The reference's Net send address and net send notifications are omitted.
- TSDM †: the five weekday boxes share one Workday begin / end row (`Monday – Friday`); Saturday and
  Sunday have their own; times are enabled for checked days and saved as `HHMMSS`. Notifications ▸
  Alerts lists every alert and edits its E-mail / Pager boxes (`sp_add_notification` /
  `sp_update_notification` / `sp_delete_notification`); Notifications ▸ Jobs lists the jobs that e-mail or
  page the operator read-only, since each job picks its operators on its own Notifications page. OK and
  Script use `sp_add_operator` or `sp_update_operator` (`@new_name` on rename, `N''` clears an
  address) in one transaction; the History page is not shown yet. Operators list A–Z with the user icon
  (disabled badge when disabled); the item menu is New Operator... · Script Operator as ▸ · Rename ·
  Delete · Refresh · Properties, with Script, Rename and Delete disabled until their items land.

### Proxy Account Properties (could)
Pages **General**, **Principals**, **References** (documented). General: Proxy name, Credential
name + `...` (Select Credential), Description, `Active to the following subsystems` check list
(TSDM: `Operating system (CmdExec)` only, see Linux adaptation), `Reassign job steps to`.
- TSDM †: Credential name is a list of `sys.credentials` (no `...` picker); `Reassign job steps to` is
  not offered yet. Principals lists SQL Server logins (sysadmin members excluded, they can always use
  every proxy), fixed server roles and msdb roles as check boxes; References lists the job steps that
  run as the proxy, read-only. OK and Script use `sp_add_proxy` or `sp_update_proxy` (`@new_name` on
  rename), then `sp_grant_proxy_to_subsystem` / `sp_revoke_proxy_from_subsystem` and
  `sp_grant_login_to_proxy` / `sp_revoke_login_from_proxy` for what changed, in one transaction.
  `sp_update_proxy` cannot clear a description, so emptying one is refused with a message. A Linux
  engine without Active Directory rejects every proxy credential (error 14529, "not a valid Windows
  user"); TSDM shows the server error and nothing is saved. Proxies list A–Z in their subsystem
  folders (§4) with an original proxy icon (disabled badge when disabled). After OK, TSDM reloads
  Proxies and selects the proxy in the first folder that holds it. The item menu is New Proxy... ·
  Script Proxy as ▸ · Rename · Delete · Refresh · Properties, with Script, Rename and Delete
  disabled until their items land.

### Job Activity Monitor
Document tab `Job Activity Monitor - <server>` with a grid (documented columns): Name, Enabled
(yes/no), Status, Last Run Outcome, Last Run, Next Run, Category, Runnable (Yes/No), Scheduled
(Yes/No). Toolbar: Refresh, Filter... (filter by name, category, enabled, status, outcome,
runnable, scheduled), and auto-refresh settings †. Right-click a job: Start Job at Step...,
Stop Job, Enable, Disable, Refresh, View History, Properties.
TSDM reads the rows from `msdb.dbo.sp_help_job`. Status is `current_execution_status` (`Executing`,
`Waiting for thread`, `Between retries`, `Idle`, `Suspended`, `Performing completion actions`;
other values read as Idle). Last Run Outcome is `last_run_outcome` (`Failed`, `Succeeded`,
`Canceled`, `Unknown` for jobs that never ran). Runnable means the job has a step and a target
server, and Scheduled means it has a schedule †. Headers sort on click (▲/▼); rows start sorted by
Name. Filter... opens `Filter Settings` with `Name contains`, Category, Enabled, Status, Last run
outcome, Runnable and Scheduled, each `(All)` by default, plus `Clear Filter`. The toolbar says
`No filter applied` or `Filter applied`. The status line shows the job count and the refresh time,
or the read error. F5 refreshes. Stop Job is enabled while the job is not idle; Enable and Disable
follow the row. View History and Properties stay disabled until their dialogs land. Auto-refresh
is not offered yet †.

### Log File Viewer (job history and Agent error logs)
Document tab `Log File Viewer - <server>`:
```
| Select logs           | [Load Log] [Export] [⟳ Refresh] [▽ Filter...] [🔍 Search...] [■ Stop] [Delete] |
| [x] Job History       | Log file summary: No filter applied                                      |
|   [x] NightlyBackups  | Date              | Step ID | Server | Job Name | Step Name | Message …    |
| [ ] SQL Server Agent  | ⊞ 16/11/2026 02:00| 0       | srv01  | Nightly… | (Job outcome) | The job…   |
|                       |-------------------------------------------------------------------------|
|                       | Selected row details:  (full message text)                              |
```
Columns †: Date, Step ID, Server, Job Name, Step Name, Notifications, Message, Duration, Sql
Severity, Sql Message ID, Operator Emailed, Retries Attempted. Job runs are expandable to show
their steps. Refresh and Filter are documented.
TSDM reads `msdb.dbo.sysjobhistory` for the checked jobs. A run is its step 0 (job outcome) row with
the step rows written since the job's previous outcome, newest run first. Steps written after the
last outcome show as an `In progress` run. Runs start collapsed; ⊞/⊟ or +/− and →/← expand and
collapse them, and steps list newest first. Step Name reads `(Job outcome)` on run rows. The Message
cell shows the first line, and Selected row details shows the full text. Notifications reads
`Notified: <operators>` from the emailed and paged operators. View History on a job checks only that
job; on the Jobs folder it checks every job. A second View History reuses the server's tab and adds
the job. Checking `Job History` checks every job. Filter... (`Filter Settings`) offers Start date,
End date (whole day), Computer, Message contains (any row of the run) and Outcome (Failed,
Succeeded, Retry, Canceled, In progress), plus `Clear Filter`. The summary reads
`<No filter applied | Filter applied>. <n> runs.` (or `<n> entries.` / `<n> runs, <m> entries.` when
SQL Server Agent error logs are checked). Stop cancels a running read. Checking `SQL Server Agent`
or any archive (`Current`, `Archive #n`) loads `master.sys.xp_readerrorlog <n>, 2` entries sorted
newest-first alongside any checked job runs, showing the archive label, error level (`Error`,
`Warning`, `Information`) and first line in the grid with the full text in Selected row details.
`View Agent Log` on `SQL Server Agent ▸ Error Logs ▸ Current / Archive #n` opens or reuses the
server's Log File Viewer tab with that archive checked; on Linux engines where `xp_enumerrorlogs 2`
omits archive 0 (`sqlagent.out`), TSDM always includes `Current`. Load Log, Export, Search...,
Delete and the user filter are not offered yet †.

### SQL Server Agent Properties (could)
Pages (documented names and fields):

| Page | Fields |
| --- | --- |
| General | Service state (read-only); Auto restart SQL Server if it stops unexpectedly; Auto restart SQL Server Agent if it stops unexpectedly; Error log: File name + `...`, Include execution trace messages, Write OEM file; Net send recipient (omitted) |
| Advanced | SQL Server event forwarding: Forward events to a different server, Server, Unhandled events / All events, If event has severity at or above; Idle CPU condition: Define idle CPU condition, Average CPU usage falls below (%), And remains below this level for (seconds) |
| Alert System | Mail session: Enable mail profile, Mail system, Mail profile; Pager e-mails: address formatting (To line, Cc line prefix/suffix, Subject prefix/suffix), Include body of e-mail in notification message; Fail-safe operator: Enable, Operator, Notify using; Token replacement: Replace tokens for all job responses to alerts |
| Job System | Shutdown time-out interval (seconds); Use a non-administrator proxy account (omitted on Linux) |
| Connection | Alias local host server; Use Windows Authentication / Use SQL Server Authentication (Login, Password) |
| History | Limit size of job history log; Maximum job history log size (rows); Maximum job history rows per job; Remove agent history older than (n Days/Weeks/Months) |

- TSDM †: reads `msdb.dbo.sp_get_sqlagent_properties`, `msdb.dbo.sp_MSgetalertinfo`, Database Mail
  settings (`xp_instance_regread`), `sys.dm_server_services`, `msdb.dbo.sysmail_profile` and
  `msdb.dbo.sysoperators`. OK and Script emit only changed parameters for
  `sp_set_sqlagent_properties`, `sp_MSsetalertinfo` (pager templates use `<#A#>`) and, when checked,
  a one-time `sp_purge_jobhistory @oldest_date = ...`. Non-sysadmin logins open the dialog
  read-only. The Error log file `...` browser button is omitted. `Error Logs ▸ Configure` opens
  `Configure SQL Server Agent Error Logs - <server>` (file path, Write OEM error log, Errors /
  Warnings / Information logging levels); `Error Logs ▸ Recycle` runs `sp_cycle_agent_errorlog` and
  refreshes the folder.

## 5. Controls
Described per dialog above.

## 6. Menus & context menus
- SQL Server Agent node: `New ▸` (`Job...`, `Schedule...`, `Operator...`, `Alert...`) · `---` ·
  `Refresh` · `Properties` (OE-004 §6, C-AGENT). `Start` / `Stop` / `Restart` are **not** offered
  (service control is out of scope); Job Activity Monitor is opened from its own node.
- Job Activity Monitor node: **`View Job Activity`** · `---` · `Refresh` (C-JOBACTIVITY).
- Jobs folder: `New Job...` · `Manage Job Categories` · `---` · `View History` · `---` ·
  `Filter ▸` · `---` · `Refresh`.
- Job: `New Job...` · `Start Job at Step...` · `Stop Job` · `Script Job as ▸` · `View History` ·
  `---` · `Enable` / `Disable` · `---` · `Rename` · `Delete` · `---` · `Refresh` · `Properties`.
- Alerts / Operators / Proxies folders: `New Alert...` / `New Operator...` / `New Proxy...`,
  `Refresh` (Proxies' subsystem folders and `Unassigned Proxies` too); item: `Enable`/`Disable`
  (alerts), `Rename`, `Delete`, `Script ... as ▸`, `Properties`.
- Error Logs folder: `Configure`, `Recycle`, `Refresh`; log entry: `View Agent Log`.
- Script As target `Agent Job ...` (OE-006) and task dialog `Script Action to Job` (DLG-002) open
  New Job pre-filled with one T-SQL step containing the script.

## 7. Behavior
1. The node appears only when the engine has the Agent service (not on single-database cloud
   endpoints or Express editions).
2. **Enabled** off: the job does not run on schedules or alerts but can still be started manually
   (documented).
3. **Steps.** New adds below the selection, Insert above (documented); without a selection New adds
   at the end and Insert at the top †. Deleting a step deletes its output log (documented). Start
   step chooses the first step. Go-to targets follow their step when ids change; a step that went
   to a deleted step falls back to `Go to the next step` / `Quit the job reporting failure`, and
   deleting the start step makes the first step the start †. OK changes only what changed: removed
   and moved steps are deleted (`sp_delete_jobstep`, highest id first), kept steps are updated in
   place (`sp_update_jobstep`, so their output logs survive), new steps are added at their final
   ids, then go-to targets and `@start_step_id` are set. A new job is created with `sp_add_job`,
   `sp_add_jobstep`, `sp_update_job @start_step_id` and `sp_add_jobserver @server_name = N'(local)'`.
   All statements run in one transaction (`SET XACT_ABORT ON`, `TRY`/`CATCH`, rollback and rethrow) †.
4. **Schedules.** New creates and attaches a schedule; Pick attaches an existing one with the same
   owner; Remove detaches and deletes the schedule if no other job uses it (documented). OK runs the page's
   changes in the job's transaction †: `sp_detach_schedule @delete_unused_schedule = 1` for removed
   schedules, `sp_add_schedule` + `sp_attach_schedule` for new ones, and `sp_attach_schedule @schedule_id` for
   picked ones. Edit... updates the schedule in place with only the changed fields (`sp_update_schedule`,
   `@new_name` on rename), so other jobs that share it see the change. Picking a schedule removed in the same
   dialog cancels the removal.
5. **Step output.** Output file is available only to sysadmin (documented); Log to table writes to
   `msdb.dbo.sysjobstepslogs`, and its View button works after the step ran once (documented).
6. **Start Job at Step...**: one step → starts immediately; several → asks for the start step
   (`Start Job on '<server>'`, a list of `<id>: <step name>`, Start / Cancel). A progress dialog
   `Start Jobs - <server>` shows `Start Job '<name>'` and `Execute job '<name>'` with status until the
   job finishes or the dialog is closed (the job keeps running). TSDM polls
   `msdb.dbo.sp_help_jobactivity` every second † and treats the run as finished once its stop time is
   no earlier than its request time. **Stop Job** shows `Stop Jobs - <server>` with one
   `Stop Job '<name>'` row.
7. **View History** opens the Log File Viewer filtered to the job; Refresh reloads; Filter...
   narrows by date, user, computer, message text and outcome (documented actions).
8. Every dialog supports the Script button (DLG-002). Script Job as ▸ CREATE To writes the
   `sp_add_job` / `sp_add_jobstep` / `sp_add_schedule` + `sp_attach_schedule` / `sp_add_jobserver`
   script that recreates the job (a fresh copy of each attached schedule); DROP To writes
   `sp_delete_job @delete_unused_schedule = 1`; DROP And CREATE writes both, separated by `GO`.
   Each opens in a new query window †.
9. Changes require membership in sysadmin or the msdb Agent roles (SQLAgentUserRole,
   SQLAgentReaderRole, SQLAgentOperatorRole); without it the dialogs open read-only.

## 8. Keyboard shortcuts
Tree keys (SH-007 §7.9); grid keys in Job Activity Monitor and the Log File Viewer (RS-001).

## 9. SQL it runs
Reads: `msdb.dbo.sysjobs`, `sysjobsteps`, `sysjobschedules`, `sysschedules`, `sysjobhistory`,
`sysjobactivity`, `sysjobs_view` (Jobs folder), `sp_help_jobstep`, `sp_help_jobactivity`,
`syscategories`, `sysalerts`, `sysoperators`, `sysproxies`,
`sysproxysubsystem`, `sysjobstepslogs`, `sys.dm_server_services` and
`sys.configurations (name = 'Agent XPs')` for the node state, `msdb.dbo.sp_help_jobhistory`.
Writes: `msdb.dbo.sp_add_job`, `sp_update_job`, `sp_delete_job`, `sp_add_jobstep`,
`sp_update_jobstep`, `sp_delete_jobstep`, `sp_add_schedule`, `sp_update_schedule`,
`sp_attach_schedule`, `sp_detach_schedule` (`@delete_unused_schedule = 1`), `sp_add_jobserver`, `sp_start_job`, `sp_stop_job`,
`sp_purge_jobhistory`, `sp_add_alert`, `sp_update_alert`, `sp_add_notification`,
`sp_add_operator`, `sp_update_operator`, `sp_add_proxy`, `sp_grant_proxy_to_subsystem`,
`sp_set_sqlagent_properties`, `sp_cycle_agent_errorlog`.

## 10. Linux adaptation
- Starting/stopping the Agent service is done with the host's service manager, outside TSDM.
- Step types that depend on Windows (PowerShell, ActiveX script, package execution) and the
  replication and multidimensional step types are shown read-only when an existing job has them
  and cannot be created. New steps offer `Transact-SQL script (T-SQL)` and `Operating system
  (CmdExec)`. On Linux-hosted engines CmdExec runs on the server host's shell.
- Net send notifications, the Windows event-log notification on Linux-hosted engines, WMI alerts
  and the non-administrator proxy account are omitted.

## 11. Acceptance criteria
- [ ] A server with the Agent service shows `SQL Server Agent` with Jobs, Job Activity Monitor, Alerts, Operators, Proxies, Error Logs; with Agent XPs disabled the node text says so.
- [ ] New Job shows the pages General, Steps, Schedules, Alerts, Notifications with the documented fields.
- [ ] Creating a job with one T-SQL step and a weekly Monday 02:00 schedule stores the job; the schedule summary text describes the recurrence.
- [ ] New adds a step below the selected one; Insert adds one above.
- [ ] Remove on a schedule shared by another job only detaches it; on an unshared schedule it also deletes it.
- [ ] Disabling a job keeps it startable with Start Job at Step.
- [ ] Start Job at Step on a two-step job asks for the start step and shows progress until completion.
- [ ] View History opens the Log File Viewer with the job's runs, expandable to steps; Refresh and Filter work.
- [ ] Job Activity Monitor lists every job with the documented columns.
- [ ] Script Job as ▸ CREATE To produces `sp_add_job`, `sp_add_jobstep`, `sp_add_schedule` and `sp_attach_schedule` calls that recreate the job.
- [ ] No service start/stop commands are present.

## 12. Dependencies
OE-001, OE-002, OE-004, OE-006, DLG-002, RS-001.

## 13. Sources
- Reference captures (version 22.12): `docs/reference-captures/context-menus.md` C-AGENT, C-AGENT-NEW, C-AGENT-MSA, C-JOBS, C-JOB, C-JOBACTIVITY; `dialogs.md` D-JOBPROPS (General, Steps, Schedules, Notifications pages).
- https://learn.microsoft.com/ssms/agent/sql-server-agent
- https://learn.microsoft.com/ssms/agent/jobs-node-sql-server-agent-f1-help
- https://learn.microsoft.com/ssms/agent/job-properties-new-job-general-page
- https://learn.microsoft.com/ssms/agent/job-properties-new-job-steps-page
- https://learn.microsoft.com/ssms/agent/job-properties-new-job-schedules-page
- https://learn.microsoft.com/ssms/agent/job-properties-new-job-alerts-page
- https://learn.microsoft.com/ssms/agent/job-properties-new-job-notifications-page
- https://learn.microsoft.com/ssms/agent/job-properties-new-job-targets-page
- https://learn.microsoft.com/ssms/agent/job-step-properties-new-job-step-general-page
- https://learn.microsoft.com/ssms/agent/job-step-properties-new-job-step-advanced-page
- https://learn.microsoft.com/ssms/agent/new-job-schedule-job-schedule-properties
- https://learn.microsoft.com/ssms/agent/pick-schedule-for-job
- https://learn.microsoft.com/ssms/agent/alert-properties-new-alert-general-page
- https://learn.microsoft.com/ssms/agent/alert-properties-new-alert-response-page
- https://learn.microsoft.com/ssms/agent/alert-properties-new-alert-options-page
- https://learn.microsoft.com/ssms/agent/operator-properties-new-operator-general-page
- https://learn.microsoft.com/ssms/agent/operator-properties-new-operator-notifications-page
- https://learn.microsoft.com/ssms/agent/proxy-account-properties-new-proxy-account-general-page
- https://learn.microsoft.com/ssms/agent/job-activity-monitor
- https://learn.microsoft.com/ssms/agent/view-the-job-history
- https://learn.microsoft.com/ssms/agent/sql-server-agent-properties-general-page (and advanced, alert-system, job-system, connection, history pages)
- https://learn.microsoft.com/ssms/agent/configure-sql-server-agent-error-logs-general-page
- Screenshots in `research/screenshots/`: `git menu option.png`, `object-explorer.png`, `unified-settings.gif` (node text and disabled state).
