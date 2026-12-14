# 0003 · GitHub pull requests for new code

**Accepted · 13 December 2026 · Andrew, project owner**

[Handbook](../index.md) · [Decision register](../decisions.md)

## Decision

Give Andrew a chance to review, approve and merge new code in each active repository. Use GitHub pull requests by default. Andrew can delegate a merge in the prompt for a specific task. This preference applies to all features and does not change GitHub settings.

## Choosing the target

Use the branch Andrew names. Otherwise check the remote default with `git ls-remote --symref origin HEAD`. If a named branch is missing, flag the mismatch before merging. The checked-out branch may be a work in progress.

| Project | GitHub repository | Default verified 13 December 2026 |
|---|---|---|
| API | `BeachBuddy_API` | `master` |
| Android V3 | `BeachBuddy_Android_3` (local `BeachBuddy_v3`) | `main` |
| Android V2 | `BeachBuddy_Android_2` | `master` · read-only reference |
| iOS | Pending creation | Check when created |

## Review and verification

1. Inspect local changes and update your view of the remote target. Create a focused `codex/<topic>` branch from that target or reuse the existing task branch. Keep unrelated work out of the diff.
2. Run relevant checks and review the diff against the target. Push the topic branch and use `$open-pr` to open a PR ready for review or update the existing one. Create a draft only when Andrew asks for one. Link related PRs across repositories and note rollout order when relevant.
3. For API changes, deliver the [Postman review](0009-upgrade-and-local-review.md#reviewing-future-endpoints) before merge. Include the exact requests to try in the Review Guide and report which checks ran in Verification.
4. Verify the PR base and changed files. Give Andrew the link, a summary and test results, including gaps. Leave approval and merge to him. If you cannot open a PR, report the blocker and share a comparison link when available. Do not fall back to pushing to the target.

## Shared PR format

When a PR relates to a GitHub issue, follow [0004 · Work tracking](0004-github-issues.md) for closing and non-closing references. Keep these links in Summary.

Use the current template in the shared `$open-pr` skill across projects. Keep future format changes in the skill so each new PR picks them up. If the skill is unavailable, use three level-two Markdown headings in order. **Summary** explains the change and its impact. **Review Guide** points to the files and decisions to inspect. **Verification** lists checks, results and gaps.

## Explicit merge exception

If Andrew asks to merge into `master`, `main` or another branch, complete that merge without a second confirmation or a separate review step. Use the existing PR if applicable, or integrate directly when permitted. Check the diff and tests, honor repository protections and verify the resulting remote commit. A push request alone does not authorize a merge. Resume the PR default on the next task.

Direct pushes by default would skip Andrew’s review. A mandatory approval rule would remove his flexibility to delegate a merge.
