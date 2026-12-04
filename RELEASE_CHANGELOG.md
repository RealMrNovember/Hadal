# HADAL — Release Changelog

## 0.9.13 (first Google Play internal test build) — 2026-12-05

### Build and platform
- **Unity 6000.0.32f1 → 6000.0.85f2**, the last public Unity 6.0 LTS patch. 6000.0.86f1 and later are Extended LTS builds that refuse to start without an Industry/Enterprise licence (tried: the editor exits immediately). Packages unchanged (URP 17.0.3, Input System 1.11.2, Addressables 2.3.16, Mobile Notifications 2.4.3).
- **Target API 36** (Android 16) set explicitly in `HadalBuild.Build`; "highest installed" would now pick the image's android-37.0 preview. Min API 26, IL2CPP, arm64-v8a only.
- `server/unity/play/Dockerfile` installs android-36 only when the editor image lacks it and finds `sdkmanager` under any cmdline-tools version.
- Desktop playtest builds put back the shared player settings they change (run in background, windowed 540×1200, Mono), so an Android build never inherits them.

### Gameplay
- **Sonar route dive** (docs/43) replaces the locked Depth Map stage list (shipped to the test box in `ebcdccc`).
- **Guide step 6 ("open ring 2") no longer gets stuck.** Opening a ring did not refresh the quest state, so the guide stayed on "Go" at 1/2 and Go opened the ring-3 window (needs reactor 4). Server now marks quests changed on a ring unlock; regression assertion in the guide walk test.
- **Tap the 3D objects on the world map.** Bases, resource nodes and creatures open their menus when the model is tapped, not only the label plate. Pans and pinches are not taps.
- **Page bar chips fit narrow phones.** The bag's three chips and overview button overflowed the bar on 9:20 screens; chip width now shares the available space (84–150 units).
- **Sonar dive screen respects the safe area** (notches, gesture bar).

### Balance (documented changes)
- **No vents on two consecutive rows of a sonar chart.** Before: a vent could link to another vent, repairing the hull twice for free (seen in the 2026-12-05 playtest). The second vent becomes a wreck in campaign chapters, an encounter in the descent. Impact: fewer free repairs on some routes; every chapter still guarantees one vent in the lower half before the boss. The sonar dive is not live yet, so no player run is affected.

### Security
- **Alliance leadership could be taken by joining.** When a leader had been away 14 days and no officer was active, the seat passed to the most powerful active member of any rank, including a diver who had joined minutes earlier (reproduced on the test box). An heir must now have been a member for at least 7 days (`HeirMinMemberDays`). Impact on live alliances: an abandoned alliance whose only active members joined less than a week ago keeps its absent leader until someone qualifies.

### Client fixes found in the playtest
- The HUD's chat line threw a `FormatException` every frame on system notices with several fields (leader change); it now formats them like the chat page, and `Loc.F` never throws on a short argument list.
- Dive end card: "Earned (in your bag)" in 18 languages: rewards over the storage cap arrive as resource capsules in the bag, which looked like lost rewards.

### Robustness
- **A negative node id in a dive command crashed the command** (`SonarChart.Node(-1)` indexed row 0 at −1). Now rejected as `NotLinked` / `NotAhead`.
- New tests: malformed dive commands (negative, huge and unknown chapters, unknown actions, negative and out-of-range nodes), a repeated dive command runs once, an interrupted dive resumes after reconnecting with the same chapter, seed, node, hull, pings and step, no vent chains across 3,300 generated charts.

### Test results
- Server (xUnit): **503 / 503**
- Unity EditMode (6000.0.85f2): **256 / 256**
- Runtime (Linux development player on DL380 CT 160, test gateway): guide steps 1–14 on a brand-new account, restart persistence, world map model taps (base, resource node), first creature fight and gathering, alliance join and chat seen by a second account, sonar descent and chapter 1 (fights, elite, vent, sinking).
- Release AAB verified with aapt2: `com.cicibyte.hadal` 0.9.13 (1000913), target 36, min 26, arm64-v8a, upload signature, no debuggable flag or install permission.
- Not performed: physical device test.

### Not in this build
- Play Billing (shop says purchases open soon), load test tooling, retention dashboard.
