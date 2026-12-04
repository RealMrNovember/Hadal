# HADAL — Release Blockers

**Date:** 2026-12-05 · Source: `PLAYABLE_RELEASE_AUDIT.md`

Only items that stop a Google Play **internal or closed test** are blockers. Everything else is in `IMPLEMENTATION_PLAN.md`.

| # | Blocker | Why it blocks | Fix | Owner | Status |
|---|---|---|---|---|---|
| B1 | **Target API 36** | Play requires API 36 for new apps and updates since 31 Aug 2026; our builds target 35. | Upgrade Unity 6000.0.32f1 → the latest 6000.0 LTS patch (≥ 6000.0.46f1, which supports API 36) in the Doku build image, set `targetSdkVersion = 36` explicitly in `HadalBuild.Build`, rebuild, run EditMode + PlayMode, play on a phone. | Dev | Open |
| B2 | **Play Console app record** | Nothing can be uploaded without the app created under the company developer account. | Create the app `com.cicibyte.hadal`, enrol in Play App Signing with the existing upload key. | Producer (needs account sign-in) | Open |
| B3 | **Data Safety, content rating, target audience** | Required before any track can roll out. | Fill the forms using `GOOGLE_PLAY_CHECKLIST.md` §3 (data we collect is listed there). | Producer, Dev prepares answers | Open |
| B4 | **Store listing screenshots** | A listing needs at least 2 phone screenshots. | Capture from the DL380 playtest box or a phone, frame with `tools/store/make_store_graphics.py`. | Dev | Open (deferred by producer) |
| B5 | **Verified AAB on a real device** | `hadal-play.aab` was built on 2026-12-04 but never installed. | After B1: build AAB, `bundletool build-apks --connected-device`, install on a phone, play the first 15 minutes, check the merged manifest has no `REQUEST_INSTALL_PACKAGES`. Do not upload the 2026-12-04 AAB: it may have been built after a playtest build that left `runInBackground` on (fixed in `ebcdccc`; Doku's ProjectSettings reset on 2026-12-05). | Dev | Open |

## Not blockers, but must be decided before a public (production) launch

| # | Item | Note |
|---|---|---|
| L1 | Play Billing | Shop is honest ("opens soon"), so tests can run without it. Revenue needs Play Billing + server receipt validation. |
| L2 | Load test | No multi-client load test exists; needed before opening to many players. |
| L3 | Retention analytics | D1/D7 retention not measured yet. |
| L4 | Redis | Running but unused; remove from compose to cut a moving part. |
