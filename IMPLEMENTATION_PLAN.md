# HADAL — Implementation Plan to the First Playable Play Release

**Date:** 2026-12-05 · Inputs: `PLAYABLE_RELEASE_AUDIT.md`, `RELEASE_BLOCKERS.md`, `GOOGLE_PLAY_CHECKLIST.md`

## Status after the release execution pass (2026-12-05)

| Item | Status |
|---|---|
| Sonar dive shipped and hardened (bounds, vents, resume, repeat) | Done, tested |
| Map 3D taps, bag bar overflow, dive safe area | Done, tested (safe area not seen on a notch) |
| Guide 1–15 runtime pass | 1–14 played; step 6 blocker fixed; 15 by test |
| One-tap upgrade in the guide | Open (two confirmations remain; not a blocker) |
| Unity upgrade, target API 36, verified AAB | Done (6000.0.85f2) |
| Alliance hijack, HUD chat exception | Found in playtest, fixed, tested |
| Store screenshots, Play Console setup | Open (owner) |
| Load test, Redis removal, restore drill, rate limits, retention | Open (Milestone 3) |
| Internal track upload, tester page, device pass | Open (owner upload; device plan written) |

Principle: finish and verify what exists. No new buildings, heroes or events until the core loop is stable. Production data is never reset.

## Milestone 1 — Core loop polish (0.9.13, sideload + test server)

| Task | Why | Done when |
|---|---|---|
| Ship the sonar dive (docs/43) | The Depth Map was locked rows with no gameplay; it is now a real PvE run. | Committed; deployed to the test box; played end to end (done in this audit); balance pass below. |
| Dive balance pass | Vent chains fully repair the hull; cargo and boss values are first guesses. | No two vents in a row; median run in chapter 1 at recommended power ends with 20–50 hull left. Tests cover it. |
| Map objects tappable | Only the label plates respond today. | Tapping a node, creature or base model opens its menu (PlayMode test + playtest). |
| Bag header overflow | Chips spill over on narrow screens. | Fits at 540 px wide in all 18 languages. |
| Tutorial steps 4–15 runtime pass | Only steps 1–3 were played this cycle. | A fresh account reaches step 15 on the playtest box without help; findings fixed. |
| One-tap upgrade in the guide | Upgrades need two confirmations. | Guide "Go" lands on the upgrade panel. |

## Milestone 2 — Play readiness (blockers B1–B5)

| Task | Done when |
|---|---|
| Unity upgrade to the latest 6000.0 LTS patch (≥ 6000.0.46f1) on Doku | EditMode and PlayMode green; Linux playtest and Android builds succeed. |
| Target API 36 explicitly | AAB manifest shows `targetSdkVersion 36`. |
| AAB verified on a device | Installed via bundletool on a phone; first 15 minutes played; no `REQUEST_INSTALL_PACKAGES` in the merged manifest. |
| Store screenshots | 6–8 framed phone screenshots in EN and TR. |
| Play Console setup (producer) | App created, Play App Signing, Data Safety, content rating, target audience, internal test track. |

## Milestone 3 — Reliability before more players

| Task | Done when |
|---|---|
| Load test | A scripted client (shared protocol, headless) drives N concurrent players through login, build, gather and dive against the test box; report of p95 command latency and server CPU/memory at 100 / 500 / 1,000 players. |
| Remove Redis | Container and volume gone from `docker-compose.hadal.yml`; deploy and restore drill still pass. |
| Restore drill re-run | `server/tests/run-restore-drill.sh` passes on the current schema. |
| Public API rate limits review | Auth, chat and mail endpoints have limits; tests prove a flood is refused. |
| Retention dashboard | D1/D7 on the Overseer from login events. |

## Milestone 4 — Testing release

| Task | Done when |
|---|---|
| Internal testing track | AAB 0.9.13+ on the internal track; testers installed it from Play. |
| Closed testing track | 20+ testers for 14 days (Play's requirement for new personal accounts does not apply to company accounts, but we still run it). |
| Tester onboarding | One page: join link, what to try, how to report. |
| Known issues list | Kept in the tester page, generated from this audit. |
| Feedback workflow | In-game bug report (mail to the Overseer inbox, with client log id) + the client error page. |
| Monitoring | Overseer: client errors, onboarding funnel, economy flow; server health checks on Doku. |
| Release and rollback | Existing: `deploy.sh` with automatic rollback, DB backup before deploy, catalog rollback, maintenance mode. Add: Play staged rollout and halt procedure. |

## Later (after a stable closed test)

Play Billing with server receipt validation · arena/duel · pressure layers and submarine fleet · seasons.
