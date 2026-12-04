# HADAL — Playable Release Audit

**Updated:** 2026-12-05 (second pass, release execution) · **Live:** client 0.9.12 (sideload), server on Doku, catalog v60 · **This build:** 0.9.13, Unity 6000.0.85f2, target API 36

Every status below was checked against code, automated tests and, where marked, a running client. Documentation and passing unit tests alone never count as "verified".

## Evidence

| Evidence | What ran | Result |
|---|---|---|
| Server tests | `dotnet test server/Hadal.Game.Tests` (xUnit; Postgres store tests on the CT) | **503 / 503** |
| Client tests | Unity **6000.0.85f2** EditMode, headless on Doku | **256 / 256** |
| Runtime, new account | Linux development player on DL380 CT 160 against the test gateway (copy of production data), driven by `server/playtest/pt.sh` | Guide steps 1–14 played; restart persistence; map taps; bag bar |
| Runtime, second account | Second client account on the same box, separate connection | Joined the same alliance, saw the first account's chat message |
| Runtime, PvE | Existing account: sonar descent and chapter 1 | Fights, elite, vent, sinking with half cargo, progress saved |
| Release artifact | `artifacts/build/hadal-play.aab` on Doku, manifest converted with `aapt2` (build-tools 36) | `com.cicibyte.hadal`, 0.9.13 / 1000913, target 36, min 26, arm64-v8a, IL2CPP, signed with the upload key, no debuggable flag, no install-packages permission |
| Physical device | — | **Not performed** (no phone connected). See `ANDROID_DEVICE_TEST_PLAN.md`. |

Statuses: **IMPLEMENTED_AND_VERIFIED** (code, tests, seen at runtime) · **IMPLEMENTED_BUT_UNVERIFIED** (code and tests, not seen at runtime) · **PARTIALLY_IMPLEMENTED** · **UI_ONLY** · **MISSING** · **BLOCKED**

## 1. Player journey

| # | Step | Status | Notes |
|---|---|---|---|
| 1 | Account creation and login | IMPLEMENTED_AND_VERIFIED | Guest account on first launch, JWT + refresh rotation (tests). |
| 2 | Tutorial and onboarding | IMPLEMENTED_AND_VERIFIED (1–14), IMPLEMENTED_BUT_UNVERIFIED (15) | **Step 6 was blocked** for every new player (ring unlock did not refresh quest state; Go then opened the ring-3 window that needs reactor 4). Fixed and re-played. Step 15 (give or receive a help) needs a long timer on a mate's base; covered by `Receiving_a_help_also_completes_the_help_step`. Guide progress survived a full client restart. |
| 3 | Main base | IMPLEMENTED_AND_VERIFIED | Visual: plain seabed tiles; not a defect, art polish later (needs an artist, not code). |
| 4 | Construction and upgrades | IMPLEMENTED_AND_VERIFIED | Build, upgrade, timers, free finish under 5 min, claim. |
| 5 | Resource production and consumption | IMPLEMENTED_AND_VERIFIED | Wallet and storage caps; overflow rewards arrive as capsules in the bag. |
| 6 | Research | IMPLEMENTED_BUT_UNVERIFIED | Tests pass; not opened at runtime. |
| 7 | Heroes and troops | IMPLEMENTED_AND_VERIFIED | Hero recruit (step 3), troops granted at reactor 4, team sent to a creature and won. Training and healing: tests only. |
| 8 | World map | IMPLEMENTED_AND_VERIFIED | **3D objects were not tappable** (labels only). Fixed: tapping the base model and a resource-node rock opened their menus at runtime. Creature edge badge centres the creature. |
| 9 | Basic PvE | IMPLEMENTED_AND_VERIFIED | First creature fight with battle report; gathering march; sonar descent and chapter 1. |
| 10 | Player interaction and alliances | IMPLEMENTED_AND_VERIFIED (join, chat) | Two accounts in one alliance, chat seen across connections. **Security defect found and fixed:** a diver joining an alliance whose leader and officers were away became its leader immediately. |
| 11 | Persistent progression | IMPLEMENTED_AND_VERIFIED | Restart test; DB rows checked directly. |
| 12 | Reconnection and recovery | IMPLEMENTED_AND_VERIFIED | Client retried until the test server came back; interrupted dive resumes (new test). |

