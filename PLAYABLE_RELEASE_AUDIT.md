# HADAL — Playable Release Audit

**Date:** 2026-12-05 · **Live:** client 0.9.12 (sideload APK), server `main` on Doku, catalog v60 · **Audited tree:** `d5dd371` + the uncommitted sonar dive work (docs/43)

This audit checks every claim against code, automated tests and a real running client. The roadmap (`ROADMAP.md`) was last updated on 2026-11-06 and is no longer used as evidence.

## How this was verified

| Evidence | What ran | Result |
|---|---|---|
| Server tests | `dotnet test server/Hadal.Game.Tests` (xUnit, includes Postgres store tests on the CT) | **499 / 499** |
| Client tests | Unity 6000.0.32f1 EditMode, headless on Doku (`server/unity/unity.sh test`) | **247 / 247** |
| Runtime: existing account | Linux development player on DL380 CT 160 (Xvfb, software GL), test gateway with a copy of production data, driven with `server/playtest/pt.sh` | see journey table |
| Runtime: new account | Same box, `pt start fresh1 1` (a brand-new guest account), then the game killed and restarted | see journey table |
| Build artefacts | `hadal-0.9.12.apk` manifest read directly; `hadal-play.aab` present on Doku (2026-12-04) | minSdk 26, **targetSdk 35**, arm64-v8a only, versionCode 1000912 |
| Live endpoints | `hadal-api.cicibyte.com/manifest/version.json`, `hadal.cicibyte.com/privacy.html`, `/delete-account.html` | all 200 |

Status words used below:

- **Verified:** code, passing automated tests, and seen working in the running client during this audit.
- **Implemented:** code and passing tests, but not exercised at runtime in this audit.
- **Incomplete:** partly built, or works but has a known gap that matters for release.
- **Missing:** not built.
- **Blocked:** cannot ship until an outside dependency is resolved.

## 1. The player journey (Phase 2 list)

| # | Step | Status | Evidence and notes |
|---|---|---|---|
| 1 | Account creation and login | **Verified** | Fresh guest account created on first launch; JWT + rotating refresh token (`AccountApiTests`, `PostgresAccountStoreTests`). Transfer code and Google link exist. Account deletion in game (`d081b10`). |
| 2 | Tutorial and onboarding | **Verified** (steps 1–3) | 15-step server-side guide (`OnboardingTests`, funnel in `hadal.onboarding_events`). Step 1 (reactor upgrade), step 2 (oxygen plant), step 3 (recruit hero) played on a new account. Steps 4–15 covered by tests only. Friction: upgrades need two confirmations (info panel → upgrade panel). |
| 3 | Main underwater base | **Verified** | Circular base, rings, buildings rendered and tappable. Visual: the base floor reads as a flat grey plane. |
| 4 | Construction and upgrades | **Verified** | Build, upgrade, server-clock timers, free finish, claim. Timer safety: `TimerSafetyTests`. |
| 5 | Resource production and consumption | **Verified** | Wallet moves with production and costs; survival loop (oxygen/energy) tested (`SurvivalTests`). Storage caps and capsules covered by `EconomySafetyTests`. |
| 6 | Research | **Implemented** | Research Centre trees, alliance research; tests pass. Not opened at runtime in this audit. |
| 7 | Heroes and troops | **Verified** (heroes) / **Implemented** (troops) | Hero list, card, recruit from shards seen. Troop training, Med Bay, squads covered by tests only. |
| 8 | World map | **Verified** | Shared map, own base with beginner shield, resource nodes, creatures. Known UX issue: 3D map objects only respond to their label plates, not the model. |
| 9 | Basic PvE | **Verified** | Sonar dive (docs/43), new in this cycle: descent (chapter 0) and chapter 1 played end to end — routes, pings, wrecks, encounters, vents, battles with round playback, elite, sinking with half cargo paid, progress saved (5/10), oxygen charged, daily reward counter. Map creatures and gathering covered by tests. |
| 10 | Player interaction and alliances | **Implemented** | Chat seen live (world channel). Alliance create/join/ranks/help/gifts/research/territory/events all have tests; not exercised by a second account in this audit. |
| 11 | Persistent server-side progression | **Verified** | Killed and restarted the client: reactor level, new building, guide step and wallet all came back. Postgres stores tested; restore drill exists (`RestoreDrillTests`, `server/tests/run-restore-drill.sh`). |
| 12 | Reconnection and recovery | **Verified** | Test server was down when the client launched; client showed "Connection lost, retrying…" and connected by itself when the server came back. Long background trip → fresh snapshot (`AppResumeTests`). |

## 2. System inventory

### Implemented and working

