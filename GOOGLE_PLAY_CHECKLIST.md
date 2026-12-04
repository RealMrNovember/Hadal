# HADAL — Google Play Checklist

**Updated:** 2026-12-05 (release execution) · App id `com.cicibyte.hadal` · Status: ✅ done and checked · 🟡 partly · ⬜ open

## 1. Build

| Item | Status | Notes |
|---|---|---|
| Unity version supports API 36 | ✅ | 6000.0.85f2 (last public 6.0 LTS patch; 86f1+ need an Enterprise/Industry licence). |
| `targetSdkVersion` 36 | ✅ | Set explicitly in `HadalBuild.Build`; read back from the AAB (compileSdk 36). |
| `minSdkVersion` 26 | ✅ | Read back from the 0.9.13 AAB. |
| 64-bit (arm64-v8a, IL2CPP) | ✅ | AAB has only `lib/arm64-v8a` with `libil2cpp.so`. |
| Android App Bundle | ✅ | `HADAL_VERSION=0.9.13 unity.sh play` → `artifacts/build/hadal-play.aab` (79 MB, 2026-12-05). Not installed on a phone yet. |
| Upload key outside git | ✅ | `/opt/hadal-build/.secrets/play` on Doku; passwords come from env, cleared after the build. |
| Play App Signing enrolment | ⬜ | Owner, in Play Console when the app is created. The AAB carries the upload signature (`META-INF/UPLOAD.RSA`). |
| versionCode / versionName | ✅ | `HADAL_VERSION=0.9.13` → code 1,000,913; codes only grow. |
| No self-update in the Play build | ✅ | Checked in the AAB: no `REQUEST_INSTALL_PACKAGES`, no `ApkProvider`. |
| Permissions justified | ✅ | AAB: `INTERNET`, `VIBRATE`, `POST_NOTIFICATIONS` (+ AndroidX's internal dynamic-receiver permission). Nothing sensitive. |
| Release build without development settings | ✅ | No `debuggable`; Development flag only with `HADAL_DEV=1`; playtest builds restore the shared player settings. |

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
| Data Safety form | ⬜ | **Draft, owner must confirm.** Data the game handles: device-generated account id, optional Google account link (email/id), in-game name, chat messages, gameplay data, client error logs (device model, OS, app version). Encrypted in transit (HTTPS/WSS). Users can request deletion. No data sold, no ads SDK. |
| Content rating (IARC) | ⬜ | **Owner to answer.** Facts: fantasy combat against creatures and other players (no blood), user-to-user chat (name filter, admin can delete messages), no gambling, no real-money purchases yet. |
| Target audience | ⬜ | **Owner decides.** Chat and PvP suggest 13+; not designed for children. |
| Ads declaration | ⬜ | No ads. |
| In-app purchases | ⬜ | None until Play Billing ships; the shop says purchases open soon. |
| Government / financial / health features | n/a | None. |

## 4. Quality

| Item | Status | Notes |
|---|---|---|
| Crash reporting | 🟡 | Managed exceptions → Overseer "Client errors". Native crashes/ANRs via Play Console vitals after the first track. |
| Analytics | 🟡 | Onboarding funnel, economy flow. No retention dashboard. |
| Device compatibility | ⬜ | Not device-tested in this pass (no phone connected). Linux playtest box only. Run `ANDROID_DEVICE_TEST_PLAN.md` and the Play pre-launch report on the internal track. |
| Offline / reconnect | ✅ | Retry on launch, resume after background (`AppResumeTests`). |
| Languages | ✅ | 18 UI languages; listing in EN and TR. |

## 5. Third-party SDKs in the AAB

Unity runtime; Unity Mobile Notifications 2.4.3 (local notifications only); AndroidX; **Google sign-in** for the optional account link: `androidx.credentials` (+ `credentials-play-services-auth`), `com.google.android.libraries.identity.googleid`, `play-services-auth*`, `play-services-base` (Google Play services, used only when the player links a Google account; declare it in Data Safety as account identifier/e-mail collected for account management, optional). No analytics, ads or third-party crash SDKs; error reports go to our own server. Check `BUNDLE-METADATA/com.android.tools.build.libraries/dependencies.pb` before each upload if a package is added.
