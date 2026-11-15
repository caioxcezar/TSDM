# P2-013 Agent node

## 1. ID & name
`P2-013` Agent node (jobs, schedules, history)

## 2. Purpose
Shows the engine's job scheduling service in Object Explorer and lets the user create, edit,
start, stop and inspect jobs.

## 3. Phase / Priority
Phase 2. Priority: should for Jobs (list, start/stop, history, T-SQL steps, schedules); could
for Job Activity Monitor, Alerts, Operators, Proxies, Error Logs. Multiserver administration
(master/target servers) is out of scope.

## 4. Layout
Object Explorer subtree (the reference shows this node at the bottom of the server node, with a
suffix when its extended procedures are disabled):

```
⏱ Agent                         (or "Agent (Agent XPs disabled)" with the stopped badge)
├─ 📁 Jobs            └─ 📋 <job name>
├─ 📊 Job Activity Monitor
├─ 📁 Alerts          └─ 🔔 <alert>
├─ 📁 Operators       └─ 👤 <operator>
├─ 📁 Proxies         (list only)
└─ 📁 Error Logs      └─ 📄 Current / Archive #n
```
The source snapshot has 156 pages for this area; only the job-related core is specified.
Detailed field lists are `UNSPECIFIED (OQ-031)` pending a dedicated pass over those pages.

**Job Properties** task dialog (`New Job` / `Job Properties - <name>`), pages: **General**,
**Steps**, **Schedules**, **Alerts**, **Notifications**, **Targets** (hidden).

```
General:   Name [            ]  Owner [sa ▾] [...]  Category [[Uncategorized (Local)] ▾]
           Description [multi-line]   [x] Enabled
           (read-only) Created, Last modified, Last executed
Steps:     grid  Step | Name | Type | On Success | On Failure
           Start step: [1: <name> ▾]     [Move step ↑ ↓] [ New... ] [ Insert... ] [ Edit ] [ Delete ]
Schedules: grid  ID | Name | Enabled | Description | Jobs in schedule
           [ New... ] [ Pick... ] [ Edit ] [ Remove ]
```

**Job Step** dialog, pages General and Advanced: Step name; Type (`Transact-SQL script (T-SQL)`
only in TSDM; other subsystems are listed read-only when they exist); Run as; Database;
Command (multi-line with Open..., Select All, Copy, Paste, Parse); Advanced: On success action
(Go to the next step / Quit the job reporting success / Quit reporting failure / Go to step n),
Retry attempts, Retry interval (minutes), On failure action, Output file, Append output, Log to
table, Include step output in history.

**Job Schedule** dialog: Name; Schedule type (Start automatically when Agent starts / Start
whenever the CPUs become idle / Recurring / One time); Enabled; Frequency: Occurs
(Daily/Weekly/Monthly), Recurs every n, weekday check boxes; Daily frequency: Occurs once at /
Occurs every n (hours|minutes|seconds) starting at … ending at …; Duration: Start date, End
date / No end date; Summary description text. (The four schedule types match the documented
list.)

**Log File Viewer** (job history): left check tree of jobs; grid `Date | Step ID | Server | Job
Name | Step Name | Notifications | Message | Duration | Sql Severity | Sql Message ID …` with
expandable rows per run; detail pane with the selected row's message; toolbar Load Log, Export,
Refresh, Filter..., Search..., Stop, Delete.

## 5. Controls
Described per dialog above. Job node icon states: enabled, disabled (grayed), running (play
badge) †.

## 6. Menus & context menus
- Agent node: `Start` / `Stop` / `Restart` are **not** offered (service control is out of
  scope); `Refresh`; `Properties` (read-only summary).
- Jobs folder: `New Job...` · `Manage Job Categories` (could) · `Filter ▸` · `Refresh`.
- Job: `New Job...` · `Start Job at Step...` · `Stop Job` · `Script Job as ▸` · `View History` ·
  `Enable` / `Disable` · `Rename` · `Delete` · `Refresh` · `Properties`.
- Script As target `Agent Job ...` (OE-006) and task dialog `Script Action to Job`: open New Job
  pre-filled with one T-SQL step containing the script.

## 7. Behavior
1. The node appears only on engines that have the service (not on single-database cloud
   endpoints or express editions).
2. Start Job at Step: with one step it starts immediately; with several it asks for the step.
   A small progress dialog shows `Start Job` / `Execute job` actions with status until the job
   finishes or the user closes it (the job keeps running).
3. Job Activity Monitor: grid of all jobs with Name, Enabled, Status (Idle/Executing), Last Run
   Outcome, Last Run, Next Run, Category, Runnable, Scheduled; toolbar Refresh, Filter...;
   auto-refresh option (documented pages exist for filter and refresh settings).
4. All job dialogs support the Script button.

## 8. Keyboard shortcuts
Tree keys (SH-007 §7.9).

## 9. SQL it runs
Reads: `msdb.dbo.sysjobs`, `sysjobsteps`, `sysjobschedules`, `sysschedules`, `sysjobhistory`,
`sysjobactivity`, `syscategories`, `sysalerts`, `sysoperators`, `sysproxies`;
`sys.dm_server_services` / `sp_configure 'Agent XPs'` for state.
Writes: `msdb.dbo.sp_add_job`, `sp_update_job`, `sp_delete_job`, `sp_add_jobstep`,
`sp_update_jobstep`, `sp_delete_jobstep`, `sp_add_jobschedule` / `sp_add_schedule`,
`sp_attach_schedule`, `sp_detach_schedule`, `sp_add_jobserver`, `sp_start_job`, `sp_stop_job`,
`sp_purge_jobhistory`.

## 10. Linux adaptation
- Starting/stopping the service itself is done with the host's service manager, outside TSDM.
- Step types that depend on Windows subsystems (operating-system command with Windows shell,
  PowerShell, ActiveX, package execution) are shown read-only if present and cannot be created.
- "net send" and pager notifications are not offered; e-mail only.

## 11. Acceptance criteria
- [ ] A server with the service shows an Agent node with Jobs, Job Activity Monitor, Alerts, Operators, Proxies, Error Logs.
- [ ] New Job with one T-SQL step and a daily schedule creates the job; it appears under Jobs.
- [ ] Start Job at Step runs the job and reports its outcome.
- [ ] View History lists past runs with step messages.
- [ ] Disable changes the job's icon and `enabled` flag.
- [ ] Script Job as ▸ CREATE To produces `sp_add_job` / `sp_add_jobstep` / `sp_add_schedule` calls.
- [ ] No service start/stop commands are present.

## 12. Dependencies
OE-001, OE-002, OE-004, OE-006, DLG-002.

## 13. Sources
- https://learn.microsoft.com/ssms/agent/sql-server-agent
- https://learn.microsoft.com/ssms/agent/create-a-job
- https://learn.microsoft.com/ssms/agent/create-a-transact-sql-job-step
- https://learn.microsoft.com/ssms/agent/create-and-attach-schedules-to-jobs
- https://learn.microsoft.com/ssms/agent/view-the-job-history
- https://learn.microsoft.com/ssms/agent/job-activity-monitor
- https://learn.microsoft.com/ssms/agent/start-a-job
- https://learn.microsoft.com/ssms/tutorials/ssms-configuration (screenshot showing the node and its disabled suffix)
