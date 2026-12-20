# Task: Implement one TSDM issue, end to end

Use the [tsdm-executor skill](../.agents/skills/tsdm-executor/SKILL.md) with this workflow.

## Context
TSDM (Transactional SQL Database Management) is a Linux desktop clone of a Windows database
administration tool ("the reference app"). Everything needed is in this repo:
- `docs/README.md`: spec index and conventions. The specs are the source of truth.
- `docs/reference-captures/`: exact menus, labels, dialogs and messages from the real app.
- `docs/decisions/ADR-0001-stack.md`: the stack. C# on .NET 10 LTS, Avalonia 12, Dock.Avalonia,
  AvaloniaEdit, Microsoft.Data.SqlClient 7.x, SMO for scripting.
- `docs/open-questions.md`: what is still a best guess (`†`, `UNSPECIFIED (OQ-nnn)`).
- `docs/issue-map.md`: backlog key → GitHub issue number.
- `spikes/`: throwaway prototypes. Read them for ideas; never reference them from product code.
- GitHub issues in `caioxcezar/TSDM`: one per backlog row, with milestones M1–M5, labels,
  acceptance criteria and native "blocked by" dependencies.

**Do exactly one issue per run.** If I name an issue (e.g. "#13" or "F-02"), do that one.
Otherwise pick one as described in step 1.

## 0. Project conventions (`AGENTS.md`)
Contributors may use different coding agents, so the conventions live in **`AGENTS.md`**, the
tool-neutral file many coding agents read. Claude Code gets them through a one-line `CLAUDE.md`
that imports it.

If `AGENTS.md` does not exist at the repo root, create it as part of this issue's PR, and also
create `CLAUDE.md` containing only:
```
@AGENTS.md
```
Never put rules in `CLAUDE.md` itself; `AGENTS.md` is the single source.

`AGENTS.md` contains:
- **Stack and versions:** from ADR-0001.
- **Solution layout**, unless the issue or ADR says otherwise:
  - `src/Tsdm.App`: Avalonia UI only, which issues commands and holds no business logic
  - `src/Tsdm.Core`: commands, settings, models; no UI or database types
  - `src/Tsdm.Data`: the SqlClient session/driver layer
  - `src/Tsdm.Scripting`: SMO
  - `tests/…`: one test project per source project, plus `tests/Tsdm.IntegrationTests`
    (Docker SQL Server) and `tests/Tsdm.UiTests` (Avalonia.Headless)
- **Commands:** build, test, format, run, and starting the SQL test containers.
- **Rules:**
  - Specs win over intuition.
  - UI text never uses the reference app's name or branding; original icons only.
  - Linux runs on Avalonia's default X11 backend; native Wayland is opt-in until F-16 is
    resolved.
  - Branch, commit and PR conventions from this prompt.

- **Workflow:** a link to `docs/agent-workflow.md` (the issue-by-issue workflow, if present).

Keep it short (under ~120 lines) and written for any agent or human; don't rely on features of
one tool. If it exists, follow it, and update it in your PR only when this issue changes a
convention.

## 1. Pick the issue (skip if I named one)
1. Find the earliest milestone (M1 → M5) that still has open issues.
2. Within it, list open issues that are **not assigned** and have **no open PR** referencing
   them, and whose **blocked-by issues are all closed**. Check GitHub's native dependencies,
   the "Blocked by" line in the body, or both.
3. Order: label `priority:must` before `should` before `could`, then `F-` (Foundations) keys
   before others, then the lowest issue number.
4. Take the first. If none is unblocked, report which closed issues are blocking the milestone
   and stop.

Then claim it: `gh issue edit <n> --add-assignee @me`.

## 2. Understand before coding
1. Read the issue body and every linked spec section in full, plus the matching
   `docs/reference-captures/` entries (exact labels, order, shortcuts, sizes).
2. Read the code of the issues it depends on, so you build on what exists instead of
   duplicating it.
3. Note every `†` / `OQ-nnn` the issue touches. Implement the documented best guess and keep it
   easy to change (e.g. a constant or setting, not scattered literals).
4. Post a short plan as an issue comment (5–10 lines: approach, files, tests, risks).

## 3. Implement
- Branch from up-to-date `main`: `issue/<number>-<key>-<short-slug>`, e.g.
  `issue/13-F-02-app-skeleton`.
- **Stay inside the issue's scope.** If you find missing groundwork that another issue owns,
  do the minimum needed and note it in the PR. Do not implement the other issue. If the issue
  is blocked in practice, comment why on the issue, unassign yourself and stop.
- Follow the solution layout and keep UI logic out of `Tsdm.App` beyond binding and
  command calls.