- Server-authoritative core: command → validate → delta; protobuf protocol in `HADAL.Shared` (schema v3).
- Command ledger: the same `CommandId` runs once and replays its first answer (`EconomySafetyTests`, `NetworkResilienceTests`).
- Accounts: guest, JWT, refresh rotation, transfer code, name rules, in-game deletion.
- Base: build, upgrade, move, remove, rings, timers, boosts, overdrive, survival loop, emergencies.
- Heroes: rarity, shards, stars, levels, command crew slots by reactor level.
- Troops: four types × ten tiers, training, Med Bay, squads, battle resolver v2 with seeds and reports.
- World: shared map, gathering, creatures, event bosses, teleports, PvP with fairness rules (docs/33).
- Alliances: full screen set (docs/31), territory and buildings (docs/32), help, gifts, shop, research, rankings.
- Events: engine, weekly calendar, Alliance Duel, Mobilisation, Trench Conquest, Bait Trap, Abyss Siege, mail rewards.
- Mail, chat, VIP, notifications, 18 languages.
- Operations: Overseer admin (TOTP, roles, audit log), catalog publish/rollback, maintenance mode, economy flow page, onboarding funnel, client error log page, one-command deploy with automatic rollback.

### Partially implemented

| System | Gap |
|---|---|
| Sonar dive (new) | Works end to end; balance is first-pass (two vents in a row can fully repair; boss and cargo values untuned). Uncommitted until this audit's commit. |
| Tutorial | Steps 4–15 not runtime-checked this cycle; step rewards not yet tuned from funnel data. |
| Crash reporting | Managed errors/exceptions reach the server (`ClientLogger` → `client-log` → Overseer). Native crashes and ANRs only through Play Console vitals once on Play. |
| Analytics | Onboarding funnel and economy flow exist; no retention (D1/D7) dashboard. |
| Store screenshots | Framing tool and captions exist (`tools/store`); raw captures not taken yet (deferred by the producer). |

### UI-only or placeholder

| System | State |
|---|---|
| Hadalite shop | Packs are shown, button says "Purchases open very soon". No Play Billing, no receipt validation. Not a fake purchase, so not a policy problem, but no revenue path. |
| Arena / duel (roadmap 8) | Not built. |
| Pressure layers and submarine fleet (docs/07, 08) | Not built beyond the sonar dive. |

### Disconnected or unused

| Item | Finding |
|---|---|
| Redis | `hadal-redis` runs in `server/docker-compose.hadal.yml`, but no server code references Redis. It is dead infrastructure. |
| Old `DiveStageCommand` | Kept only so 0.9.12 clients still work; the new client uses `DiveCommand`. Remove after 0.9.13 is the minimum version. |

### Known gameplay and UX issues (from runtime)

1. Map 3D objects are not tappable; only their labels are.
2. Bag (inventory) header chips overflow on narrow screens.
3. The base floor looks like a bland grey plane.
4. Sonar dive: vent chains are too generous; the result line of a choice is brief (a toast now repeats it).
5. Development console overlays the bottom bar in development builds only (FMOD has no audio device on the test box). Not present in release builds.

## 3. Android build and Play blockers (summary)

| Item | State |
|---|---|
| Target API 36 | **Blocked.** The 0.9.12 APK targets API 35. Google Play has required API 36 for new apps and updates since 31 August 2026, and Unity 6000.0.32f1 only supports API 36 from 6000.0.46f1. Needs a Unity patch upgrade. |
| AAB | Build path exists and produced `hadal-play.aab` on 2026-12-04 (`unity.sh play`, upload key outside git, OTA updater and `REQUEST_INSTALL_PACKAGES` stripped). Not yet uploaded to a Play track. |
| Signing and versioning | Upload key exists; versionCode = 1,000,000 + major·10000 + minor·100 + patch. Play App Signing enrolment happens in Play Console. |
| Permissions | 0.9.12 sideload APK declares `INTERNET`, `POST_NOTIFICATIONS`, `VIBRATE`, `REQUEST_INSTALL_PACKAGES`. The Play build strips `REQUEST_INSTALL_PACKAGES` and the APK provider (`HadalAndroidManifest`); confirm on the AAB's merged manifest before upload. |
| 64-bit | IL2CPP, arm64-v8a. |
| Privacy policy and deletion | Live pages; in-game deletion. Data Safety form still to be filled in Play Console. |

Full list: `GOOGLE_PLAY_CHECKLIST.md`. Ordered blockers: `RELEASE_BLOCKERS.md`. Work plan: `IMPLEMENTATION_PLAN.md`.

## 4. Multiplayer and server reliability (Phase 3)

| Check | Status | Evidence |
|---|---|---|
| Server-authoritative state | Verified | All economy, combat, time and randomness on the server; the client only renders deltas. |
| Idempotent commands | Verified (tests) | Command ledger saved with the player; replay returns the first answer. |
| Persistent timers | Verified (tests) | Offline completion by server clock; clock jumps cannot pay twice. |
| Resource transaction consistency | Verified (tests) | Negative balance, double reward, eight-thread concurrent spending, overflow. |
| Reconnection | Verified (runtime + tests) | See journey step 12. |
| Database recovery | Implemented | Restore drill run on 2026-10-29; backup before every live deploy. Not re-run this cycle. |
| Concurrent players | Incomplete | Concurrency covered at unit level; no multi-client load test exists. |
| Load testing | **Missing** | No load test tooling in the repo. |
| Security and exploit prevention | Implemented | Server validation, name filter, PvP fairness, admin TOTP and audit log. No external review or rate-limit audit on the public API yet. |
| Architecture | Fine as is | Single authoritative game server + Postgres. No distributed game server or Redis is needed at the current scale; Redis should be removed rather than adopted. |
