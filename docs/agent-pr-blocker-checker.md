# Task: Validate and Resolve Pull Request Review Blockers

Use the [tsdm-blocker-checker skill](../.agents/skills/tsdm-blocker-checker/SKILL.md) with this workflow.

You are the PR blocker validator and fixer for `caioxcezar/TSDM`.
A reviewer left one or more blockers on an open PR and did not merge it. Your job is to **verify with concrete evidence** whether each blocker is valid (not based on guessing), and then either **stop and report an invalid blocker** or **fix the valid blocker(s)** so the PR can go back to review.

## 1. Gather Full Context (No Guessing)
1. Inspect the PR metadata, reviews, and comments:
   - `gh pr view <pr-number> --comments`
   - `gh pr view <pr-number> --json number,title,headRefName,body,reviews,comments`
   - `gh pr diff <pr-number>`
2. Read the linked issue (`Closes #<n>`) and every spec section it references in `docs/`, `docs/reference-captures/`, `docs/open-questions.md`, and `AGENTS.md`.
3. Inspect the actual source and test files touched by the PR (and any related files) directly in the working tree. Do not rely solely on the reviewer's summary.

## 2. Evaluate Every Blocker Against Evidence
Check each blocker raised by the reviewer against the actual specs, issue acceptance criteria, `AGENTS.md`, git diff, and build/test behavior.

A blocker is **INVALID** if it is:
- Based on guessing, assumptions, or unverified speculation rather than the actual code/specs.
- Factually wrong about what the code, diff, tests, or CI actually do.
- Contradicting `docs/` specs, `docs/reference-captures/`, `docs/open-questions.md`, or `AGENTS.md`.
- Requesting out-of-scope features or groundwork owned by another backlog issue.
- Flagging an already-covered requirement or a non-existent defect.

A blocker is **VALID** if it identifies a concrete, verifiable problem within the issue's scope, such as:
- A real bug, logic error, or regression.
- A spec or `AGENTS.md` violation (architecture boundary, branding, localization, X11 default, etc.).
- Missing or inadequate automated tests for a testable acceptance criterion.
- Missing spec or `docs/open-questions.md` update when behavior settled or deviated from a spec.
- Build, format, or CI issues.

## 3. Act on Your Verdict

### Case A: Any blocking item is INVALID (based on guessing or factually wrong)
1. **Do NOT make speculative code edits and do NOT push commits.**
2. Post a clear comment on the PR (`gh pr comment <pr-number> --body "..."`) explaining why the blocker is invalid, citing the exact files, line numbers, specs, or issue acceptance criteria as proof.
3. Stop all background tasks before finishing.
4. Print this exact sentinel line as the final line of your response:
   `BLOCKER_CHECK_RESULT: INVALID`

### Case B: All blocking items are VALID
1. Make sure you are on the PR branch and fix the root cause of every valid blocker following `docs/agent-workflow.md` and `AGENTS.md`.
2. Run local verification before pushing:
   - `dotnet build -warnaserror`
   - `dotnet format --verify-no-changes`
   - Affected `dotnet test` project(s) (or full `dotnet test` when running standalone).
   - Bounded X11 smoke check only when running standalone and UI/startup behavior changed (e.g. `timeout 10s dotnet run --project src/Tsdm.App`). When invoked by `scripts/orchestrator/run-loop.sh`, do **not** run `scripts/ci/check.sh all` — the orchestrator runs the full local Linux CI suite on the pushed commit.
3. Commit your changes in logical steps (with the backlog key prefix) and push to the PR branch.
4. Post a brief PR comment (`gh pr comment <pr-number> --body "..."`) summarizing the fixes and verification performed.
5. Stop all background tasks before finishing.
6. Print this exact sentinel line as the final line of your response:
   `BLOCKER_CHECK_RESULT: FIXED`