- Check real APIs and package versions on NuGet and docs.avaloniaui.net before using them; pin
  versions centrally (`Directory.Packages.props`).
- Accessibility from the start: give interactive controls an `AutomationProperties.Name` when
  Avalonia cannot derive one.

## 4. Test
- **Every acceptance criterion in the issue gets an automated test where it is testable.**
  Name tests so the criterion is recognizable, e.g. `QE003_F5WithoutSelection_RunsWholeText`.
  - Pure logic: unit tests.
  - Database behavior: integration tests against the Docker SQL Server fixture (2017 minimum,
    plus 2022 and 2025 where behavior differs).
  - UI behavior: Avalonia.Headless tests.
- Criteria that cannot be automated (real IME, Orca speech, compositor scaling, physical drag
  across monitors) go into the PR's **Manual verification** list with exact steps.
- Before opening the PR:
  - Run `dotnet build -warnaserror`, `dotnet format --verify-no-changes`, and the relevant
    `dotnet test` projects, including targeted integration checks for database behavior.
    The reviewer workflow gates approval on the full [Linux CI suite](#linux-ci) after
    the pushed PR head passes review.
  - Manually verify the feature is reachable on X11 when needed. Bound GUI launches with a
    timeout (e.g. `timeout 10s dotnet run --project src/Tsdm.App`) and stop all background tasks.
- For UI screenshots, prefer capturing from `Tsdm.UiTests` or, if using a standalone Avalonia
  `HeadlessUnitTestSession` harness, call `Environment.Exit(0)` immediately after saving the PNGs
  and run the command under `timeout` (otherwise `HeadlessUnitTestSession` keeps a foreground thread
  alive and hangs after writing the files).

### Linux CI

Run `bash scripts/ci/check.sh all` from the repository root to run the same
suite locally. It builds and checks formatting, runs unit and headless UI tests
including the isolated editor latency check, tests SQL Server 2017/2022/2025
and Strict TLS, and smoke-tests X11 and a temporary AppImage.

- Use an x86-64 Linux host with Docker Engine and Docker Compose. The
  [.NET SDK and desktop tools](../scripts/ci/Dockerfile) run in an ephemeral test
  container backed by a persistent NuGet cache volume (`tsdm-ci-nuget`). Compose
  runs the SQL fixtures on a private network without host ports, stops them after
  integration tests finish, and reuses them on subsequent runs.
- The headless UI tests run as up to four processes (`TSDM_CI_UI_SHARDS`). The
  integration tests run in three phases: tests without a `CiGroup` trait, then the
  SMO tests (`[SmoScripting]`) as one process per SQL Server fixture, then the
  `HAS_DBACCESS` scans (`[DatabaseAccessScan]`) alone. Join those collections only
  through these attributes, and give every SMO test the fixture port as its first
  argument; `CiGroupTests` checks both. Don't run SQL tests at the same time as
  other SQL tests on the same server: SQL-side races make them flaky.
- Use `unit`, `integration`, or `packaging` in place of `all` to rerun one
  group, or `reset` to wipe and recreate the persisted SQL containers and TLS
  fixtures. The orchestrator saves output under `.orchestrator/logs/`.
- GitHub-hosted Linux CI is available through **Actions → Linux CI → Run workflow**
  when hosted compute is available. It runs on the selected ref and does not store
  the AppImage.

## 5. Keep the docs true
- If implementing settled a `†` / `UNSPECIFIED` item, update the spec, remove the marker and
  update `docs/open-questions.md` (move it to Resolved if fully settled).
- If you had to deviate from a spec, change the spec in the same PR and explain why in the PR
  body. Never let code and spec disagree silently.

## 6. Pull request
- Commit in small logical steps with messages like `F-02: create solution layout`.
- Push and open a PR against `main` with `gh pr create`:
  - **Title:** `[<KEY>] <issue title>`
  - **Body:**
    - `Closes #<n>`
    - a 2–4 sentence summary
    - the acceptance-criteria checklist from the issue, each item checked and followed by the
      test that proves it, or marked "manual" with the steps
    - **Manual verification** steps
    - screenshots for UI changes (TSDM's own UI, light and dark)
    - spec or open-question changes
    - follow-ups noticed but left out of scope
- Leave the PR **ready for review. Do not merge.** The owner reviews and merges.

## Finish
Before ending your turn, check your active background tasks and terminate any that are still
running (leftover X11 launches, screenshot harnesses, or stalled runners). Non-interactive (`-p`)
sessions cannot exit while background tasks remain alive.

Report:
- the issue, branch and PR link
- which criteria are automated and which are manual
- spec changes
- follow-ups
- the next unblocked issue you would pick