## 2. System inventory

| System | Status | Notes |
|---|---|---|
| Server-authoritative commands, protobuf protocol | IMPLEMENTED_AND_VERIFIED | |
| Command idempotency (ledger of 64 ids per player) | IMPLEMENTED_AND_VERIFIED | Dive repeat test added. |
| Timers and offline progression | IMPLEMENTED_BUT_UNVERIFIED at runtime | `TimerSafetyTests` (offline completion by server clock, clock jumps). Not watched with a closed client in this pass. |
| Economy consistency (double spend, concurrency, overflow) | IMPLEMENTED_BUT_UNVERIFIED at scale | `EconomySafetyTests` incl. eight-thread spending; no multi-client load test. |
| Sonar dive (docs/43) | IMPLEMENTED_AND_VERIFIED | Malformed command crash fixed (negative node id); vent chains removed; resume test. |
| PvP, rallies, fairness | IMPLEMENTED_BUT_UNVERIFIED | Tests only this pass. |
| Alliance territory, buildings, events | IMPLEMENTED_BUT_UNVERIFIED | Tests only this pass. |
| Mail, VIP, notifications | IMPLEMENTED_BUT_UNVERIFIED | |
| Account deletion | IMPLEMENTED_BUT_UNVERIFIED at runtime | In-app flow and web page (`delete-account.html`, in-app steps + e-mail route within 30 days); tests cover the confirmation word, removal of every sign-in path, refusal of an old token, leaving map and alliance. Not run on a test account in this pass. |
| Hadalite shop | UI_ONLY | Says purchases open soon; no Play Billing. |
| Arena, pressure layers, submarine fleet | MISSING | Not needed for internal testing. |
| Load testing | MISSING | |
| Crash reporting | PARTIALLY_IMPLEMENTED | Managed errors → Overseer; native crashes/ANRs via Play vitals after upload. |
| Redis | Unused | Container runs; no code uses it. |

## 3. Defects found and fixed in this pass

| Defect | Severity | Fix | Test |
|---|---|---|---|
| Guide step 6 stuck for every new player | Critical (onboarding blocker) | Ring unlock marks quests changed | Guide walk asserts the client sees 2/2 |
| New member inherits an abandoned alliance on joining | High (alliance hijack) | Heir must have been a member ≥ 7 days | `A_diver_who_just_joined_cannot_inherit_an_abandoned_alliance` |
| HUD chat line threw `FormatException` every frame on multi-argument system notices | High (HUD stopped refreshing chat) | HUD splits arguments like the chat page; `Loc.F` no longer throws | Runtime (log clean after fix to be confirmed on the next playtest) |
| Dive command with a negative node id threw on the server | Medium (malformed input) | `SonarChart.Node` rejects negative ids | `Malformed_dive_commands_are_refused_without_harm` |
| Vents on consecutive rows | Balance | Second vent becomes a wreck / encounter | Chart test over 3,300 charts |
| 3D map objects not tappable | High (core UX) | Tap picks the nearest object and runs its label's action | `WorldMapTapTests` + runtime |
| Bag bar chips overflow on 9:20 | Medium | Chip width shares the space | `BarChipsTests` + runtime |
| Dive screen ignored the safe area | Medium | `SafeArea` | Not runtime-checked on a notch |
| Dive end card said "Earned" while rewards went to the bag as capsules | Low (confusing) | "Earned (in your bag)" in 18 languages | — |
| Playtest builds leaked desktop player settings into Android builds | High (release config) | Settings restored after playtest builds | Checked on Doku |
| Unity 6000.0.32 could not target API 36 | Blocker | 6000.0.85f2 + explicit target 36 | AAB manifest |

## 4. Multiplayer and server reliability

Single authoritative game server + Postgres, unchanged. No Redis, no distributed game server: nothing measured requires them. The unused Redis container should be removed (separate, reversible infra change; not done here).
