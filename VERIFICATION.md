# Verification

## Tested builds

- **Meitou 0.49.1**, Windows x64, build `e38ef656bcec3a65e65fddaf186b7378a8664484`. [Release](https://github.com/VlcekM/MeitouClient/releases/tag/v0.49.1)
- **Living Voices 0.10.1**, Steam Workshop item `3853166507`, save format 11. `Build.ps1` records the exact DLL checksums. The Workshop DLL's informational version names commit `9ec68a4c3c1f208cdd7695b30ea6f49cb17a790f`. The installed DLL nevertheless contains the format-11 fields and kinship API found in the `v0.10.1` source. The runtime patch checks the installed DLL's full SHA-256 before enabling itself. [Upstream source](https://github.com/teppuM/meitou-living-voices/tree/dd3f6ddc916e3164ab3f3372b480f9c426e310a5)
- **Fiefdom 1.0.2**, Steam Workshop item `3843652260`. The Fiefdom bridge initialized with the hotfix active.
- **.NET SDK 11.0.101**, Windows x64, Release build with warnings treated as errors.

## Correctness tests

The differential suite calls the installed solver and compares every target ID, complete `KinResolution` value, and result order. It covers disconnected profiles, unseen ancestors, cousins, adoptive and step families, clutch groups, current and late spouses, mentors, asymmetric edges, malformed saved entries, removals, and reloads. Four seeded scenarios cover 400 edit attempts. Tests also check that indexing preserves the serialized graph bytes and that Harmony can install and remove the rewrite.

Five refreshes per path over 1,257 synthetic profiles produced these median timings. Both graphs returned identical results across the baseline and indexed paths.

| Graph | Original | Indexed | Candidate pairs, original → indexed |
| --- | ---: | ---: | ---: |
| Sparse families | 2,047.52 ms | 0.68 ms | 1,578,792 → 480 |
| One connected component | 1,266.79 ms | 1,178.75 ms | 1,578,792 → 1,578,792 |

The single-component case retains quadratic work. The graph in the tested campaign was sparse.

A copied campaign retained all **1,257 profile IDs and 290 bond keys** in a format-11 save and reloaded with the add-on enabled. The same saved copy loaded and ran with the add-on disabled while Living Voices remained enabled. A fresh game with the add-on also loaded and ran.

## In-game profiling

Headless Meitou runs used equivalent save copies and the same load order and settings. The tables measure `BuildView`, the inspector refresh. Each speed was sampled for 30 seconds after a five-second settle.

| Speed | Refresh samples, original → indexed | Median refresh, original → indexed |
| --- | ---: | ---: |
| Paused | 0 → 0 | — |
| 1× | 7 → 7 | 349.48 → 1.60 ms |
| 2× | 13 → 15 | 303.73 → 1.56 ms |
| 6× | 31 → 45 | 314.53 → 1.59 ms |
| All active samples | 51 → 67 | 314.85 → 1.59 ms |

The indexed refresh reached a maximum of 5.91 ms in those samples, compared with 496.00 ms for the original. Both paths produced 30 relationship rows for the campaign. The indexed path evaluated 30 candidate pairs per refresh.

A subsequent rendered playtest confirmed the add-on loaded through the normal launcher. All five 6× profiler samples reported **0.02 ms per simulation tick** for Living Voices. Living Voices appeared on four of 294 logged post-load spikes in the session, contributing 2.2–3.5 ms each time. In the earlier unpatched session it contributed 393.9–633.3 ms when named. These figures come from Meitou's thresholded spike log. Full-frame render percentiles and a paired rendered A/B trace are unavailable.

## Profiler screenshots

These screenshots show two in-game profiler windows from the same campaign. The camera, lighting, and graph scale differ. The maximum shown in each image applies to that profiler window.

### Before the hotfix

The profiler shows repeating frame-time spikes and displays a maximum of **494.56 ms**.

![Meitou profiler before the hotfix, with repeated frame-time spikes](docs/profiler/before.png)

### After the hotfix at 6×

The profiler displays a maximum of **46.76 ms** in this window.

![Meitou profiler after the hotfix during the 6× playtest](docs/profiler/after.png)
