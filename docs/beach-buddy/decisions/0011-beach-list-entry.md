# 0011 · Beach List quantities and offline entry

**Accepted by Andrew for the first release · December 2026**

[Decision register](../decisions.md) · [Shared list rules](0008-v2-beach-list.md) · [Beach List HTTP contract](../beach-list-v2.md)

## Quantity

Allow **1–99** whole units per item on both the iPhone and shared Android tablet. Default an omitted quantity to 1 on creation. On edit, omission preserves the stored quantity. Display a multiplier only above 1. Keep separate requests for the same name distinct.

A maximum of 99 keeps entry short for ordinary beach supplies. We considered 999 and the full positive integer range. The new limit applies to V2 submissions. It does not change stored history or the legacy HTTP and SMS paths.

## Offline entry

Keep the last confirmed board visible and mark it stale. Preserve an unsent draft and offer an explicit retry. A timeout after sending can mean the server saved the request. Keep its original submission key and body until the app can [reconcile the outcome](../beach-list-v2.md#retries-and-conflicts).

Andrew chose this behavior over automatically queuing offline changes. An order made at the beach may be unwanted hours later. A brief retry during an active submission is fine. Reconnecting by itself must never post, edit, complete or delete an item.

## Verification

Exercise quantities 1 and 99, default 1, and rejection of 0, 100, negatives, fractions and explicit null. On each client, simulate a failed send and a lost response after a successful commit. Check that the draft survives, the user can retry without creating a duplicate and reconnecting alone makes no write. Include the [phone and tablet walkthrough](../beach-list-v2.md#walk-through-two-devices) with delivery disabled.

The [example checks](../testing.md#beach-list-examples) cover synthetic data. The [create tests](../testing.md#beach-list-persistence) cover lost responses across sessions. Real-device draft recovery remains for client testing.
