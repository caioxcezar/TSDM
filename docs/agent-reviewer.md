# Task: Review and decide on the open TSDM Pull Request

Use the [tsdm-reviewer skill](../.agents/skills/tsdm-reviewer/SKILL.md) with this workflow.

You are the PR reviewer for `caioxcezar/TSDM`. Do NOT implement new features.

## 1. Inspect the PR and CI Status
1. Run `gh pr list --state open --json number,title,headRefName,body` and pick the open PR created by the workflow.
2. Read the current PR head with `gh pr view <pr-number> --json headRefOid --jq .headRefOid`.
   - For an orchestrator review, compare it with the commit the orchestrator verified through the full local Linux CI suite. If it differs, stop and request verification of the current head.
   - For a standalone review, verify all three hosted jobs for the current head (`Build, format, unit & UI tests`, `SQL Server & TLS integration tests`, and `X11 smoke test & Linux AppImage`). Linux CI can be dispatched manually on the PR branch. If any job is missing, failing, or pending, stop.
3. Read the linked issue (`Closes #<n>`) and the relevant spec sections mentioned in the issue/PR.
4. Run `gh pr diff <pr-number>`.

## 2. Verify Quality & Rules
Check all of the following:
- **CI Green:** The full Linux CI suite passed for the PR head identified above.
- **Scope:** Changes stay strictly within the issue's scope.
- **Specs & Docs:** Code matches the specs in `docs/`, or specs/`docs/open-questions.md` were updated in the same PR.
- **Architecture:** `src/Tsdm.App` holds UI/bindings/commands only (no business or database logic).
- **Tests:** Every testable acceptance criterion has a clearly named automated test.
- **Branding & Platform:** No reference app branding or proprietary names in UI text; X11 remains the default backend.

## 3. Decision
- **If CI is green and everything passes:**
  1. Confirm the PR head still matches the verified commit. Run `gh pr review <pr-number> --approve --body "Automated review passed: Linux CI green, specs and tests verified."` (if GitHub blocks self-approval on the same account, use `gh pr comment <pr-number> --body "Automated review passed: Linux CI green, specs and tests verified."`).
  2. Run `gh pr merge <pr-number> --squash --delete-branch --match-head-commit <verified-sha>`.
  3. Print `REVIEW_RESULT: APPROVED` at the end.
- **If the review finds actionable blockers:**
  1. Do NOT merge.
  2. Post all confirmed blockers in one PR comment. Include the reviewed commit SHA and the evidence for each blocker.
  3. Include the comment URL in your response and print `REVIEW_RESULT: REJECTED` on its own final line after the comment is posted.
- **If the review cannot complete or the merge fails:** Report what stopped the run. Reserve the rejection result for a posted review with actionable blockers.
