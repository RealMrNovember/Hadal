# HADAL — Google Play Checklist

**Date:** 2026-12-05 · App id `com.cicibyte.hadal` · Status: ✅ done and checked · 🟡 partly · ⬜ open

## 1. Build

| Item | Status | Notes |
|---|---|---|
| Unity version supports API 36 | ⬜ | 6000.0.32f1 → ≥ 6000.0.46f1 (blocker B1). |
| `targetSdkVersion` 36 | ⬜ | Currently "highest installed" = 35. Set explicitly in `HadalBuild.Build`. |
| `minSdkVersion` 26 | ✅ | Read from the 0.9.12 manifest. |
| 64-bit (arm64-v8a, IL2CPP) | ✅ | Only `lib/arm64-v8a` in the APK. |
| Android App Bundle | 🟡 | `unity.sh play` → `artifacts/build/hadal-play.aab` (built 2026-12-04, not installed yet). |
| Upload key outside git | ✅ | `/opt/hadal-build/.secrets/play` on Doku; passwords come from env, cleared after the build. |
| Play App Signing enrolment | ⬜ | In Play Console when the app is created. |
| versionCode / versionName | ✅ | `HADAL_VERSION=0.9.13` → code 1,000,913; codes only grow. |
| No self-update in the Play build | ✅ | `HADAL_PLAY_STORE` define; `HadalAndroidManifest` strips `REQUEST_INSTALL_PACKAGES` and `ApkProvider`. Re-check on the merged AAB manifest. |
| Permissions justified | 🟡 | `INTERNET`, `POST_NOTIFICATIONS` (asked at runtime), `VIBRATE`. Nothing sensitive. |
| Release build without development console | ✅ | Development flag only on playtest builds. |

## 2. Store listing

| Item | Status | Notes |
|---|---|---|
| Title, short and full description (EN, TR) | ✅ | `docs/store/google-play/listing.md`, lengths checked by `tools/store/check_listing.py`. |
| App icon 512×512 | ✅ | `docs/store/google-play/graphics/icon-512.png` |
| Feature graphic 1024×500 | ✅ | `docs/store/google-play/graphics/feature-graphic.png` |
| Phone screenshots (≥ 2, ideally 6–8) | ⬜ | Blocker B4. |
| Category: Games → Strategy | ⬜ | Set in Console. |
| Contact email and website | ⬜ | Company address; site `hadal.cicibyte.com`. |

## 3. Policy and declarations

| Item | Status | Notes |
|---|---|---|
| Privacy policy URL | ✅ | https://hadal.cicibyte.com/privacy.html (200) |
| Account deletion: in app | ✅ | Settings → delete account (`d081b10`). |
| Account deletion: web URL | ✅ | https://hadal.cicibyte.com/delete-account.html (200) |
| Data Safety form | ⬜ | Data the game handles: device-generated account id, optional Google account link (email/id), in-game name, chat messages, gameplay data, client error logs (device model, OS, app version). Encrypted in transit (HTTPS/WSS). Users can request deletion. No data sold, no ads SDK. |
| Content rating (IARC) | ⬜ | Fantasy combat, user chat (moderated name filter, report via mail). |
| Target audience | ⬜ | 13+ suggested (chat, PvP). |
| Ads declaration | ⬜ | No ads. |
| In-app purchases | ⬜ | None until Play Billing ships; the shop says purchases open soon. |
| Government / financial / health features | n/a | None. |

## 4. Quality

| Item | Status | Notes |
|---|---|---|
| Crash reporting | 🟡 | Managed exceptions → Overseer "Client errors". Native crashes/ANRs via Play Console vitals after the first track. |
| Analytics | 🟡 | Onboarding funnel, economy flow. No retention dashboard. |
| Device compatibility | 🟡 | Tested on the producer's phones and the Linux playtest box. Use Play pre-launch report on the internal track. |
| Offline / reconnect | ✅ | Retry on launch, resume after background (`AppResumeTests`). |
| Languages | ✅ | 18 UI languages; listing in EN and TR. |
