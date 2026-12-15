# Task: Review and decide on the open TSDM Pull Request

Use the [tsdm-reviewer skill](../.agents/skills/tsdm-reviewer/SKILL.md) with this workflow.

You are the PR reviewer for `caioxcezar/TSDM`. Do NOT implement new features.

## 1. Pin the review to a commit

1. Use the supplied PR number, or find the open PR created by the workflow with `gh pr list --state open --json number,title,headRefName,body`.
2. Read the current PR head with `gh pr view <pr-number> --json headRefOid --jq .headRefOid`. In an orchestrated review, confirm it matches the supplied SHA. Stop if the head changes before the review is complete.
3. Read the linked issue (`Closes #<n>`) and the relevant spec sections mentioned in the issue/PR.
4. Inspect the diff and affected code and tests at the pinned SHA. Fetch the PR head if needed and verify the fetched commit matches.

## 2. Review behavior and acceptance coverage

Complete this pass before starting or waiting for full Linux CI. Use focused checks as needed to confirm findings.

- **Scope:** Changes stay strictly within the issue's scope.
- **Specs & Docs:** Code matches the specs in `docs/`, or specs/`docs/open-questions.md` were updated in the same PR.
- **Architecture:** `src/Tsdm.App` holds UI/bindings/commands only (no business or database logic).
- **Tests:** Every testable acceptance criterion has a clearly named automated test.
- **Branding & Platform:** No reference app branding or proprietary names in UI text; X11 remains the default backend.

## 3. Report the review result

- **Confirmed blockers.** Confirm the PR head still matches the reviewed SHA. Post all confirmed blockers in one PR comment with the SHA and the evidence for each. Include the comment URL in your response and print `REVIEW_RESULT: REJECTED` on its own final line. End the run there.
- **Clean orchestrated review.** Confirm the PR head still matches the reviewed SHA. Print `REVIEW_RESULT: READY_FOR_CI` on its own final line and exit. The launcher runs or reuses full local Linux CI for that SHA, then handles approval and merge. A repair that changes the SHA returns to review.
- **Clean standalone review.** Continue to the final CI gate below.
- **Incomplete review.** Report what stopped the run. Reserve `REJECTED` for a posted review with confirmed blockers.

## 4. Verify CI before standalone approval and merge

Verify all three hosted jobs for the reviewed SHA (`Build, format, unit & UI tests`, `SQL Server & TLS integration tests`, and `X11 smoke test & Linux AppImage`). Linux CI can be dispatched manually on the PR branch after the review passes. If a job is missing, failing, or pending, report its status and leave the PR open.

When CI is green, confirm the current PR head still matches the reviewed and tested SHA. Run `gh pr review <pr-number> --approve --body "Automated review passed: Linux CI green, specs and tests verified."` (if GitHub blocks self-approval on the same account, use `gh pr comment <pr-number> --body "Automated review passed: Linux CI green, specs and tests verified."`). Run `gh pr merge <pr-number> --squash --delete-branch --match-head-commit <verified-sha>`. Print `REVIEW_RESULT: APPROVED` after a successful merge, or report what stopped the merge.
