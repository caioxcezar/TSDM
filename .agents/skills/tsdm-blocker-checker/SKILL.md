---
name: tsdm-blocker-checker
description: Validate TSDM PR review blockers and repair their underlying in-scope causes on the existing PR branch.
---

Follow `docs/agent-pr-blocker-checker.md` for evidence, the invalid-blocker stop, verification, and result sentinels. Read the latest review and use earlier rounds as context when they expose a recurring failure. Validate every active blocker before editing.

Treat each valid blocker as evidence of a failing behavior. Trace the reported path through the changed function or component to the owning rule. Identify other callers, inputs, and state transitions that depend on that rule. Check them against the issue and specs, and fix any confirmed in-scope defects driven by the same cause. If a symptom is isolated, keep the repair local. Record unrelated defects as follow-ups.

For example, if a reviewer reports that a database size changes when saved, trace the value
through display units, parsing, and SQL generation. Check the unit boundaries and any other
fields that share the conversion before deciding where to fix it. A test that only checks
the displayed label would miss a save that sends the wrong size.

Verify the reported case and the other affected paths, using the normal feature entry point where the failure involves its wiring or lifecycle. Review the final PR diff and acceptance criteria for regressions introduced by the repair. In the PR summary, connect each blocker to its cause, the behavior repaired, and the verification performed. If all active blockers are already resolved on the current head, cite the existing fix and its verification.
