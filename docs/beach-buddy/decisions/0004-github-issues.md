# 0004 · Track work in GitHub Issues

**Accepted · 13 December 2026 · Andrew, project owner**

[Handbook](../index.md) · [Decision register](../decisions.md) · [Pull requests](0003-pull-request-workflow.md)

## Decision

Use the owning repository’s GitHub Issues for concrete work, bugs, test gaps, dependencies and status. Group related issues under a milestone. Start with [01 - API Test Coverage](https://github.com/akm0012/BeachBuddy_API/milestone/1). The handbook keeps product rules, architecture, decisions and the phased roadmap. A second tracker or Markdown task list would duplicate the backlog.

## Filing work

1. Check open and closed issues by feature, symptom or parity ID. Reuse matching work. For authorized new issues, use `$create-issue` and the current task or bug template. Include the outcome, source context, acceptance checks, prerequisites and relevant links.
2. Choose a type such as `testing`, `bug`, `enhancement`, `technical-debt` or `documentation`, one priority and the affected areas. Use `P0 - Critical` for immediate impact, `P1 - High` for core work, `P2 - Medium` for important follow-ups and `P3 - Low` for deferrable improvements. Use `blocked` with an explicit impediment and `needs-discussion` for unresolved decisions.
3. Describe confirmed bugs with observed and expected behavior, synthetic reproduction steps and a regression check. When expectations are unclear, record the observation and ask for a product decision. Keep sensitive details out of public issues and use private reporting for security concerns.

## Delivery and verification

Use a branch such as `codex/6-test-foundation` for tracked work. Keep a characterization test separate from any subsequent fix. Small, self-contained changes can go straight to a PR.

Read each linked issue before opening the PR. In Summary, use `Closes #N` for each issue fully resolved on merge into the default branch and `Refs #N` for context, partial work or a still-open bug. Verify the links and test results. Leave review and merge to Andrew unless he explicitly delegates them.
