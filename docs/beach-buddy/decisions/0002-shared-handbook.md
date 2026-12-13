# 0002 · One handbook for the API and both clients

**Accepted · 13 December 2026 · Project owner**

[Handbook](../index.md) · [Decision register](../decisions.md) · [Roadmap](../roadmap.md)

## Decision

Keep product requirements, feature parity, contracts, decisions and delivery status in `BeachBuddy_API/docs/beach-buddy/`. Give the API, Android V3 and iOS folders their own short `AGENTS.md` entry points. Leave `BeachBuddy_Android_2` read-only.

## Why

All three projects need the same answers about shared workflows and API behavior. A single handbook keeps those answers consistent across chats. Duplicated copies would need coordinated edits. A separate documentation repository would require another checkout.

## How to resume work

1. Begin with the local `AGENTS.md`. From a sibling client folder the shared index is at `../BeachBuddy_API/docs/beach-buddy/index.md`. If that relative path is unavailable in a worktree, locate the corresponding API checkout.
2. Read [V1 scope](0001-v1-scope.md), check the current [roadmap](../roadmap.md) and follow the index to the documents relevant to the task. Verify affected source files when the checkout differs from the discovery baseline.
3. Keep platform-specific instructions in the client entry point. Record shared decisions in this directory, link them from the [register](../decisions.md) and update any affected contract, parity row or roadmap milestone.

## Verification

Each active project’s entry point should resolve to the same handbook and accepted scope in a sibling checkout. Validate relative Markdown links after moving documents. Never copy credentials or live personal records into the handbook.
