---
systems: [tooling-process, rooms, creatures, combat, audio, campaign-triggers]
---
# OpenKeeper PR review, #1795–#1804

Reviewed 2026-12-20 against `0bc0ede3e`, continuing the [audit through #1794](openkeeper-pr-audit-1583-1794.md).
Nine PRs, three merged and six open. [#1803](https://github.com/tonihele/OpenKeeper/issues/1803)
and [#1805](https://github.com/tonihele/OpenKeeper/issues/1805) are issues.
The review compared PR descriptions and diffs with the current C# code,
tests and native evidence. The follow-up on #1798 re-read the relevant
DKII.EXE branches and checked the installed v1.70 trigger corpus.

## Hero-party fixes from #1798

The follow-up to [#1798](https://github.com/tonihele/OpenKeeper/pull/1798)
led to three changes in [hash 634](hash-versions.md). The native branches
are **STRONGLY INFERRED** from the binary.

- **Succession.** Both [knockout scans](functions/004B2CE0.md) now follow
  [owner order](creature-ownership.md). The most recently acquired eligible
  follower takes over, and the remaining followers are numbered in that order.
- **Conversion.** A [permanent transfer from Good](functions/0048D050.md)
  clears the party ID. A later return to Good leaves the hero outside the party.
- **Capture.** [Condition 45](functions/00518270.md) now reads the named
  party in both world and party trees. A dying leader who keeps membership
  still counts as present for 45 and missing for 64. The installed v1.70
  census found 37 type 64 conditions and zero type 45 conditions. The 18
  type 45 actions are unrelated. The upstream native comparison called the
  evaluator directly. Our condition 45 tests use synthetic trees.

## Other PRs

| PR | State | Relevance to this checkout |
|---|---|---|
| [#1795](https://github.com/tonihele/OpenKeeper/pull/1795) | Merged | Parallel preparation and PNG writing in OpenKeeper's HD texture tool. Its measured speedup is specific to that tool. |
| [#1796](https://github.com/tonihele/OpenKeeper/pull/1796) | Merged | Upstream test fix. Our `JailBreakTests` already run prisoner wandering alongside the escape and assert the door and release outcomes. |
| [#1797](https://github.com/tonihele/OpenKeeper/pull/1797) | Merged | Already covered by the state-entry mask. Call to Arms state 190 refuses category 7, including states 194–196 and travel resuming in those states. See [Call to Arms](call-to-arms.md) and [leaving](creature-leaving.md). |
| [#1799](https://github.com/tonihele/OpenKeeper/pull/1799) | Open | `HeartDefenceSystem` already dispatches workers, and the reporting state already holds them on arrival. The PR narrows eligibility to idle or working creatures and returns them to idle on arrival. It does not settle the [Level 7 comparison, Q586](open-questions.md) or the remaining [dispatch and movement differences](heart-defence-parity.md). |
| [#1800](https://github.com/tonihele/OpenKeeper/pull/1800) | Open | Progress display for OpenKeeper's Swing conversion window. |
| [#1801](https://github.com/tonihele/OpenKeeper/pull/1801) | Open | The 300 ms audible loop differs from the native observation of one onset sound and silent subsequent flashes. [Q775](battle-tab.md#unknown) still tracks how repeated requests are handled. |
| [#1802](https://github.com/tonihele/OpenKeeper/pull/1802) | Open | The one-shot voice on entering unhappiness is an upstream timing choice. The existing [native sound inventory](sound-effects.md) places the same cue in the hover path and the unreachable state 213. It establishes no mood-entry cue. |
| [#1804](https://github.com/tonihele/OpenKeeper/pull/1804) | Open | Forward recoil, cry and displacement are already recorded and built under [Q902](slap-states.md#4-what-the-slap-shows-and-sounds---strongly-inferred-binary-and-shipped-data-2026-12-09). The PR restarts recoil on a second slap. The recorded native action continues its current clip and gives no second cry while it is active. |
