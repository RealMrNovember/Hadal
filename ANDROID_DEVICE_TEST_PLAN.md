# HADAL — Android Device Test Plan

**For:** the first Google Play internal test (0.9.13) · **Build:** release AAB from `unity.sh play` (IL2CPP, arm64-v8a, target API 36, min API 26)

No physical device was connected while this plan was written; nothing below is marked passed until someone runs it on a phone. The headless Linux player on the DL380 test box covers gameplay logic and UI layout at 540×1200 but not GPU, thermals, battery or Android lifecycle.

## 1. Devices

| Tier | Example | Why |
|---|---|---|
| Low | 3–4 GB RAM, Mali-G52 / Adreno 610, Android 10–12 (e.g. Redmi 9/10, Galaxy A12) | Memory pressure, slow GPU, oldest API we support (26 = Android 8 is the floor; test the oldest phone we can find) |
| Mid | 6–8 GB, Adreno 6xx / Dimensity 7xxx, Android 13–14 (e.g. Galaxy A54, Poco X5) | The bulk of players |
| High | Dimensity 8400 / Snapdragon 8 Gen 2+, Android 15–16 (e.g. Poco X7 Pro, Pixel 8) | 120 Hz, high resolution, Android 16 behaviour |
| Shapes | One 9:16, one 20:9 with a punch-hole, one tablet if available | Safe areas, bar layouts |

Use the Play Console **pre-launch report** on the internal track for extra devices.

## 2. Install and first launch

| # | Step | Expected |
|---|---|---|
| 1 | Install from the internal testing link | Installs; icon and name "HADAL" |
| 2 | First launch on mobile data, then Wi-Fi | Title screen, connects, new guest account, guide step 1 |
| 3 | Deny the notification permission | Game continues; no crash; can be granted later in Settings |
| 4 | Check there is no "update available" dialog pointing at an APK | Play build has no sideload updater |

## 3. First session (the release-critical path)

Play the guide from step 1 to 15 without help: reactor, oxygen plant, hero, oxygen plant 2, reactor 3, ring 2, Challenger Hangar 1→3, reactor 4, first monster, bronze chest, first gathering, join an alliance, alliance chat, help. Then the Depth Map: the descent and chapter 1.

Record: time to step 12 (target < 20 min), every place you had to guess what to do, any step whose progress did not update.

## 4. Lifecycle and network

| # | Case | Expected |
|---|---|---|
| 1 | Home button for 10 s, return | Same screen, no reload |
| 2 | Background > 20 s (another app), return | Reconnects with a fresh snapshot; timers right |
| 3 | Background > 30 min | Manifest re-checked; maintenance or update notice if set |
| 4 | Force close during a build timer; reopen after the timer ends | Building finished by server time |
| 5 | Force close in the middle of a sonar dive; reopen | Depth Map shows "Dive under way"; Resume continues at the same contact with the same hull |
| 6 | Airplane mode for 30 s while playing | "Connection lost, retrying…"; recovers by itself; no double spend |
| 7 | Slow network (Android developer options or a throttled hotspot, 3G) | Commands still land once; no duplicated rewards |
| 8 | Server restart during play (test box only) | Client retries and reconnects |
| 9 | Rotate / split screen | Stays portrait; no broken layout |
| 10 | Incoming call during play | Pauses audio, resumes |

## 5. Layout

Check on every device: top bars (bag, heroes, VIP, Depth Map) fit without overlap; sonar dive top bar clear of the notch; bottom buttons above the gesture bar; text in TR, EN, AR (right to left), JA (long glyphs); every tap target at least ~48 dp.

## 6. Performance (measure, do not guess)

| Metric | How | Target |
|---|---|---|
| Cold start to title | Stopwatch / `adb shell am start -W` | < 8 s low tier, < 4 s high |
| Frame rate on base, map, dive | Android GPU profiler or `adb shell dumpsys gfxinfo` | ≥ 30 fps low tier, ≥ 55 high |
| Memory | `adb shell dumpsys meminfo com.cicibyte.hadal` after 30 min | No steady growth; < 1 GB on the low tier |
| Battery | 30 min of play, battery % and device temperature | < 12 %/30 min mid tier; no thermal throttling warning |
| Long session | 2 h with background trips | No crash, no growing memory, timers right |
| App size | Play Console size report | Download < 150 MB |

Attach a Unity Profiler (development AAB with `HADAL_DEV=1`) only if a metric fails, then fix the measured bottleneck.

## 7. Reporting

Each bug: device, Android version, build version (shown on the title screen), steps, expected, actual, a screenshot or screen recording, and the time (UTC) so the Overseer "Client errors" page can be matched.
