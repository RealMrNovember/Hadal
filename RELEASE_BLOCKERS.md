# HADAL — Release Blockers

**Updated:** 2026-12-05 (after the release execution pass) · Source: `PLAYABLE_RELEASE_AUDIT.md`

Only items that stop a Google Play **internal test** are blockers.

## Resolved in this pass

| # | Blocker | Resolution |
|---|---|---|
| B1 | Target API 36 | Unity 6000.0.32f1 → **6000.0.85f2** (last public 6.0 LTS patch; 6000.0.86f1+ are Extended LTS and need an Industry/Enterprise licence). `targetSdkVersion = 36` set explicitly. Verified in the AAB manifest. |
| B5 | Verified release AAB | `artifacts/build/hadal-play.aab` on Doku, built 2026-12-05 01:47, sha256 `2d206e0c…a7a6a75`: `com.cicibyte.hadal`, 0.9.13 / 1000913, target 36, min 26, arm64-v8a, IL2CPP, upload-key signature, no debuggable flag, no `REQUEST_INSTALL_PACKAGES`, no APK provider. The 2026-12-04 AAB was deleted and rebuilt. |
| G1 | Guide step 6 stuck for every new player | Fixed (server). |
| G2 | Alliance hijack by joining | Fixed (server, 7-day membership before inheriting). |

## Open — owner action

| # | Blocker | What is needed | Who |
|---|---|---|---|
| B2 | Play Console app record | Create `com.cicibyte.hadal` under the company developer account; enrol in Play App Signing using the existing upload key (the AAB is already signed with it). | Owner (sign-in) |
| B3 | Data Safety, content rating, target audience, ads | Fill the forms. Draft answers in `GOOGLE_PLAY_CHECKLIST.md` §3; the owner must confirm each one, nothing was submitted. | Owner |
| B4 | Store screenshots | At least 2 phone screenshots (8 recommended). Capture from the DL380 box or a phone, frame with `tools/store/make_store_graphics.py`. | Dev (deferred by owner) |
| B6 | Server for testers | Internal testers need a server running 0.9.13's server code (sonar dive command 82, fixes). Deploying to production needs the owner's go-ahead (DB backup first). | Owner approval, then Dev |

## Not blockers for internal testing, needed before production

| # | Item |
|---|---|
| L1 | Physical device test pass (`ANDROID_DEVICE_TEST_PLAN.md`) — not performed, no device was connected. |
| L2 | Play Billing with server receipt validation. |
| L3 | Load test (no tooling yet). |
| L4 | Retention dashboard (D1/D7). |
| L5 | Remove the unused Redis container. |
| L6 | Guide step 15 at runtime with two simultaneous clients. |
