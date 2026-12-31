# Qwen reviewer-fix implementation plan

> Execute sequentially through delegate-qwen; no parallel Qwen implementation.

**Goal:** Merge 100 new, small reviewer-found corrections under strict supervision.
**Architecture:** Keep existing engine boundaries; isolated worker patches, independently checked and merged one at a time.
**Tech stack:** C#, existing test suites, OpenCode/Qwen, read-only memory/Ghidra MCP.
**Spec:** Owner instruction recorded in Concord `qwen-100-reviewed-fixes`.

## Global constraints

- Merged: **44/100**. Earlier Q2134 is not counted.
- Continue automatically after each fix/rejection, review, merge and cleanup; stop only at100 merged fixes, an owner stop, or a specific blocker requiring owner action.
- One active Qwen worktree; preserve useful audit results and promptly inventory/remove rejected or merged worktrees and branches.
- The supervisor supplies the bounded issue/evidence boundary, allowed paths and independent observable acceptance criteria; include normal hash-protocol edit paths whenever relevant.
- Qwen owns bounded native/source diagnosis, design, implementation, regressions, the first canonical documentation draft and reviewer revisions; the supervisor provides trusted execution and independent gates without prescribing the patch or repeating the investigation. Keep exploration within the task budget and load context/output limits from the owner's environment.
- Owner/coordinator consensus390: batch2-4 related defects per version, with separate source commits and meaningful original-production red-before/fixed-green regressions for each defect. Qwen and supervisor run focused Release checks plus CSharpStyleTests/LicenseHeaderTests; the designated final reviewer owns campaigns and all10project suites on the clean source/protocol checkpoint.
- Run one actual independent code review and one documentation/stamp pass per version. Reuse source-identical receipts across restricted metadata/documentation changes; hold master only for the final gate.
- From077, order: clean source/tests/pin/rooms/journal checkpoint; b47 campaigns and all10project suites; one documentation/stamp/proof-metadata pass with tuning unchanged; b47 final-delta review, docs/KB/diff gates, Tools.Tests and Behavior PlaybookFileTests/WatchedPlayerRunTests, then explicit approval. Repeat full verification only if source/tests/tools/data change after the checkpoint, including main integration.
- Qwen question IDs start at explicitly allocated Q2471 and stay below2600 unless the coordinator allocates another; Q2600+ is outside the Qwen allocation.
- From080 only, the early shared filter is CampaignSimulationFactoryTests plus FrameOrderJournalEquivalenceTests.SanityReplay_TheDriversFramesStillReplayToTheRecordedHashes; ComputerKeepers replay stays in b47's unchanged full10project run. Q079 profile and receipts are unchanged.
- Before merging a batch fix, obtain explicit `APPROVE` after final verification from the [designated final reviewer](#review-focus); checkpoint commits do not satisfy this gate.
- Never fix a suspected native defect or invent behavior; replace unsuitable candidates without increasing the completed count.
- Commit subject explicitly marks Qwen ordinal and question; body identifies slice, binary address, named tests and supervisor corrections, within15 lines.
- Candidate reservoir below is triage input, not a claim that all100 gaps are simple or still unfixed. One accepted defect counts once.

## Current coordination
- Qwen088/hash/save683 is merged and cleaned; count44/100. Final approval and cleanup are recorded in [088](#088-rat-prison-build-chain-choice). Qwen089 now targets Q1340 full-Workshop crate delivery with compiler-first review and explicit post-baseline freeze (Concord `41263719`); next version requested only after core review.
- Compiler preflight merged `fd85b00de` atop682 after b47 APPROVE `49a24daa`; owned cleanup is complete. Canonical verification: `%TEMP%\qwen-compiler-preflight-proof\merge-cleanup-receipt.json`.
- Tool contract: [compiler preflight](../../tools/qwen/README.md#compiler-preflight). Source-review evidence and 88 passing adapter tests (62.061s): `%TEMP%\qwen-compiler-preflight-proof\source-review-receipt.json`; that folder also owns `counterfactual-receipt.json` (three red/restored probes) and `live-compiler-receipt.json` (compiler exits 1 then 0, no test commands). Tooling changes no gameplay hash or accepted count.

## 088 Rat Prison build-chain choice
- Fast-forward merged `c4f9db5c6f900cceb5041614f3aa231707d962e4` after b47 exact-head APPROVE `f5641d5a-8cd3-46a1-ac1a-4d9a31d0a505`; count44/100. Owned cleanup complete:9,527paths/238,752,983bytes plus8adminpaths;1,411ignored build files,0links/unexpected ignored. Canonical `supervisor-audit/merge-cleanup-receipt.json` in the runtime below; owner bytes/index preserved, own stash retired, no push.
- Q1885 SDK accepted and independent core reviewer approved; source/protocol checkpoint `ddfac3bd59b45b8b3ba88ad005887c367f946319`, tree `e12487a1a1a40905dc28b89c63aedb5ec32d1b8b`, base `16944c289`, hash/save683. Scope and remaining gaps: [Prison rats](../research/prison-rats.md), [004BA0D0](../research/functions/004BA0D0.md); pin and pre-bump682 checks: [hash ledger](../research/hash-versions.md#versions).
- Frozen RatTests SHA-256 `e196025fdbf99b599ac5b9c0e6bb48b51815b4e034e8ae14c5734853e71be72d`: original21cases,19pass/2intended upper-first reds; fixed SDK21Rat/3Behavior/4style/3license passed. Supervisor683 checks49Rat/snapshot/pin,3factory/journal,4style/3license passed. Both real click-build orders and both room draws assert Prison, slab and RNG end state. Worker began production after automatic feedback before explicit freeze; approved/baseline/current test bytes remained identical, preserving the regression proof. The workflow rule is in [traps](../TRAPS.md).
- b47 full receipt `83be3842-5dec-43eb-9937-811d35ca477b` is checkpoint evidence, not merge approval: Release build0warnings/0errors; Simulation7500, AI1111, Presentation4474, Data577, Tools293, Convert227, Assets70, Core60 passed; Oracle3pass/25skip; Behavior944pass/1expected stale682-proof failure (`PlaybookFileTests.TheCommittedAvailableSectionsAreWhatTheLevelsGenerateNow`)/5skip. Level1 player3 seeds1-3 won with byte-equal controller-free replays; exact683 outcomes and unchanged tuning800 are in [proof metadata](../../knowledge/playbooks/level1.yaml). That metadata is refreshed here; the prior failing case passes. Final b47 delta at the merged head passed build0warnings/0errors,293Tools,23PlaybookFile/WatchedPlayerRun,KB4195/stale0/unverified1,docs/diff; final log SHA-256 `887d54c4eeb4dc375a41b207410a82f0b86fde521c6e03c517665a009af9e812`.
- Runtime audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-088-q1885-0b0f97511559\run\supervisor-audit`; `verified-full-receipt.json` verifies the external campaign receipt `C:\Users\franj\AppData\Local\Temp\claude\s\033188518265\scratchpad\q088-campaign\campaign-receipt.json`, SHA-256 `2eab90dbaf9c2bea26cea3c3aa1e5ebea5bb4550a64486f0a6371ffce4c2b968`, and the adjacent `q088-suites.log`. Prior682 proof metadata was present during execution; this update carries the measured source checkpoint.
- Independent renewal applied once after the full receipt:8records,2ok/6not-ok,26implements comparisons,26to25gaps with only Q1885 removed. Audit sheet `reviewer088-renewal-ddfac3bd5.sheet` SHA-256 `f8d66f57cf75d32a49821012df82ce6ac848693876ddb6aa73e6fd3023b3ea89`; comparison SHA-256 `eebd5d0c64b2ba54a41af45932daff96a7914f75c00ef0b9f1ab42e8520bace5`. Other gaps, confidence and whole-function status remain unchanged.

## 087 held gold
- Q1522 SDK rejected: partial tests only, with no executed genuine baseline or production change. Fixer work for Q1522 is merged in 682. Count remains 43/100 through 085.
- Runtime: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-087-q1522-bb0c286ddae2\run`; canonical `changes.diff` SHA-256 `67dfaba14ee765b4afb960fe46a8339583436ee0494622bfd63f9533102ecb98`. Worker child CLOSED; owned checkout/branch/admin/ref/log removed.

## 086 rescue start
- Q1940 SDK rejected after 475s: 50 reads, zero edits and zero validation cycles. Fixer work for Q1940 is merged in 682; Qwen count unchanged.
- Runtime: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-086-q1940-eeafe5e8e5d6\run`. Owned checkout/branch/admin/ref/log removed; worker child remains stale active because closing it requires owner authority.

## 085 Receive Imps landing
- Q1712 SDK accepted; independent premise reviewer approved the bounded fix, frozen regressions and amended worker prose. Code/protocol checkpoint `ec5da01556c5906c547e0f7b45b84778dca3f71d`, tree `cef5ce5ee8aeb13d004758d8485242495c96d692`, rebased once onto held master679 `f1016195aea8610e98886562927ebf66f39d5e47`. Hash/save680; b47 APPROVE `f2b84f8b-bf7d-49f6-9e3e-b09f7f11cf46` accepted exact head `8d9bf3d8d1b4c4683fd8691def25b680cf4f31cd`, now FF-merged; count43/100. Final Tools293 and proof23 passed. Owned worktree/branch/admin/ref/log were removed after the9156-path inventory; no push.
- Scope: Receive Imps uses the existing creation initializer and managed zero floor; four level-ups, circle placement and heading RNG order are unchanged. Q1712 is built; the corrected constructor/Portal rationale and deferred low Q2472 are in [portal-creature-action.md](../research/portal-creature-action.md). Other gaps and confidence levels are retained.
- Frozen SpecialSystemTests SHA-256 `653c00a1cec7a606618ba503e12d512b338b31bae76710b5f6c1f55158d36863`: combined Special/ImpCreationLanding baseline35total/33pass/2intended reds; fixed and final prose-revision SDK receipts35focused/3Behavior/4style/3license passed. Official same-session resume1; final cycle3 adapter awaiting_review/errors0 and accept exit0. Supervisor matched680:36focused/pin,3Behavior,4style,3license passed;7657input hashes stable. Pre-bump679 pin/journal probes passed;680 pin is in [the ledger](../research/hash-versions.md#versions).
- b47 combined receipt `3d896497-2c24-4d16-9dca-b2e57c3c0758` is the source-gate evidence: Release build0warnings/0errors; Simulation7447, AI1111, Presentation4468, Data577, Tools293, Convert227, Assets70, Core60 passed; Oracle3pass/25skip; Behavior939pass/1expected stale679-proof failure (`PlaybookFileTests.TheCommittedAvailableSectionsAreWhatTheLevelsGenerateNow`)/5skip. Level1 player3 seeds1-3 won with byte-equal controller-free replays; exact680 outcomes and unchanged tuning800 are in [proof metadata](../../knowledge/playbooks/level1.yaml).
- Independent renewal applied once:23records (6ok/17not-ok),51implements comparisons,57remaining gaps; only the two Q1712 gaps removed and low Q2472 added. New command-origin execution is cited only for004A4980/00481750; inherited reaching evidence remains labelled elsewhere. Canonical audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-085-q1712-779455b6326f\run\supervisor-audit` (`renewal-applied.json`, `combined-receipt-verification.json`, `matched680-receipt.json`).

## 084 hero-party arrival health
- Q1708 SDK accepted; independent core reviewer approved the bounded native reading and store/order regression. Hash/save678 source/protocol checkpoint `6a5fda0b8ea2c289dc43b3be1f71e781c6d6bd3e`, tree `dd183f153ad064c18d71e5126ff232c7609a2079`, atop held master677 `d4fed200e9991674fd7e37ed670b44aa05a2c768`. One conflict-free rebase from676 base `e12c638605422b387c692c79b8489f98be0b6a48` retained the fixer's purse changes and the frozen test. Final b47 APPROVE `ca8437a9-7d96-411b-b20c-1ed4f486e317` accepted exact `044aa374ca05f157f37bdb9a65bc66fd871d4e41`, tree `75272e516bf9bc61dcab204811ccdd5fa57e7585`; fast-forward merged locally, no push; count42/100. Q2078 remains unselected.
- Frozen HeroPartyTests SHA-256 `9c75b8f9bc251956a5f6b4524b4848397d3ec94bc74e6bb45c9c5c54e7f87d13`: original21cases,20pass/1genuine callback assertion red (expected0, actual3000 at line213), after positive-health, neighbour and empty-member preconditions. Completed objects from two owners exercise the store/order; absence of a build-state filter comes from the native reading, without empirical coverage of every build state.
- Three SDK cycles: cycle1 established the baseline. Cycle2 passed21HeroParty/3sharedBehavior before its input guard aborted: the supervisor sent a comment correction after checkpoint yield, and the worker edited during validation; style/license did not execute, so this is not a valid full receipt. One effective same-session resume (an initial precondition attempt was rejected) led to stable cycle3:21HeroParty/3sharedBehavior/4style/3license passed. Worker completionv4 verified; no reset or extra SDK cycles. Supervisor matched678:22HeroParty/pin,6targetedBehavior including HeroWaitJobOnRealDataTests,4style,3license passed;7656input hashes stayed stable. Pre677 pin/journal unit probes matched; the678 pin is in [the ledger](../research/hash-versions.md#versions).
- b47 full-run receipt `03cca5e1-84f0-425f-b2db-f9cff997a897` is evidence, not approval: build0warnings/0errors; Simulation7421, AI1111, Presentation4468, Data577, Tools293, Convert227, Assets70, Core60 passed; Oracle3pass/25skip; Behavior933pass/1expected stale677-proof-metadata failure (`PlaybookFileTests.TheCommittedAvailableSectionsAreWhatTheLevelsGenerateNow`)/5skip. HeroWaitJobOnRealDataTests separately3/3passed, none skipped. Checkpoint/tree and clean before/after matched the machine receipt. Level1 player3 seeds1-3 Completed/Won/ReachedPickup with byte-equal replays; exact outcomes, receipt and unchanged tuning800 are in [proof metadata](../../knowledge/playbooks/level1.yaml).
- Canonical runtime `C:\Users\franj\AppData\Local\Temp\qwen-batch100-084-q1708-9430b0f6d0ec\run`; its `supervisor-audit/verified-campaign-receipt.json` verifies the [proof metadata's receipt](../../knowledge/playbooks/level1.yaml). The runtime audit owns the SDK timing/intervention details.
- Independent renewal sheet `supervisor-audit/reviewer-renewal-6a5fda0b8.txt`, SHA-256 `68c70954e2227969dcc4b5a576fea9ec03c74963219971da1fcbee9af0810004`, dry-run then applied once:16records,8ok/8not-ok,43retained gap lines; only Q1708 removed. All59existing implements entries across30unique paths compared; [004B2AD0](../research/functions/004B2AD0.md) gained the separately checked HeroPartyRules mirror, preserving its seven existing entries. Comparison manifest `supervisor-audit/reviewer-comparisons-6a5fda0b8.json`; [00519F90](../research/functions/00519F90.md) remains STRONGLY INFERRED/PARTIAL with Q1709/Q1710 and both Q1711 gaps.
- The new direct Spawn regression proves stores/order. Existing Level8 shipped-data tests reach CampaignSimulationFactory, Tick, trigger roots, action14, CreateParty and Spawn; neither asserts arrival trap health or measures the new store lines. No native capture confirmation is claimed. Documenter docs/KB4194no findings(stale0/unverified1)/diff gates passed; regenerated KB index content is unchanged. Final delta passed: build0warnings/0errors,293Tools and23PlaybookFile/WatchedPlayer tests green; docs/KB4194no findings(stale0/unverified1)/diff clean. The full-run receipt carried because source/tests/tools/data stayed unchanged.
- Owned merged checkout, branch and Git administration/ref/reflog removed:9155paths/193955770bytes,1106ignored build files,0links/0native captures. Canonical runtime receipts remain; owner bytes/index preserved.

## 083 victory without a body
- Q1826 SDK accepted after2cycles; independent core reviewer approved source/native reading and the frozen original-test assumptions. Hash/save676 checkpoint `378822778e0f5078f6ff4ca1595f2270c7f1fcd0`, tree `a863a30b0a4c7b3b78d0733a3a338aecab808991`, atop held master `8af6c6fdab76216b4bf58c8b0d76302284a1b49c`. Final b47 APPROVE `8cda214e-d655-4a87-9a84-90f243affd87` accepted exact `4021a84387fc08b16bc9e3b0393d79dfc3c434e9`, tree `f17d92f9cae1f14eb7f35928e2f50ea93c8daa34`; fast-forward merged locally, no push; count41/100.
- Frozen CombatApproachTests SHA-256 `0102afdcc326bafb68bed80160cf504543f3f764f9fe539127971f37c58b14f6`: original24cases,23pass/1genuine assertion red (expected NotCelebrating, actual Celebrating547). Setup, timing and other tests were unchanged. Cycle1 established the failing baseline; cycle2 fixed SDK24Combat/3sharedBehavior/4style/3license passed; supervisor matched676 passed25Combat/pin,3sharedBehavior,4style,3license;7654input hashes stayed stable. Pre675 pin/journal probes were unchanged; the676 pin is in [the ledger](../research/hash-versions.md#versions).
- b47 full-run receipt `73610803-7c58-4d66-8408-a6bb208cc06a` is evidence, not approval: build0warnings/0errors; Simulation7401, AI1111, Presentation4468, Data577, Tools293, Convert227, Assets70, Core60 passed; Oracle3pass/25skip; Behavior931pass/1expected stale675-proof-metadata failure (`PlaybookFileTests.TheCommittedAvailableSectionsAreWhatTheLevelsGenerateNow`)/5skip. Clean before/after; Level1 player3 seeds1-3 Completed/Won/ReachedPickup with byte-equal replays. Exact outcomes and unchanged tuning800 are in [proof metadata](../../knowledge/playbooks/level1.yaml).
- Canonical runtime `C:\Users\franj\AppData\Local\Temp\qwen-batch100-083-q1826-54bee1cfa1ff\run`; its `supervisor-audit/verified-campaign-receipt.json` points to `C:\Users\franj\AppData\Local\Temp\claude\s\033188518265\scratchpad\q083-campaign\campaign-receipt.json`, SHA-256 `bdf72c2e32b69f24c8baf044c18e6a5eeaa7c7be6879430f2fc0e3a2e5790823`.
- Independent renewal sheet `supervisor-audit/reviewer-renewal-378822778.txt`, SHA-256 `2529461dc4ebde99a7f4d5c9e91a8efb349b21d6513e89eb4d35ce4702afe7d9`, applied once after the full-run receipt:3records, all not-ok,10retained gap lines. Seven implements entries across five files compared from `c2ea58853`; only VictoryRules changed. [00460FE0](../research/functions/00460FE0.md) retains Q1827/Q1828; Q400's remaining half-tile approximation belongs to [00461130](../research/functions/00461130.md). No confidence or whole-function coverage upgrade.
- Separate protocol renewal `supervisor-audit/reviewer-protocol-renewal-378822778.txt`, SHA-256 `fcce8f42a5bdd5671a08c0aba0abad44528f7bb682e318e30e590ff77ea77c55`, applied once:4records,1ok/3not-ok,20retained gap lines. Twelve implements entries across nine files compared from `7bbc794344a796a423da6e60dbd3e541f6bf5735`; only GameSimulation.HashVersion675-to-676 changed. Both sheets total7records,1ok/6not-ok,30gap lines.
- Final delta approved: build0warnings/0errors,23PlaybookFile/WatchedPlayer tests and293Tools tests passed; docs/KB4194no findings(stale0/unverified1)/diff clean. The full-run receipt carried because source/tests/tools/data stayed unchanged. Q1943 stays unselected.
- Owned merged checkout, branch and Git administration/ref/reflog removed:9153paths/193849591bytes,1106ignored build files,0links/0native captures. Canonical runtime receipts remain; owner bytes/index preserved.

## 082 Guard Post selection
- Rejected as stalled; no production implementation or test execution. Cycle1 reserved validation but ran0commands; the partial51-line GuardPostTests change is unvalidated. Coordinator assignment `07037e73` hands Q1574 to the fixer; count40/100, Q1560 remains unselected.
- Canonical runtime `C:\Users\franj\AppData\Local\Temp\qwen-batch100-082-q1574-5ae9ad103f36\run` retains `changes.diff`, SHA-256 `7b9e475ec7d191bf81c76f2f95eb879470aa389e46ceeb9ba4082de6690f68a3`. Owned checkout, branch and Git administration/ref/reflog removed:7819paths/53293858bytes,0links/0native captures. Worker claim closedv2.

## 081 Guard patrol counter
- Rejected3/3, no merge or version request; count40/100. Cycle1 used a blocked checkpoint report and ran no commands. Cycle2 established the original baseline:27Guard tests,25pass/2intended reds (expected10, actual4). Cycle3 passed26/27: the new corner-arrival timing assertion expected0, actual3; the unchanged-tile scan Fact passed. Later shared/style/license commands did not run.
- Frozen test SHA-256 `89fde05c8d2535d05696869d43b6d6a6088df88ed61974a57874daba7a0324ca` stayed unchanged. Canonical runtime `C:\Users\franj\AppData\Local\Temp\qwen-batch100-081-q1573-fab28ddcc4cb\run` retains the unaccepted patch and cycle receipts; patch SHA-256 `9691e9484ca1899037330ca855eedcb4f412630cd03c3528c95b557713d5a5e4`. No fixture rescue, extra cycle or retry under another ordinal.
- Coordinator `c452cf54-4306-4aa3-9856-037713570b94` assigns Q1573 to the fixer. Owned checkout, branch and Git administration/ref/reflog removed:8286paths/88192267bytes,379ignored files,0links/0native captures. Worker child closedv2 before final validation; no orphan editing claim.
- Owner instructed continuation; Q1574 attempt outcome is [082](#082-guard-post-selection). Coordinator `e2e682fe-e2fd-4532-a694-4a96fd771407` relays authorization to hand failed/stalled tasks to the fixer and nominate another without waiting. Existing cycle cap and designated review approval remain.

## 080 payday, pit and lava baseline
- SDK rejected after3/3 cycles; no production implementation, accepted count40/100. Cycles1/2 Simulation did not compile (IDE0007 then IDE0008); Water each ran6pass/1intended red. Cycle3 ran Simulation62pass/2intended reds and Water6pass/1intended red. The required original-rule baseline was established only after the budget was exhausted; no reset, extra validation or retry under another ordinal.
- Canonical runtime `C:\Users\franj\AppData\Local\Temp\qwen-batch100-080-rules-f49bc1e5d5fa\run` retains `changes.diff`, `result.json` and all cycle receipts. Patch SHA-256 `43303a41b1b6461bdbf3b6be138bd27bc7485515180a6367d9beffb3b47a4b06`; only the three test files changed against base `041f87d512f72a2214e978a438b7fde6d6d12807`.
- Coordinator `ceca51c6-14fe-4d55-8eca-c0137a4a3732` assigns Q1480/Q1852/Q1959 to the fixer, who may reuse that patch;675 is released. No question closed. Next Qwen candidate is Q1573 alone; the economy group remains outside this lane.
- Owned rejected checkout, branch and Git administration/ref/reflog removed:8702paths/135753239bytes,731ignored build files,0links/0native captures. Canonical runtime retained. Archived worker claim closure remains blocked on official human-owner `franj` registration; coordinator notified. `supervisor-audit/pending-worker-claim.json` tracks the administrative follow-up.

## 079 Temple sacrifice cleanup
- Q1651/Q1652 gameplay fixes accepted and fast-forward merged at `3dacec09c39ab4a0d083f86d11c76973622cfdea`, after b47 APPROVE `26b1604c-37d6-4e01-b048-87c1b18428ea`; hash/save673, accepted count40/100. [00487C70](../research/functions/00487C70.md) owns the cleanup facts and Q2471 tool-only qualification; whole-function HYPOTHESIS/PARTIAL/not-ok remains.
- Clean source/protocol checkpoint `99652f2ddb06d320cde11c56ba940227c2e166b1`, tree `e7b3b9fe94ef8441d4ac3b20e149112186492a06`, base/held master `01fbe10c95adffca34886b79313ec711e6632d3d`; pin in [hash/save673](../research/hash-versions.md#versions). SDK accepted2cycles/0manualresumes. Existing Temple fixtures: original36tests,34pass/2genuine final-cleanup reds; fixed36green plus4Behavior/4style/3license. Supervisor matched673:37Temple/pin plus4Behavior/4style/3license passed. Frozen test SHA-256 `b1f25207d2e4d42eb9a2c64b5564f70763ae9f972d667ac1389963f2e10f0eec`.
- One independent sheet applied once at that checkpoint:11records,2ok/9not-ok/46remaining gap lines;33existing implementation entries compared, with fresh targeted evidence for the added Temple mirror. `reviewer-renewal-99652f2d.txt` SHA-256 `0da05848fb971001dc9330b4d9a48d95b17d24be3f9104ecec109134a7cbc99e`. No old stamp is claimed to cover the new mirror or whole-function execution.
- b47 full-run receipt `691f1f9a-2163-4de2-8c3a-5a879448cea1` is evidence, not approval: fresh clean build0warnings/0errors; Simulation7365, AI1111, Presentation4462, Data577, Tools292, Convert227, Assets70, Core60 all passed; Oracle3pass/25skip; Behavior928pass/1expected stale672-proof-metadata failure/5skip. Level1 player3 seeds1–3 Completed/Won/ReachedPickup with byte-equal replays; measured outcomes, timings and hashes are in [playbook proof metadata](../../knowledge/playbooks/level1.yaml), tuning800 unchanged.
- Runtime audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-079-temple-affec3dc47cd\run\supervisor-audit`; `verified-campaign-receipt.json` points to external `C:\Users\franj\AppData\Local\Temp\claude\s\033188518265\scratchpad\q079-campaign\campaign-receipt.json`, SHA-256 `99f3bae2dc346bbd197b6a1cf303be3096ead1c5e2ed8c2d7b0879086818550a`. The campaign receipt is not copied into the audit folder; `removal-caller-audit.json` owns the caller audit.
- Final metadata checks passed:23PlaybookFile/WatchedPlayer tests,292Tools tests, build0warnings/0errors, docs/KB4194no findings(stale0/unverified1)/diff clean. The full-run receipt carried because source/tests/tools/data stayed unchanged.
- Next attempt and its outcome: [080](#080-payday-pit-and-lava-baseline). Q229 remains an unselected reservoir item; no candidate question closes here.
- Owned merged checkout, branch, Git administration/ref/reflog removed:9148paths/193607720bytes,1106ignored build files,0links/0native captures. Canonical runtime receipts remain; owner bytes/index preserved.
- Worker claim administratively resolved after owner archival: official reassignment to root, acceptance and completionv4.


## 078 held-creature door opening
- Q1814 accepted and fast-forward merged at `903121533d87088deb3f853b679f1c84fe78f08f`, after designated b47 APPROVE `91590996-3089-4e9b-98bf-ce5baea61185`. Accepted count38/100. The held-creature exclusion and remaining door gaps are in [004A55F0](../research/functions/004A55F0.md); native confidence remains STRONGLY INFERRED, without runtime observation.
- Clean source/protocol checkpoint `b326081954250d6134a053c12bb25957a9ecf3cd`, tree `85c7c0df62af5cf3697af9d934fdbecbba551b71`, on held master `dd2a0414ffa3afc7da77d5ab9106788fd2724a3e`; hash/save672 and pin are in [the ledger](../research/hash-versions.md#versions). SDK accepted2cycles/0manualresumes. Original49door tests:47pass/2genuine assertion reds; fixed49green. Supervisor matched672:50door/pin,4Behavior factory/replay,4style and3license passed. Frozen DoorNavigationTests SHA-256 `4784e06a0b3c18707851db0e9e3039fe3c01be53f9e9e5155dfae7b4668c08e7`.
- Independent renewal applied once:8records,2ok/6not-ok,36retained gap lines; only Q1814 removed. `004A55F0` remains PARTIAL/not-ok with9other gaps; `0050A450` stays HYPOTHESIS and `0050C800` retains Q2448 medium. Audit sheet `reviewer-renewal-b3260819.txt`, SHA-256 `c6fa8889cf664573a08c199d7e0b6df5ac85505e159d5a3469ff396f79325c9e`.
- Designated reviewer `claude-code:b47aeacb` completed the single combined checkpoint run, receipt `b8d6fc4a-c816-40af-a2a8-32e426e4910a`: build0warnings/0errors; Simulation7363, AI1111, Presentation4456, Data577, Tools292, Convert227, Assets70, Core60 and Oracle3/25skipped passed. Behavior928passed/1expected stale671proof-metadata failure/5skipped. This receipt is not merge approval.
- Fresh clean-checkpoint Level1 seeds1–3 Completed/Won/ReachedPickup with byte-equal replays; measured results and unchanged tuning are in [Level1 proof metadata](../../knowledge/playbooks/level1.yaml). External campaign receipt: `C:\Users\franj\AppData\Local\Temp\claude\s\033188518265\scratchpad\q078-campaign\campaign-receipt.json`, SHA-256 `582b9b9ee6c19a63652492f35b4245aea78892d39ac767263f16582ec9207986`. Audit root: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-078-q1814-fc992ea9429d\run\supervisor-audit`; its `verified-campaign-receipt.json` points to that external file.
- Final metadata checks passed:23PlaybookFile/WatchedPlayer tests,292Tools tests, build0warnings/0errors, docs/KB4194no findings(stale0/unverified1)/diff clean. The full-run receipt carried because source/tests/tools/data stayed unchanged. Q079's current state is [above](#079-temple-sacrifice-cleanup). Q946 remains coordinator minimap work outside the Qwen lane.
- Owned merged checkout, branch, Git administration/ref/reflog removed:9148paths/193502227bytes,1106ignored build files,0links/0native captures. Canonical runtime receipts remain; owner bytes and index entries were preserved.


## 077 held creatures and corpses in area counts
- Q1532/Q1531 accepted and fast-forward merged at hash/save671: `bfaf1cc22e4be2744739c072a16b01d17c8b0d83`, after designated b47 APPROVE `de0212d0-1af0-44ea-95c0-39b16484849d`. Accepted count37/100.
- Source/protocol checkpoint `fc0445cf1f688efc7e6f11d925fe01d376e6ced3` (tree `fe5002c3d08516ef36e99b28a7fecd1b8025e7d5`), reconciled onto `6f7faa37`; pin `D933D422313EA0E2`. Independent review accepted the held/corpse exclusions and dying control. Scope remains type39 creature filtering; carried objects, body-type6 and other condition types remain excluded (Q1534).
- Existing `RunThings` fixture: original production34pass/2genuine reds; fixed36green. Supervisor checks:37trigger/pin,4Behavior factory/replay,4style and3license passed. SDK completed3cycles with manual resume1 for the12-line XML budget. Independent sheet renewed11records (5ok/6not-ok), retaining25gap lines; `004B0620` stays PARTIAL/not-ok, and `00487C70` keeps its old stamp and confidence.
- Final reviewer ran all10projects on the checkpoint; the one stale-proof-metadata failure passed after the final metadata update (23PlaybookFile/WatchedPlayer tests,292Tools tests). Final docs/KB/diff gates passed, stale0/unverified1. Level1 seeds1–3 wins and byte-equal replays are in [the Level1 playbook](../../knowledge/playbooks/level1.yaml). Profile: `artifacts/qwen/qwen-077-q1532-q1531-area-creatures.json`; canonical audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-077-area-creatures-6951be8b4721\run\supervisor-audit` (`verified-campaign-receipt.json` points to the external campaign receipt, SHA-256 `6aef30994124e29ce398dd6b23982faa1763ddbb16cfa01aec46734208003c5c`; reviewer sheet `reviewer-renewal-fc0445cf.txt` SHA-256 `f6c22478dff66c007bc5f49ac41545629dc156edd0ef7020496ba6f2666be38a`).
- Owned merged checkout, branch, Git administration/ref/reflog removed:9141paths/193391676bytes,1106ignored build files,0links/0native captures. Canonical runtime receipts remain; owner file bytes and index entries were preserved.


## 076 crate-completion effects
- Rejected Q1501 attempt; no production edit or accepted-count increment. Q1501 remains OPEN high and leaves the Qwen lane for the coordinator's fixer; it is not restarted under a new ordinal to reset budget.
- Initial50-read watchdog consumed0cycles with no file change; manual resume1 retained the same task/session/checkout. Cycle1: compilation failed before test execution. Cycle2:13tests,8pass/5fail, comprising2 genuine missing-effect reds and3 earlier chain-fixture failures. Cycle3: valid terminal blocked report,0commands. Total3reservedcycles/2executedcommands; no reset or parent fixture rescue.
- Independent runtime review found the positive fixture used tile-only placement without slab stamps, so its reversed-order assertion was false. It did not establish the required clean size/non-row-major baseline; no source fix was authorized.
- Runtime: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-076-q1501-4cb0c5837f81\run`; canonical `changes.diff` is12842bytes, SHA-256 `f40c71c0d78d2f352b6f87ecef2c6e070f9f9b6820e6822ecdc246a1ccdc7a95`. Cycle receipts remain in `workflow-1798702958789201000`; `supervisor-audit/baseline-assessment.json` records the mixed failures.
- Owned checkout, branch, Git administration/ref/reflog removed:8274paths/87893362bytes/0links, ignored only bin/obj. Terminal report and rejection/cleanup receipts are retained; worker closed its own Concord claim. The separate Q1950 correction is recorded below.

## 075 Graveyard investigation
- Rejected bounded Q1950 attempt; no production change or accepted-count increment. The independent reviewer rejected its reordered fixture as a proof of the alleged default-wave duplicate. Q1950 remains OPEN; its canonical scope was corrected separately in `0c47c4f20015dc0af2c9ca9d8aac09cfceb3cbaa` after independent review, documenter gates and b47 APPROVE `23148bfe`. Direct-build reachability and exact native/clone totals remain UNKNOWN.
- SDK reserved1cycle but executed0testcommands; terminal report failed the required array-of-strings `tests` schema. No reset/resume or supervisor fixture rescue. The unaccepted test draft was preserved in canonical `changes.diff`, SHA-256 `f2179c2b431605b7310b9801428448b3d4a4aa8dde57e0703a7f213b91faff07`.
- Runtime: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-075-q1950-1b9628cefbec\run`; rejection/cleanup receipts and the hash-verified terminal report are in `supervisor-audit`. Owned checkout, branch, Git administration/ref/reflog removed:7800paths/52920551bytes/0links, no ignored files or native captures.

## 074 rat slab-chain selection
- Accepted and merged locally at exact `285381661719e5be9246b614cf0ee25b3dc03277` onto `b0b1c9a4f666f7b54198f22fc7f59fc4c3b938fa`, after b47 APPROVE `c6cc6464-7dab-4e11-8493-75a3bcd2f863`; counter35. The SDK and independent source review accepted the slab subset and four named-constant assertion corrections; no old test changed. No push; the owner's three existing files and staged state were preserved.
- Source checkpoint `70e04602064f8a621a0690bd9fd34d27719d1021`, tree `be8c48090d66911d04bae23f2633b3d2b53134b5`, is based on held master `b0b1c9a4f666f7b54198f22fc7f59fc4c3b938fa`. Hash/save669 and its pin are in [the ledger](../research/hash-versions.md#versions). [004BA0D0](../research/functions/004BA0D0.md) owns the slab-pick finding and remaining Q1885 room-list gap; caller confidence/status and helper ownership remain unchanged.
- Original-production proof:37 passed/1 selection failure (expected tile(3,1), actual(1,1)); SDK final38 focused/4 style/3 license passed, plus4 factory/replay checks. Root matched669 checks passed39 rat/slab/pin,4 factory/replay,4 style and3 license; inputs stayed stable. Generation receipts:15 rooms; journal2793ticks/64commands/2794matched hashes, header and commands unchanged. No worker/root campaign or full-suite result is claimed.
- Independent renewal sheet `supervisor-audit/reviewer-renewal-70e046020.txt`, SHA-256 `967f9fa3a01f0cb3e3aae1603d6b9b699259fa19b5f8fc9cbbdd4119d4676b93`, was verified, dry-run and applied once:8 records,2ok/6not-ok,27 remaining gap lines across24 questions. Unrelated gaps and inherited reaching-test claims remain; the verifier checked changed branches, without a fresh whole-function reread or fresh reaching-test execution.
- b47 Phase1 receipt `2a1acf3c` covers the fresh detached source build and clean campaign/replay runs; measured seed results and unchanged tuning are in [Level1 proof metadata](../../knowledge/playbooks/level1.yaml). This is not final merge approval. Receipt: `C:\Users\franj\AppData\Local\Temp\claude\s\033188518265\scratchpad\q074-campaign\campaign-receipt.json`, SHA-256 `b0fc9c1460c25ac85fd28043ce717687771e93057b62743b7cdc346340517656`.
- Final b47 gates on `285381661`: build0/0; Simulation7290, AI1111, Presentation4416, Data577, Tools292, Convert227, Assets70, Core60, Oracle3/25skipped and Behavior926/5skipped passed; KB4191/0stale/1inheritedunverified; docs/diff clean. Post-campaign changes were documentation and proof metadata only.
- Audit root: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-074-q1885-36d2ea0ba4b7\run`. Owned checkout, branch, Git administration/ref/reflog removed:9134 paths/192982624 bytes/0links, ignored only bin/obj; see `supervisor-audit/cleanup-receipt.json`.
- Subsequent attempts: [075](#075-graveyard-investigation) and [076](#076-crate-completion-effects) rejected; [078](#078-held-creature-door-opening) is merged; [079](#079-temple-sacrifice-cleanup) is pending final review.

## 073 lair first-slab ranking
- Accepted and merged locally at exact `81367985c72e3100150e1d53e784875238dc4136` onto `500c5f09b98aaf337185c68a56f4303c1866345b`, after b47 APPROVE `0dc6ee7b-2480-4755-92b8-55a9d81927ec`; counter34. Source checkpoint `6561a2c35197aa659fd57240b04f4e9c4d6510e5`. No push; the owner's three existing files were preserved.
- Qwen owns the product Lair correction and regression, with no supervisor product implementation rescue. The SDK accepted3/3 result is unchanged by the later test-harness repair. Cycle1: meaningful whole-original red,244 passed/1 selection failure. Cycles2/3:245 focused,4 style and3 license passed; manual resume1 corrected overclaiming finder comments only. Baseline fixture and regression oracle are unchanged.
- After b47 independently diagnosed set-deduplication of equal commands, the supervisor replaced exactly two `Except(cache)` calls in `ComputerKeepersTests` with a type-filtering `Where`, preserving duplicate replay commands. Independent `review_qwen073` APPROVED the test-only repair; assertions, ticks, seed and level are unchanged. Parent validation passed2 replay theories,4 style and3 license tests (`harness-validation.json`). The72 incoming UI/docs/Presentation paths and this repair are disclosed in `harness-ui-integration.json`; all6 core Lair source/test hashes remain identical.
- Independent source review APPROVED the matched665 checkpoint and native ranking point. The regression exercises the public acquisition service through `RequestedLairAttempt.Execute` and real `GameSimulation` movement/sleep turns; it proves no automatic idle/sleep scheduler or native-runtime equivalence. [004E0470](../research/functions/004E0470.md) retains PARTIAL/STRONGLY INFERRED and Q1825/Q1828.
- Matched665 focused/STRICT500 checks passed246, style4 and license3. [Hash/save665](../research/hash-versions.md#versions) records the pin. Generation receipts passed:15 rooms; journal2793ticks/64command frames/2794matched hashes, header and commands retained.
- Independent renewals were applied exactly once:16 records at the source checkpoint,2ok/14not-ok,60 remaining gap lines; only Q1824 closes. `renewals-apply.json` verifies all2537 frozen inputs were unchanged at the original stamp application; the later UI/test integration above is outside that historical freeze proof. The16 stamps remain bound to `6561a2c35`, without a new reading or gap change; `renewals-665.txt` SHA-256 `d2b0f8fae962b59974bf139f2f8ccf6dbe1db199b55856387afb0b10620bde51` preserves the independent sheet and CSV pointers.
- b47 campaign receipt `77e74380` records a fresh detached build, clean before/after, base ancestry and three Completed/Won/ReachedPickup seeds with byte-equal independent replays. Counts, final hashes and unchanged tuning are in [playbook proof metadata](../../knowledge/playbooks/level1.yaml). This receipt is not merge approval.
- Runtime: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-073-q1824-7f69690fbcd2\run`; SDK provenance is `result.json` and the cycle receipts, protocol/stamp/documentation receipts are in `supervisor-audit`. Campaign: `C:\Users\franj\AppData\Local\Temp\claude\s\033188518265\scratchpad\q073-campaign\campaign-receipt.json`, SHA-256 `5876609c2d504c53fcba3c836404435acac32af92184fe3890addf408f94e6f6`.
- Final b47 gates on `81367985`: build0/0, Simulation7213, Behavior926/5skipped, Presentation4317, Tools292 and license3 passed; KB4190/0stale/1inheritedunverified; docs/diff clean. Fresh campaigns reproduced all three prior final hashes with byte-equal replays; b47 retained the existing proof metadata. Receipt: `scratchpad/q073r2-campaign/campaign-receipt.json` under the Claude runtime above.
- Owned checkout/branch/Git admin/ref/reflog removed:9108 paths/192234642 bytes/0links, ignored only bin/obj; see `supervisor-audit/cleanup-receipt.json`.
- [079/Q1651/Q1652](#079-temple-sacrifice-cleanup) is merged; candidate080 is next.

## 072 finite-seam mining rounding
- Accepted and merged locally at exact `a4651b2983edeee210f27c375173269ad222dc3f` onto `0bcdb8a4c`, after b47 APPROVE `082315d8-7e20-4fa1-9649-a4404cb5c1e0`; counter33. Clean source checkpoint `380fb73afa9bc56082129294c69583647076b9d3`. No push; the owner's three existing files were preserved.
- Original SDK decision: REJECT, final3/3 BLOCKED. Cycle1 failed style from the supplied fixture guidance; cycle2 established original-production red (290 passed, two Q1595 failures); cycle3 passed the new tests but failed three old carrying payout expectations. The brief missed those assertions.
- Explicit supervisor integration used independently derived exact oracle corrections and comments only: loads1091/1091/818; a seeded818 purse plus the terminal272 becomes1090. `FullLoad=1090`, fixture inputs, commands, ticks and behavior guards remain unchanged. The new regression oracle is unchanged.
- Final matched664 focused/STRICT500 checks passed293, style4 and license3. Rooms15 regenerated; winning journal2793ticks/64commands/2794matched hashes retains its header and commands. The measured pin is in [the ledger](../research/hash-versions.md).
- b47 owns the fresh-build campaign proof at `380fb73af`: Level1 seeds1-3 Completed/Won/ReachedPickup with byte-identical independent replays. Measured ticks, hash counts and unchanged tuning are in the Q072 campaign receipt below; its playbook proof pointer is historical. This receipt is not merge approval.
- Independent stamps:24 records at the source checkpoint,10ok/14not-ok,78 remaining gap clauses; only Q1595 removed. Function status/confidence and all other gaps remain. One actual post-campaign documentation/stamp/proof-metadata pass completed before b47 final gates.
- Profile: `artifacts/qwen/qwen-072-q1595-mining-rounding.json`; runtime: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-072-q1595-9aed7bf77c69\run`. Receipts live in `supervisor-audit`; b47 campaign receipt: `C:\Users\franj\AppData\Local\Temp\claude\s\033188518265\scratchpad\q072-campaign\campaign-receipt.json`.
- Final b47 gates: build0 warnings/0 errors, Simulation7212, Behavior926/5skipped, Presentation4296, Tools292 and license3 passed; KB4187/0stale/1inheritedunverified; docs/diff clean.
- Owned checkout/branch/Git admin/ref/reflog removed:8939 paths/176576647 bytes/0links, ignored only bin/obj; see `supervisor-audit/cleanup-receipt.json` in the runtime above.
- Q1824 continued as [073](#073-lair-first-slab-ranking).

## 070 carry and Call to Arms batch
- Accepted and merged locally at exact `fbb41a7b0d66e298bb5cedc6b0de1e2b1e3500e7` onto `cce4aeb63`, after b47 APPROVE `420ea584-1360-4754-a015-cb1c72e9447c`; counter32. Source `682ab0f6`, clean campaign checkpoint `3f9b28835`. No push; owner3 files preserved.
- Original SDK decision: REJECT, final3/3 BLOCKED. The original full baseline was127 pass/4 intended red and included since-dropped Q1443 cases; its three fixtures failed the income precondition. Q1443/Q1445 source and record were restored exactly and the failed test removed. Both questions remain open with the coordinator; Q1410 is deferred. No supervisor fixture rescue.
- Q1403's original expected-state1/actual10 regressions were genuine. Explicit supervisor integration retained Q1403 only; fresh663 focused/STRICT500 checks passed130, style4 and license3, with stable inputs. The old rescue trace changes only final10 to1, its truthful comment and HYPOTHESIS method name; setup, stop condition and other assertions remain intact.
- Independent native/source review accepted the retained exits; whole00468420 remains HYPOTHESIS. Independent renewal at `682ab0f6`:27 records,24not-ok/3ok,86 remaining gap clauses; only three Q1403 clauses removed. Inherited00482DB0 remains unverified. Rooms15 regenerated; winning journal2793ticks/64commands/2794matched hashes retains its header and commands. Hash/save663 is in [the ledger](../research/hash-versions.md).
- b47 campaign proof at clean `3f9b28835`: fresh build; Level1 seeds1-3 Completed/Won/ReachedPickup with byte-identical independent replays; receipt in the runtime below. Documentation/proof metadata changes did not require campaign repeats.
- Profile: `artifacts/qwen/qwen-070-carry-and-call-upkeep.json`; runtime: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-070-carry-call-40deb73f4839`. Receipts live in `supervisor-audit` there; campaign/build receipts: `C:\Users\franj\AppData\Local\Temp\claude\s\033188518265\scratchpad\q070-campaign`.
- Qwen071 rejected after3/3 validation cycles: two compile/style failures, then original-code baseline345pass/6fail; production unchanged. Checkout/branch removed (8222 paths/86955389 bytes); count32. Q1558/Q1511 transferred to the coordinator. Patch and receipts: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-071-deadlines-gold-823a3e56a0b0`.

- Final b47 gates: build0/0, Simulation7210, Behavior926/5skipped, Presentation4241, Tools292, license3; KB4181/0stale/1inheritedunverified; docs clean. Its campaign and running-suite receipts were carried only over metadata/docs changes.
- Owned checkout/branch/Gitadmin/ref/reflog removed:8928 paths/176393166 bytes/0links, ignored onlybin/obj; see `supervisor-audit/cleanup-receipt.json` in the runtime above.

## 069 conversion-merge slab chain
- Accepted and merged locally at exact `5e880c66f260f85850ddb6721c050ccbaa651ba8` onto `418386409`, after b47 APPROVE `4cdddc63-96c7-446c-bc28-7d938e961f5c`; not pushed. Merged count31. Only [Q1343](../research/open-questions.md)'s chain clause is covered; remaining state/furniture gaps and Q1344 remain open.
- SDK decision: accept. Qwen owns the fixture, native recheck, core implementation and first documentation. Original production passed55/failed1 at the final chain assertion; fixed focused56/style4/license3 passed. `verified-baseline.json` freezes the test blob; `test-name-delta.json` records only the mechanical HYPOTHESIS marker, with setup/assertions unchanged. No supervisor fixture repair. Cycle1's schema failure consumed a validation cycle with0 commands and no refund.
- Final approved checks: build0 warnings/0 errors, Simulation7206, Behavior926/5skipped, Presentation4202, Tools292 and license3 passed. KB4181 records/0stale/1inherited unverified00482DB0; docs/diff clean. b47 accepted the existing campaign and paired-mutation receipts; no repeats. The earlier old-pin failure was a measurement, not a final green gate.
- Source checkpoint `250db5380ac9ef388e7c7189118cb34eba0fea17` has35 independent renewals (5ok/30not-ok; `renewal-apply.json`). Hash/save662 is in [the ledger](../research/hash-versions.md). Clean campaign proof at `9b331625a00f65a97ce9869ba6a2d4727409aa41` retained prior661 metadata during execution; see [playbook proof metadata](../../knowledge/playbooks/level1.yaml) and `verified-level1-proof.json`. Future campaign execution belongs to b47 under consensus390.
- Attempt1 ended with captured Ctrl+C-style termination; the owner later confirmed interrupting a terminal/session without establishing the precise sender. It made no source changes or validation; retained history is not evidence of a model defect.
- Owned worktree, branch and Git admin removed:9936 paths/258035706 bytes/0links; ignored files were bin/obj only. All three owner-file hashes stayed unchanged. Audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-069-q1343-attempt2-1bf2ccf01b3d\supervisor-audit`; `cleanup-receipt.json` records removal.

## 068 live-creature shot height
- Status: accepted and merged by ordinary fast-forward at exact `57692e8657899feb6d05862cbb1321c9ce0d028b` onto audit `3c321a849`, after designated reviewer `claude-code:b47aeacb` APPROVE `e8cc7f08-58b1-4563-9848-9d6fb6fda78e`; merged count30. Source checkpoint `8bd60f12d7e67594a6d30668f4b6a6910139ff24` and its37 renewals remain ancestors.
- Scope: only live-creature vertical overlap; [004B5590](../research/functions/004B5590.md) and [Q398](../research/open-questions.md) retain trap, corpse and Training Target height gaps and Q1006 doors; [004ABD60](../research/functions/004ABD60.md) retains probe Z; the other Q398 flight-height gaps also remain open. Whole-record confidence is unchanged.
- Canonical SDK result remains BLOCKED3/3, with one manual resume and no budget reset. Acceptance is the independently reviewed supervisor integration: Qwen supplied core math and initial docs; the supervisor mechanically corrected fixtures and added authored150% level3 coverage.
- Final approved checks: Release0 warnings/0 errors, Simulation7134 passed, Behavior926 passed/5 skipped, Presentation4173 passed, Tools292 passed and license3 passed; no failures. KB4174 records/0 stale; docs clean. `final-candidate.json` binds the approved head to actual tested heads and the comment-only delta; final Behavior, paired mutation and delta results remain in their canonical audit receipts. The SDK outcome is not a successful worker validation.
- Hash/save659 proof from clean checkpoint `7444a964b61ec5369c879333f920d8885a7feac7`: Level1 seeds1-3 won with matching independent replays and stable inputs; see [playbook proof metadata](../../knowledge/playbooks/level1.yaml) and `verified-level1-proof.json`. The source-checkpoint renewal retained75 gaps:27 not-ok,9 ok,1 not-needed; see `renewal-applied.json`.
- Owned worktree, Git admin and branch removed after inventory:9923 paths/9413 files/257433490 bytes,0 links; ignored files were bin/obj only, no native evidence. Audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-068-q398-f7a1fe7b5c17\supervisor-audit`; `master-merge-receipt.json` and `cleanup-receipt.json` record merge and removal. The canonical SDK result remains outside that subfolder.
## 043 view-stream draw order

- Status: merged exact `08bfdab8cff7019079bfbc7fcd87cc70b2ff94fd` after designated reviewer `claude-code:b47aeacb` APPROVED it (message `4587c993-eb11-4627-b0a1-d30bad5c8d2e`); preserving merge `7205b0bf80d5525dff6a15d5d5b6461b083cb0e0` includes upstream `c595`. Owned worktree and branch removed; merged count 26.
- Scope: [004386F0](../research/functions/004386F0.md) owns the generator correction; [00435660](../research/functions/00435660.md) maps the origin helper as PARTIAL. [Q2121](../research/open-questions.md) stays open. Whole-function confidence remains HYPOTHESIS; hash/save and simulation state are unchanged.
- Integration validation at the clean tracked merge head: Behavior 911 passed, 0 failed, 5 skipped; Presentation 4040, style 4 and license 3 passed, each with 0 failed/0 skipped. All 7515 input hashes matched before/after. The five C# blobs and 21 implements files match the approved head and reachable source checkpoint; all 23 record blobs are unchanged, so their stamps remain fresh. Receipt and reviewer bridge: Concord `QWEN043-INTEGRATION` review packet; external inputs were not attested.
- Earlier rebased validation used source checkpoint `6a600ac384e0ca4da424038ab36ad91b26a0f7ee` atop `841293149031b2c91e470a929ae2843d9fd29b98` plus its recorded documentation patch: Presentation 4040, style 4 and license 3 passed, each with 0 failed/0 skipped; 7513 input hashes were checked. Independent reviewer `review_qwen043` APPROVED the code and 23 renewals (2 ok, 21 not-ok).
- Earlier paired proof belongs to base `773e2bd3ed74e4a08e77916b44e115776074e5a7`: fixed Presentation 4024 passed, 0 failed; the original source with the same four new tests failed all four. The phases differed only in the production source; after restoring the fixed source, all 7511 input SHA-256 values matched the fixed phase. This is separate from the rebased validation.

## 023 per-creature fog order

- Status: merged by fast-forward at Claude-approved `6d3c54649a271438ad9df649bfdd38ddd49227ab`; the Qwen023 worktree and branch were removed after the cleanup inventory. Approval: Concord `000a408f-2a11-43fd-9d15-7745495b6fac`.
- Scope and residuals: [0048CC90](../research/functions/0048CC90.md), [live fog sight and remaining Q1392 consumers](../research/functions/004511A0.md), and [hash/save 652](../research/hash-versions.md#versions).
- Qwen supplied the bounded order change and initial documentation; after its budget was exhausted, the supervisor owned the final live-terrain repair. The discarded per-creature navigation refresh changed campaign trajectories. The approved repair leaves shared cache refresh cadence unchanged.
- Final-source focused checks passed 9 (4 fog, 5 WorldSight), campaign controls passed 3 with unchanged fixture assertions, and the strict pin passed 1. Paired checks passed 9 on the final source; the Qwen cached-sight variant failed the dig visibility assertion, and the original fog/order variant failed the order assertion (each 8 passed, 1 failed). These are regression checks, not native captures.

- Final-source broad checks passed 7,090 Simulation (no skips), 4 style and 3 license tests. After the metadata refresh, the final repository-bound Behavior receipt passed: 901 passed, 5 skipped, 0 failed. Ten independent reviewer sheets were applied once; Q1702, Q1392 and the other retained gaps remain open.
- [Proof metadata](../../knowledge/playbooks/level1.yaml) records the supervisor fresh-build Level 1 results, actual dirty-base execution and source binding to checkpoint `9690950f2`. Separately, Claude independently verified clean checkpoint `6d3c54649` in its own worktree: all ten test projects had zero failures (5 Behavior and 25 Oracle skips), with fresh seed wins. The supervisor proof remains a dirty-base execution.

## 024 parent-launch rounding

- Status: merged by fast-forward at `212253824fbd0855c426db0a6769658d8f1f89c2` after designated final reviewer `claude-code:b47aeacb` explicitly APPROVED that exact commit (message `32a23f1f-cdb1-4a63-943c-a0359f14ec39`). The Qwen024 worktree and branch were removed after guarded cleanup; the unique report was preserved once. Earlier `6862cf7c` technical approval is supporting evidence. Q965 remains open.
- All 22 independent renewals (2 ok, 20 not-ok) were applied once at code checkpoint `0740b3eec47885657f182f38a92942c77f076a02`.
- Scope and residuals: [004347E0](../research/functions/004347E0.md) owns the Q2115 parent-launch subset. RNG draws, speed/angle selection, HP, Z, APIs and hash/save are unchanged. Whole-function confidence remains HYPOTHESIS; other Q2115 gaps remain open.
- Trusted cycle 1 passed 5 focused, 4 style and 3 license tests. The same final five tests against the whole original production file at `1bd5fc328646ed2d97e655d04a6c56c901e6467e` passed 4 and failed `SignedParentLaunchQuotientsFloorTowardMinusInfinity` (expected -3, actual -2); restored/rebuilt final source passed 5. Full Presentation passed 3975. All runs had zero skips; final-source runs had zero failures. These are authored view fixtures, without whole-function gameplay or native-capture equivalence.
- Qwen owns the production, regression and first documentation drafts; the supervisor made no code/test corrections. Audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-024-q2115-ivfv14rb\supervisor-audit` (`paired-receipt.json`, `full-presentation-validation/cycle-1/receipt.json`, `reviewed-source-identities.json`, `stamp-apply-once.json`, `qwen024-combined.sheet`).

## Review focus
- The current owner-designated final reviewer is `claude-code:b47aeacb`. Only explicit owner instruction changes that role; other peer approvals do not satisfy the final approval gate.

- Real input must reach the consumer; tests must not bypass the defective entry point.
- Named constants/types and ordinary-path compatibility; no transliterated arithmetic.
- Tests must distinguish original from corrected behavior with independent expectations.
- Record/stamp freshness, hash/save implications and shipped reachability checked per task.
- Scope/audit cleanup and unchanged unrelated owner edits checked before merge.

## Validation

- 001/Q2127 is a manually corrected Qwen-assisted fix. Its worker received an incomplete attachment: late requirements were truncated ([delivery guidance](../../tools/qwen/README.md#complete-brief-delivery)). The supervisor stopped execution; the run remains FAILED/REJECTED. Audit: Concord `QWEN-FIX-001-Q2127`.
- 001 verification: independent review approved the final code, native evidence, regression value, style and license. Integrated Release checks: presentation tests 42 passed, 0 failed, 0 skipped; CSharpStyleTests 4 passed; LicenseHeaderTests 3 passed. The buildable Debug original-behavior counterfactual failed 3 tests and passed 39; restoring the fixed sources passed all 42. UI only; hash/save unchanged.
- 002/Q2139 is a declaration-corrected Qwen-assisted fix. Complete brief delivery was verified. The supervisor corrected two declaration-style errors, one inherited from the supplied fixture; worker lifecycle remains FAILED/REJECTED. Audit: Concord `QWEN-FIX-002-Q2139`.
- 002 verification: independent review approved code, native evidence, regression value, style and license. Release MessageTabsHudTests: 17 passed, 0 failed, 0 skipped; CSharpStyleTests 4 passed; LicenseHeaderTests 3 passed. The original full production-file counterfactual failed all 6 new cases and passed 11; restoring the byte-identical fixed file passed all 17. UI only; hash/save unchanged.
- 003/Q2137 completed all approved validation on its first pass, without supervisor code corrections; worker accepted after independent review and verification. Audit: Concord `QWEN-FIX-003-Q2137-OUTRO`.
- 003 verification: independent review approved code, native evidence, regression value, style and license. Release focused tests: 29 passed; CSharpStyleTests 4 passed; LicenseHeaderTests 3 passed; all had 0 failed and 0 skipped. The exact original gallery-file counterfactual failed 3 tests and passed 26; restoring the byte-identical fixed file passed all 29. UI only; hash/save unchanged.
- 004/Q2137 completed all approved validation on its first pass, without supervisor code corrections; worker accepted after independent review and verification. Audit: Concord `QWEN-FIX-004-Q2137-FONT`.
- 004 verification: independent review approved code, native evidence, regression value, style and license. Release FrontEndMenuHudTests: 22 passed; CSharpStyleTests 4 passed; LicenseHeaderTests 3 passed; all had 0 failed and 0 skipped. The exact original HUD-file counterfactual failed 2 tests and passed 20; restoring the byte-identical fixed file passed all 22. UI only; hash/save unchanged.
- 005/Q2137 retry 2 passed approved validation without supervisor code corrections; worker accepted after independent review and verification. Attempt 1 remains FAILED/REVISE solely because the supervisor edited the plan before the adapter finished its scope check. Audit: Concord `QWEN-FIX-005-Q2137-RANGE`.
- 005 verification: independent review approved code, native evidence, regression value, style and license. Release focused tests: 39 passed; CSharpStyleTests 4 passed; LicenseHeaderTests 3 passed; all had 0 failed and 0 skipped. The counterfactual using both original production files failed 5 tests and passed 34; the one using only the original HUD file failed 1 and passed 38; restoring the byte-identical fixed sources passed all 39. UI only; hash/save unchanged.
- 006/Q2137 completed approved validation on its first pass, without supervisor code corrections; worker accepted after independent review and verification. Audit: Concord `QWEN-FIX-006-Q2137-RESET`.
- 006 verification: independent review approved code, native evidence, regression value, style and license. Release focused tests: 40 passed; CSharpStyleTests 4 passed; LicenseHeaderTests 3 passed; all had 0 failed and 0 skipped. The exact original HUD-file counterfactual failed 1 test and passed 39; a model-only reset also failed 1 and passed 39 because the thumb stayed scrolled; restoring the byte-identical fixed sources passed all 40. UI only; hash/save unchanged.
- Q1559 remains deferred; see closed Concord task `QWEN-FIX-001`.

### 007: Hash647 experience threshold

- Status: merged after Claude b47's explicit APPROVE.
- Source: slice19/unit11, original `4078003a3`; [adder scope and coverage](../research/functions/00457880.md), remaining [Q1274 producer contracts](../research/functions/0051DC40.md), and [hash/save647 composition](../research/hash-versions.md#versions) live in their canonical records.
- Worker execution remains FAILED/REJECTED after the supervisor-supplied local-constant naming error. Supervisor intervention: eight test identifier replacements, test BOM removal and CRLF-to-LF normalization; `CreatureLevelRules.cs` retained the worker bytes. Audit: Concord `QWEN-FIX-007-Q1701-EXPERIENCE`.
- Verification: corrected focused tests passed 44; original and unconditional-cap counterfactuals each passed 43 and failed 1, then restored code passed 44. Final integration checks passed 184 simulation/snapshot/determinism, 4 style, 3 license and 1 AI-origin tests. Full Behavior passed 901, failed 0 and skipped 5 (906 total). Independent PhaseC review found no remaining findings.
- Proof details: [current clean Hash647 Level 1 metadata](../../knowledge/playbooks/level1.yaml). Ten independent stamp renewals are current, with retained gaps in their records and zero stale stamps.

### 008: Options numeric endpoints

- Status: merged after Claude b47's explicit APPROVE. Numeric endpoints alone are built; [Q2140 geometry/state remains open](../research/functions/00414750.md). Hash/save remains 647.
- Attempt 1 failed with 11 test-style errors before behavior tests. Attempt 2 made no edits or tests and ended at the client output cap. Attempt 3 reused the first production patch with six `var` and four collection-style corrections and passed its validators. Supervisor-only production edits corrected the native citation and named the existing 640/1920 constants without changing arithmetic. Final supervisor test-only cleanup added explicit `x`/`y`/`size`/`advance` names at the `Digits` call sites, including `CheckSlider`; signatures, values, order and assertions were unchanged. The primary reviewer accepted the exact cleanup and its newly executed validation artifacts. The final code and execution artifacts were independently accepted; supervisor acceptance is recorded for that reviewed result. Audit: Concord `QWEN-FIX-008-Q2140-ENDPOINTS`.
- Verification: endpoint HUD tests passed 15; the original renderer with new metadata/tests retained passed 9 and failed all 6 new cases; restored code passed 15. Full Presentation passed 3930, style 4 and license 3, all with 0 failed/0 skipped. The actual reviewer accepted the final code and execution artifacts.
- The [owner-requested output-cap default](../../tools/qwen/README.md#configured-output-limit) was separately approved by Claude b47 and merged as `4d7aeead3`; all 44 Python tests passed on master. Concord `QWEN-OUTPUT-CAP-DEFAULT-20261228` owns that tooling change; it is not another game fix.
- Endpoint code is committed at `4215f7472`; seven independent PARTIAL/not-ok stamps are committed in `b497343c7`. Retained [geometry/state and related gaps](../research/functions/00414750.md) include Q2140, Q1460, Q2141, Q2126 and Q2143; [generic digit coverage Q2200](../research/functions/00415650.md) remains open. The verifiers and primary reviewer accepted the endpoint code; no qualifying session-origin formatter reach is claimed.

### 009: Top Keepers header font

- Status: merged after Claude b47 APPROVE; remaining gaps are in [0053DBD0](../research/functions/0053DBD0.md).
- Code `9acc46bf4`; stamp commit `e45f1609b` renews 16 records (1 ok, 15 not-ok), with 0 stale stamps. Eight mapped unstamped records remain unverified.
- The worker completed the prescribed two-file patch without supervisor code corrections and ran no tests. Audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-009-q2138-header-font-attempt2-2_zey8wo\supervisor-audit`.
- Supervisor verification: full Presentation 3931 passed, focused class 25 passed, style 4 passed and license 3 passed, all with 0 failed/0 skipped. The original production renderer with the new test retained passed 24 and failed the new font assertion; restored byte-identical sources passed 25. The actual reviewer accepted the code and paired regression proof.

### 010: Keeper hidden-door face

- Status: merged after Claude b47 APPROVE; hero phase and other gaps remain in [0043E860](../research/functions/0043E860.md), with dig-driven coverage in [004419D0](../research/functions/004419D0.md). Hash/save remains 648.
- Code `9c29cc12f`; stamp commit `54753216b` renews 34 records (4 ok, 30 not-ok), with 0 stale stamps. One mapped unstamped record remains unverified.
- The worker's two-file patch needed no supervisor code corrections. Audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-010-q2104-jcnbqm96\supervisor-audit`.
- Verification: focused 16, style 4, license 3 and full Presentation 3933 passed, all with 0 failed/0 skipped. The actual original production file with the new tests retained passed 15 and failed the new assertion (expected 3, actual 2); restored identical sources and DLLs passed 16. The actual reviewer accepted the code and paired proof.

### 011: Top Keepers columns and alignment

- Status: merged after Claude b47 APPROVE; [0053DBD0](../research/functions/0053DBD0.md) owns the repaired scope and remaining gaps. Hash/save remains 648.
- Code `97423cb39`; stamp commit `e40d9f184` renews 16 records (1 ok, 15 not-ok), with 0 stale stamps. Eight mapped records remain unstamped; the new [00533380](../research/functions/00533380.md) helper remains READ, unmirrored and unverified.
- The worker's exact two-file patch needed no supervisor code corrections. Audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-011-q2138-dtqwalny\supervisor-audit`.
- Verification: focused 33, style 4, license 3 and full Presentation 3941 passed, all with 0 failed/0 skipped. The actual original production file with the new tests retained passed 29 and failed four new position cases; restored identical sources and DLLs passed 33. The actual reviewer accepted the code, alignment helper and paired proof.
- Deferred candidate: [Q1920](../research/functions/00444970.md).

### 012: Top Keepers numeric padding

- Status: merged after Claude b47 APPROVE; [0053DBD0](../research/functions/0053DBD0.md) owns the repaired formatting scope and residual Q2131 inputs. Hash/save remains 648.
- Code `8d32eaa1b` has 16 independent renewals applied (1 ok, 15 not-ok), with 0 stale stamps. Eight mapped records remain unstamped.
- The worker's exact two-file patch needed no supervisor code corrections. Audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-012-q2131-zs6zqxpu\supervisor-audit`.
- Verification: focused 37, style 4, license 3 and full Presentation 3945 passed, all with 0 failed/0 skipped. The full actual base production file with unchanged new tests passed 32 and failed five assertions, including the prior rank-position control; restored identical sources and all DK2 DLLs passed 37. The actual reviewer accepted the native formatting contract and paired proof.
- Deferred candidate: [Q964](../research/functions/0044DEC0.md).

### 013: Whip effect request height

- Status: merged after Claude b47 APPROVE; [00499C20](../research/functions/00499C20.md) owns the repaired request height, remaining Q924 and pending native visual acceptance. Hash/save remains 648.
- Code `57de21cab` has two independent renewals applied (both not-ok), with 0 stale stamps.
- The worker's exact three-line patch needed no supervisor code corrections. Audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-013-q1992-m6dsu40n\supervisor-audit`.
- Verification: focused Simulation 45 and Behavior 2 passed. The full actual base production file with unchanged tests gave Simulation 44 passed/1 failed and Behavior 1 passed/1 failed; restored identical sources and all DK2 DLLs passed Simulation 45 and Behavior 2. Full Behavior passed 901, failed 0 and skipped 5; style 4 and license 3 passed. The actual reviewer accepted both independent one-tile height failures and the restored proof.
- Deferred candidate: [Q966](../research/functions/00572820.md).

### 014: Impact-sound request height

- Status: merged after Claude b47 APPROVE; [004998A0](../research/functions/004998A0.md) owns the repaired emitter scope and unchecked downstream limits. Q1993's mesh-cache command coverage remains open. Hash/save remains 648.
- Code `ca78a8e67` has three independent renewals applied (1 ok, 2 not-ok), with 0 stale stamps. Justified local-emitter closure promotes only 004998A0 to BUILT; both callers remain PARTIAL.
- The worker's exact four-file patch needed no supervisor code corrections. Audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-014-q1993-aq0jy8os\supervisor-audit`.
- Verification: focused 47 passed; the full actual base production file with identical tests passed 36 and failed all 11 predicted height cases; exact restoration passed 47. Full Simulation passed 7061 with 0 failed/0 skipped; style 4 and license 3 passed. Fixed/restored sources and all DK2 DLLs matched; test sources and DLL matched across all phases. The actual reviewer accepted the native/code and execution proof.
- Deferred candidate: [Q956](../research/functions/004075E0.md).

### 015: Created-Imp landing contact sound

- Status: merged after Claude b47's explicit APPROVE; [00481750](../research/functions/00481750.md) owns the repaired contact sound, and [0046EAB0](../research/functions/0046EAB0.md) retains the other creation and level-start landing gaps. Hash/save remains 648.
- At code `3d6065a74`, six independent not-ok renewals were applied; both owners and all four carries remain PARTIAL.
- The worker applied the exact prescribed two-file patch and ran no tests. Its adapter execution remains FAILED/REJECTED after IDE0007 in the supervisor-prescribed SoundSourceId declaration; the supervisor changed only that declaration to `var`. The corrected result was accepted after actual independent review. Audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-015-q1714-jdkubspf\supervisor-audit`.
- Original checkpoint verification: focused 36 passed; the full actual base production file with identical tests passed 35 and failed the new command-origin F6 assertion; exact restoration passed 36. Full Simulation passed 7062 with 0 failed/0 skipped; style 4 and license 3 passed. Test source/DLL matched across all phases, and fixed/restored production and all DK2 DLLs matched; identities were recorded before execution.
- Integration preserves master `ab4f4b2be`: focused 36, full Simulation 7067, style 4 and license 3 passed with 0 failed/skipped; the inherited master baseline recorded 87 stale stamps, and Qwen015 adds none.
- Deferred candidate: [Q594](../research/functions/004386F0.md), queued at 040.

### 016: Accepted Leave current-job stamp

- Status: merged after Claude b47's exact-head APPROVE; [00459FD0](../research/functions/00459FD0.md) owns the repaired subset and [Q1644](../research/open-questions.md) retains its other items. [hash/save 649](../research/hash-versions.md#versions) records the protocol refresh.
- Code `a72caaf1d` has ten independent renewals (1 ok, 9 not-ok), with 0 stale stamps; 004750B0 remains unstamped.
- The actual named reviewer approved the final Qwen code, regressions and executed proof. Audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-016-q1644-attempt3-1vsjidsx\supervisor-audit`.
- Verification: focused 133 passed; actual original production passed 131/failed 2, the earlier prototype passed 132/failed 1 at the refusal boundary, and exact restoration passed 133. Test source/DLL matched across all phases and fixed/restored DK2 DLLs matched. Full Simulation passed 7069 with 0 failed/0 skipped; style 4 and license 3 passed. Final Behavior passed 901 with 0 failed/5 skipped.
- Deferred candidate: [Q2121](../research/functions/004386F0.md), queued at 043.

### 017: Torture device occupancy states

- Status: merged after Claude b47's exact-head APPROVE; [004F2180](../research/functions/004F2180.md) owns the repaired selector subset and [Q991](../research/open-questions.md) retains its other items. [Hash/save 650](../research/hash-versions.md#versions) records the protocol refresh.
- Code `469add849` has fourteen independent renewals (4 ok, 10 not-ok), with 0 stale stamps; Q991 retains its remaining selection and action gaps.
- The worker returned BLOCKED with an unapplied out-of-scope production proposal; its failed result has 0 validations. After worker exit, the parent mechanically integrated the actual-reviewer-approved Qwen-authored diff. Audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-017-q991-inn2t3fe\supervisor-audit`.
- Verification: the fresh whole-original selector proof passed 112 fixed, then 109 passed/3 failed with actual original production (states 130/132/133), then 112 passed restored. Test source/DLL matched across all phases; fixed/restored seven DK2 DLLs matched. Full Simulation passed 7074; style 4 and license 3 passed, all with 0 failed/0 skipped. Final Behavior passed 901 with 0 failed/5 skipped after the proof metadata refresh.

### 018: GROUP birth floor response

- Status: merged after Claude b47's exact-head APPROVE; [00435F20](../research/functions/00435F20.md) owns the repaired birth-floor subset and [Q620](../research/open-questions.md) retains contact-child initialization/order. This presentation correction leaves hash/save 650 and simulation state unchanged; no new Level 1 proof is required.
- Code `9cbc159c3` has twenty independent renewals (2 ok, 18 not-ok), with 0 stale stamps.
- The worker authored the source, regression and first documentation draft, plus two unapplied EffectChain amendments. Its blocked/failed result has 0 validations and the adapter rejected it. After the process ended, the parent mechanically integrated only the actual-reviewer-approved amendments; worker success is not claimed. Audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-018-q620-ljuk_u4i\supervisor-audit`.
- Verification: fresh full Presentation passed 3955 fixed; the actual whole-original production file passed 3952 and failed all three affected tests; exact restoration passed 3955, with 0 skips throughout. Test sources/DLL matched across all phases; fixed/restored ten DK2 DLLs matched. Style 4 and license 3 passed. The new view/helper regression and both corrected old tests detect the original; no gameplay-origin or native-runtime proof is claimed.

### 019: Child effect admission

- Status: merged after Claude b47's exact-head APPROVE; [004386F0](../research/functions/004386F0.md) owns the effect-typed routing scope and [Q2119](../research/open-questions.md) the fixture limits. Hash/save 650 and simulation state are unchanged; no new Level 1 proof is required.
- Code `ab34eb917` has twenty independent renewals (2 ok, 18 not-ok), with 0 stale stamps; element allocation Q2125 and the other residuals remain open.
- Fresh attempt 2 revised tests, control and report on the mechanically seeded prior Qwen patch; production stayed unchanged. Its completed report is valid, with adapter awaiting_review/errors=[] at capture; the actual independent reviewer gave final PASS. Audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-019-q2119-attempt2-k68uh9ni\supervisor-audit`.
- Verification: full Presentation passed 3966 fixed, 3960 passed/6 failed with exact whole-original production, 3964 passed/2 failed with the actual rejected parent-ID prototype, then 3966 passed restored; 0 skips throughout. Test sources/DLL matched across all four phases and fixed/restored ten DK2 DLLs matched. Style 4 and license 3 passed. These are view/helper fixtures, with no gameplay, native-runtime or visual claim.

### 020: Temple offering picked point

- Status: merged after Claude b47's exact-head APPROVE; code `a59666d86`. [004075E0](../research/functions/004075E0.md) owns the Temple point contract, proof limits and remaining Q957 arms. Hash/save remains 650.
- Code `a59666d86` has eleven independent not-ok renewals applied, with 0 stale stamps; other Q957 arms remain open.
- The actual reviewer approved the integrated code, tests and measured proof. Audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-020-q957-rxrfmqok\supervisor-audit`.
- Verification: fresh Presentation and Godot builds in all three phases; Presentation passed 3969 fixed, 3967 passed/2 point failures original, then 3969 restored, with 0 skips. The original execution explicitly pinned the final test DLL, keeping that DLL identical across all three phases; fixed/restored source and DLL identities matched. Worker style 4 and license 3 passed.

### 021: Imp dig/mine work arrival
- Status: merged after Claude exact-head APPROVE of `08dc9cf999c127c59e50145e1dc20aff494d3abf`; production checkpoint `22c5fb270` has 22 independent renewals applied; four records were qualified at revised test checkpoint `30ee3ec5` for entry-only diagonal coverage and the open Q1418 next-tick exit. The other 90 gaps remain open; only the two Q1417 gaps are removed. [Q1417 scope](../research/functions/00465790.md) and [hash/save 651 proof](../research/hash-versions.md#versions) are recorded in their canonical homes.
- Paired whole-original production proof compiled with unchanged tests: 6 passed/4 failed; restored fixed sources passed 10/10. Revised verification: Simulation 7,081 passed with 0 skips, style 4 and license 3 passed, all with 0 failures. The prior Behavior execution passed 901 with 5 skips on unchanged production; it was not rerun for this test/documentation revision.
- Review minor: tests do not isolate failure ordering with a live route; current code has the required order. Other open questions and function-record gaps remain unchanged.
### 022: Effect element launch rounding
- Status: merged after Claude exact-head APPROVE of `c8de7ccf0e2ee4ab7b19458a18da32e097da655c`; independent reviewer `review_qwen022` APPROVE. [00435F20](../research/functions/00435F20.md) retains HYPOTHESIS/PARTIAL/not-ok, with Q594, Q620 and Q2118 residuals; 20 independent code-bound renewals (18 not-ok, 2 ok) are complete at `715c5abd243f4b752397d30d9c4b0cf617fbcfd2`. Neutral-owner palette and RNG draw order are unchanged.
- Whole-original production compiled with the unchanged final new fixture: 1 passed/1 failed (expected -3, actual -2); restored fixed production passed 2/2. Full Presentation then exposed one stale launch X pin, corrected from -3252 to -3253 with reviewer approval. Final integration passed 3972 Presentation, 4 style and 3 license tests, with 0 failures/skips. Worker focused checks passed 18 tests. These are view/helper fixtures, with no native-runtime or visual claim.
- Validation receipt: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-022-q2118-attempt2-xvss7t2t\supervisor-audit\combined-validation.json`. Style/license ran separately after the original wrapper timed out following completed Presentation; all 7504 input raw/blob hashes matched across phases. Later docs/tooling-only changes and the added `stream_progress.mjs` are qualified in `post-tooling-original-proof-qualification.json` beside that receipt; the original executions are preserved without a fresh-execution claim.
### 025: Slap-reaction completion

- Status: merged after Claude exact-head APPROVE of `e1174380a03786d2a9baec496d7dc5096d1f49ae`; owned worktree and branch removed. The independent reviewer approved the bounded completion change; Q1801 start timing and other Q1397 consumers remain open. Eight independent renewals bind to code checkpoint `9ae8c1ba795aaac1aadcc1942cfa61a502cfbda8` (seven not-ok, one ok); only the two local Q1397 gaps were removed.
- Whole-original production compiled with the final focused tests: 109 passed/10 failed; fixed production passed 119/119. STRICT500 passed `0x0B22073340696DC3`; [hash/save 653](../research/hash-versions.md#versions) records the journal refresh, and [playbook proof metadata](../../knowledge/playbooks/level1.yaml) records the fresh build, three winning seeds, independent replays and dirty execution identity. No native experiment is claimed.
- Rebased verification passed at `9ae8c1ba7`: Simulation 7,097 passed/0 failed/0 skipped; Behavior 901 passed/0 failed/5 skipped; CSharpStyle 4 passed/0 failed/0 skipped; License 3 passed/0 failed/0 skipped (`rebased-final-validation-receipt.json`). Audit receipts: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-025-q1397-attempt2-10phrggr\supervisor-audit`.

### 053: Public-command loose-gold banking coverage

- Status: merged `a4174757b8c713ae1034216503d7e57b6dfee91c` after designated reviewer `claude-code:b47aeacb` APPROVE `e72df95e-3159-4417-9d62-8734bf3d68ec`; owned checkout, branch and build outputs removed (146,313,196 bytes). This is coverage only; production and hash/save are unchanged. [004F3B60](../research/functions/004F3B60.md) owns the covered route and remaining gaps; Q1357 stays open.
- Final trusted SDK cycle 3 passed 38 focused, 4 style and 3 license tests, each with 0 failed/0 skipped. Cycle 1 stopped at IDE0007 before execution; cycle 2 passed. One manual resume retained the three-cycle limit. The actual reviewer confirmed the object-removal assertion resolved its sole objection; the SDK decision is accept. Fresh checks on held base `4c4d863d17fbc41c4d6330ad45187fff920d2da6` also passed 38 focused, 4 style and 3 license tests, each with 0 failed/0 skipped.
- Paired proof on base `72e573ee6e91c1cc950dad617b4bee923585869e`: baseline 38 passed; the reviewer-proposed context-null guard of `SlabChain.Added`'s banking call passed 37 and failed only the new public-command test (expected 120, actual 0); restored 38 passed. This proves coverage of existing behavior. Input hashes and original source/test bytes were restored; see the paired-proof receipt.
- Audit directory: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-053-q1357-9c4f368d8029\supervisor-audit`. `paired-proof-summary.json` and adjacent phase receipts/logs preserve the earlier-base proof above; checkpoint-specific verification belongs in its own receipts. `renewal-apply-result.json` records the independent not-ok renewal at `236e83f1074995d70ebf5ac3b55573e92e91c4de`; all six remaining gaps are retained.

## Queue

| Ordinal | Source slice | Finding | Status |
|---|---|---|---|
|001|slice-28|Q2127; [0052A1F0](../research/functions/0052A1F0.md), fixed movie scrollbar thumb|merged 822ea918c|
|002|slice-28|Q2139; [004129E0](../research/functions/004129E0.md), message-button hover art|merged|
|003|slice-28|Q2137; [0053C120](../research/functions/0053C120.md), Outro caption string table|merged|
|004|slice-28|Q2137; [0053C120](../research/functions/0053C120.md), movie-caption font|merged|
|005|slice-28|Q2137; [0053B3F0](../research/functions/0053B3F0.md), movie scroll maximum|merged|
|006|slice-28|Q2137; [0053B3F0](../research/functions/0053B3F0.md), movie-page reentry position|merged|
|007|slice-19/unit11|Q1701; [00457880](../research/functions/00457880.md), scaled experience threshold|merged|
|008|slice-28|Q2140; [00414750](../research/functions/00414750.md), Options numeric endpoints|merged|
|009|slice-28|Q2138; [0053DBD0](../research/functions/0053DBD0.md), Top Keepers header font|merged|
|010|slice-27|Q2104; [0043E860](../research/functions/0043E860.md), keeper hidden-door face|merged|
|011|slice-28|Q2138; [0053DBD0](../research/functions/0053DBD0.md), Top Keepers columns/alignment|merged|
|012|slice-28|Q2131; [0053DBD0](../research/functions/0053DBD0.md), Top Keepers numeric padding|merged|
|013|slice-24|Q1992; [00499C20](../research/functions/00499C20.md), whip request height|merged|
|014|slice-24|Q1993; [004998A0](../research/functions/004998A0.md), impact-sound request height|merged|
|015|slice-19|Q1714; [00481750](../research/functions/00481750.md), created-Imp landing contact sound|merged|
|016|slice-18|Q1644; [00459FD0](../research/functions/00459FD0.md), accepted Leave current-job stamp|merged|
|017|pilot|Q991; [004F2180](../research/functions/004F2180.md)|merged|
|018|slice-27|Q620; [00435F20](../research/functions/00435F20.md)|merged|
|019|slice-27|Q2119; [00436430](../research/functions/00436430.md)|merged|
|020|pilot|Q957; [004075E0](../research/functions/004075E0.md)|merged|
|021|slice-12|Q1417; [00465790](../research/functions/00465790.md), entry acceptance only — diagonal entry selects 14/26 then drops on the next tick (Q1418 residual, both outcomes tested; production fix open)|merged|
|022|slice-27|Q2118; [00435F20](../research/functions/00435F20.md)|merged|
|023|slice-23|Q1702; [0048CC90](../research/functions/0048CC90.md), fog-order subset only — per-creature sight inside the creature update (other arms open)|merged `6d3c54649`; worktree and branch removed|
|024|pilot|Q2115; [004347E0](../research/functions/004347E0.md), parent-launch rounding subset only|merged `212253824`; worktree and branch removed; [approval and verification](#024-parent-launch-rounding)|
|025|slice-20|Q1397 slap-reaction completion only; [0046F1F0](../research/functions/0046F1F0.md) shared handler, [00470C00](../research/functions/00470C00.md) thunk; SlapRules.cs. Other Q1397 systems and Q1801 slap-start timing remain open.|merged; worktree and branch removed; [approval and verification](#025-slap-reaction-completion)|
|026|slice-19|Q1426; [00470E30](../research/functions/00470E30.md)|deferred: prior Q1426 attempts 1-3 exhausted; no automatic retry|
|027|slice-12|Q1410; [00466F30](../research/functions/00466F30.md)|rejected: second lookup watchdog stop, partial source only, no regression or validation; owned worktree and branch removed; Q1410 remains open|
|028|slice-16|Q1558; [004C5650](../research/functions/004C5650.md)|candidate|
|029|slice-20|Q400; [00460FE0](../research/functions/00460FE0.md)|candidate|
|030|slice-27|Q2120; [004386F0](../research/functions/004386F0.md)|candidate|
|031|pilot|Q986; [004C0BE0](../research/functions/004C0BE0.md)|candidate|
|032|slice-24|Q924; [00499C20](../research/functions/00499C20.md)|candidate|
|033|slice-13|Q1414; [0046F810](../research/functions/0046F810.md)|candidate|
|034|slice-12|Q560; [004662E0](../research/functions/004662E0.md)|candidate|
|035|slice-17|Q1411; [00468910](../research/functions/00468910.md)|candidate|
|036|slice-25|Q2008; [004FF260](../research/functions/004FF260.md)|candidate|
|037|slice-14|Q1511; [00516670](../research/functions/00516670.md)|candidate|
|038|slice-24|Q1986; [004F2370](../research/functions/004F2370.md)|candidate|
|039|slice-14|Q1377; [00514590](../research/functions/00514590.md)|candidate|
|040|slice-27|Q594; [004386F0](../research/functions/004386F0.md)|candidate|
|041|slice-19|Q1241; [0048C800](../research/functions/0048C800.md)|candidate|
|042|slice-09|Q1285; [004F29A0](../research/functions/004F29A0.md)|candidate|
|043|slice-27|Q2121; [004386F0](../research/functions/004386F0.md)|merged `08bfdab8c`; worktree and branch removed; [approval and verification](#043-view-stream-draw-order)|
|044|slice-14|Q1508; [005162E0](../research/functions/005162E0.md)|candidate|
|045|slice-10|Q755; [00520BB0](../research/functions/00520BB0.md)|candidate|
|046|slice-23|Q1533; [0048CC90](../research/functions/0048CC90.md)|candidate|
|047|slice-18|Q1640; [00459DE0](../research/functions/00459DE0.md)|candidate|
|048|slice-19|Q974; [004A3840](../research/functions/004A3840.md)|candidate|
|049|slice-09|Q1290; [004A0770](../research/functions/004A0770.md)|merged aa0876731 after b47 APPROVE; owned worktree, branch and build outputs removed|
|050|slice-11|Q1346; [004ECB70](../research/functions/004ECB70.md)|merged `c5dff1509` after b47 APPROVE `17892380-3a28-4890-86e6-b41a37d95b01`; growth/merge only, removal/sale Q1346 and conversion Q1343 open. SDK BLOCKED/REJECT 3/3 preserved; supervisor integrated measured pin/protocol. Owned checkout, branch and build outputs removed (257,007,604 bytes). Audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-050-q1346-876fyq1s\supervisor-audit\final-review-packet.json`.|
|051|slice-20|Q1571; [00451FD0](../research/functions/00451FD0.md)|candidate|
|052|pilot|Q982; [0048E6A0](../research/functions/0048E6A0.md)|candidate|
|053|slice-11|Q1357; [004F3B60](../research/functions/004F3B60.md), loose-pile clause only; other clauses remain open.|merged a4174757b8 after b47 APPROVE; owned checkout/branch removed; see item 053 above|
|054|slice-19|Q1715; [00481750](../research/functions/00481750.md)|deferred/rejected: both regression oracles superseded; public post-tick route coupled to Q2085/pickup vector stop. No production change; count29. SDK reserved3/3 stages, only2 executed validators; blocked final report retained. Owned checkout/branch removed (85,465,415 bytes). Audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-054-q1715-0714b7ef6a4e\result.json`.|
|055|slice-18|Q1614; [00498D20](../research/functions/00498D20.md)|deferred/rejected: compiler-only cycle1; cycle2 65pass/1setup-fail (no eligible wall Anvil), no qualifying position oracle. No production change; count29. Final blocked SDK stage ran no validators. Owned checkout/branch (85,517,388 bytes) and completed compiler probe removed. Audit: `C:\Users\franj\AppData\Local\Temp\qwen-batch100-055-q1614-ae130c99321d\result.json`.|
|056|slice-23|Q1925; [004EDF20](../research/functions/004EDF20.md)|candidate|
|057|slice-26|Q2036; [004FF5C0](../research/functions/004FF5C0.md)|candidate|
|058|slice-25|Q1382; [004FD750](../research/functions/004FD750.md)|candidate|
|059|slice-19|Q1190; [00470E30](../research/functions/00470E30.md)|candidate|
|060|slice-14|Q1297; [004DE620](../research/functions/004DE620.md)|candidate|
|061|slice-22|Q1891; [00513F60](../research/functions/00513F60.md)|candidate|
|062|slice-21|Q1855; [00499CA0](../research/functions/00499CA0.md)|candidate|
|063|slice-04|Q1086; [004DD820](../research/functions/004DD820.md)|candidate|
|064|slice-07|Q1215; [004F48E0](../research/functions/004F48E0.md)|candidate|
|065|pilot|Q944; [00518AD0](../research/functions/00518AD0.md)|candidate|
|066|pilot|Q973; [004E2C70](../research/functions/004E2C70.md)|candidate|
|067|slice-22|Q1778; [0044E9E0](../research/functions/0044E9E0.md)|candidate|
|068|slice-02|Q398; [004B5590](../research/functions/004B5590.md), live-creature height only|accepted/merged `57692e865` after b47 APPROVE; count30; [closure evidence](#068-live-creature-shot-height)|
|069|slice-11|Q1343; [004ED7B0](../research/functions/004ED7B0.md)|accepted/merged `5e880c66f` after b47 APPROVE; count31; [closure evidence](#069-conversion-merge-slab-chain)|
|070|batch|Q1403 only|accepted/merged `fbb41a7b` after b47 APPROVE; count32; [closure evidence](#070-carry-and-call-to-arms-batch)|
|071|batch|Q1558, Q1511|rejected3/3, no production implementation; coordinator owns both; [outcome](#070-carry-and-call-to-arms-batch)|
|072|slice-17|Q1595; [004971D0](../research/functions/004971D0.md)|accepted/merged after b47 approval; original SDK rejected3/3; owned checkout removed; count33; [state](#072-finite-seam-mining-rounding)|
|072|pilot|Q941; [004BCA40](../research/functions/004BCA40.md)|candidate|
|073|—|Q1824; [004E0470](../research/functions/004E0470.md)|accepted/merged after b47 approval; SDK accepted; harness repair reviewed; owned checkout removed; count34; [state](#073-lair-first-slab-ranking)|
|074|—|Q1885; RatRules slab-selection subset|accepted/merged after b47 approval; owned checkout removed; count35; room-list remainder open; [state](#074-rat-slab-chain-selection)|
|075|—|Q1950; [004EDFC0](../research/functions/004EDFC0.md)|rejected bounded investigation; no production change; owned checkout removed; count35; [state](#075-graveyard-investigation)|
|076|—|Q1501; [004F5240](../research/functions/004F5240.md)|rejected mixed baseline; no production change; owned checkout removed; count35; [state](#076-crate-completion-effects)|
|077|671|Q1532/Q1531; [004B0620](../research/functions/004B0620.md)|accepted/merged after b47 approval; owned checkout removed; count37; [state](#077-held-creatures-and-corpses-in-area-counts)|
|078|672|Q1814; [004A55F0](../research/functions/004A55F0.md)|accepted/merged after b47 approval; owned checkout removed; count38; [state](#078-held-creature-door-opening)|
|079|673|Q1651/Q1652; Temple sacrifice only|accepted/merged after b47 approval; owned checkout removed; count40; [state](#079-temple-sacrifice-cleanup)|
|080|—|Q1480/Q1852/Q1959; payday/Combat Pit/lava|rejected3/3 tests-only; owned checkout removed; fixer owns all three; count40; [state](#080-payday-pit-and-lava-baseline)|
|081|—|Q1573; [00462D00](../research/functions/00462D00.md)|rejected3/3; fixer owns rule; owned checkout removed; count40; [state](#081-guard-patrol-counter)|
|082|—|Q1574; [00463190](../research/functions/00463190.md)|rejected stalled; partial tests unvalidated; fixer owns rule; owned checkout removed; count40; [state](#082-guard-post-selection)|
|083|676|Q1826; [00460FE0](../research/functions/00460FE0.md)|accepted/merged after b47 approval; owned checkout removed; count41; [state](#083-victory-without-a-body)|
|084|678|Q1708; [00519F90](../research/functions/00519F90.md)|accepted/merged after b47 approval; owned checkout removed; count42; [state](#084-hero-party-arrival-health)|
|085|680|Q1712; [004A4980](../research/functions/004A4980.md)|merged `8d9bf3d8d`; count43; owned cleanup complete; [state](#085-receive-imps-landing); prior Q1201 remains unselected|
|086|--|Q1940 rescue start|rejected stalled; fixer merged 682; [state](#086-rescue-start)|
|087|--|Q1522 held gold|rejected tests-only; fixer merged 682; [state](#087-held-gold)|
|088|683|Q1885; [004BA0D0](../research/functions/004BA0D0.md)|merged `c4f9db5c6`; count44; owned cleanup complete; [state](#088-rat-prison-build-chain-choice); prior Q1923 remains unselected|
|089|--|Q1340; [00466DF0](../research/functions/00466DF0.md)|selected; late-full-Workshop regression and caller-only capacity precheck; prior Q1304 remains unselected|
|090|slice-03|Q455; [00453AC0](../research/functions/00453AC0.md)|candidate|
|091|slice-18|Q1308; [0048F410](../research/functions/0048F410.md)|candidate|
|092|slice-23|Q1307; [004A13F0](../research/functions/004A13F0.md)|candidate|
|093|slice-24|Q1917; [004D7100](../research/functions/004D7100.md)|candidate|
|094|slice-25|Q2003; [004FDC50](../research/functions/004FDC50.md)|candidate|
|095|slice-24|Q1679; [004647D0](../research/functions/004647D0.md)|candidate|
|096|slice-22|Q1534; [00512D20](../research/functions/00512D20.md)|candidate|
|097|slice-22|Q1911; [00481610](../research/functions/00481610.md)|candidate|
|098|slice-25|Q1769; [004FF260](../research/functions/004FF260.md)|candidate|
|099|slice-17|Q1577; [00468910](../research/functions/00468910.md)|candidate|
|100|slice-11|Q1350; [004C09F0](../research/functions/004C09F0.md)|candidate|
