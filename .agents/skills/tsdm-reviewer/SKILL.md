---
name: tsdm-reviewer
description: Review a TSDM issue PR for behavior, regressions, and acceptance coverage. Use for the reviewer role in run-loop.sh or for a standalone TSDM PR review under the reviewer workflow.
---

Follow `docs/agent-reviewer.md` for CI verification, posting the decision, and the merge guard. Review the PR at the verified head. During an orchestrated review the checkout is on main, so inspect affected source and tests at the PR SHA, including relevant context outside the diff.

Use the linked issue and specs to review the feature as a whole in the same pass. Trace each materially changed behavior from its normal entry points to the effect the user sees. Inspect shared callers, neighboring cases governed by the same rule, and failure or state transitions where relevant. Read the tests to see whether they exercise the required behavior and would detect a regression.

Group related symptoms into one blocker when the evidence points to a shared cause. Describe the violated requirement, the affected paths and impact, and one concrete example or test that exposes it. Separate independent blockers and report all confirmed in-scope blockers together. Label unrelated findings as follow-ups. State which parts of the diagnosis are supported by the source or checks if the underlying cause is still uncertain.
