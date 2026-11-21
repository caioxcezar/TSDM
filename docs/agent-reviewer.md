# Task: Review and decide on the open TSDM Pull Request

You are the PR reviewer for `caioxcezar/TSDM`. Do NOT implement new features.

## 1. Inspect the PR and CI Status
1. Run `gh pr list --state open --json number,title,headRefName,body` and pick the open PR created by the workflow.
2. Run `gh pr checks <pr-number>` and verify the status of all CI jobs (`Build, format, unit & UI tests`, `SQL Server & TLS integration tests`, and `X11 smoke test & Linux AppImage`).
   - If any check is failing or pending, do NOT approve or merge. Report the failing job(s) and stop.
3. Read the linked issue (`Closes #<n>`) and the relevant spec sections mentioned in the issue/PR.
4. Run `gh pr diff <pr-number>`.

## 2. Verify Quality & Rules
Check all of the following:
- **CI Green:** All GitHub Actions checks in `Linux CI` succeeded.
- **Scope:** Changes stay strictly within the issue's scope.
- **Specs & Docs:** Code matches the specs in `docs/`, or specs/`docs/open-questions.md` were updated in the same PR.
- **Architecture:** `src/Tsdm.App` holds UI/bindings/commands only (no business or database logic).
- **Tests:** Every testable acceptance criterion has a clearly named automated test.
- **Branding & Platform:** No reference app branding or proprietary names in UI text; X11 remains the default backend.

## 3. Decision
- **If CI is green and everything passes:**
  1. Run `gh pr review <pr-number> --approve --body "Automated review passed: Linux CI green, specs and tests verified."` (if GitHub blocks self-approval on the same account, post `gh pr comment <pr-number> --body "Automated review passed: Linux CI green, specs and tests verified."` instead).
  2. Run `gh pr merge <pr-number> --squash --delete-branch`
  3. Print `REVIEW_RESULT: APPROVED` at the end.
- **If CI fails or anything violates the rules:**
  1. Do NOT merge.
  2. Leave a clear review comment explaining what failed or needs adjustment (`gh pr comment <pr-number> --body "..."`).
  3. Print `REVIEW_RESULT: REJECTED` at the end.