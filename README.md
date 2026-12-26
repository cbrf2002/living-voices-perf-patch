# Living Voices Performance Hotfix

> **Superseded by Living Voices 0.10.2.** The upstream release fixes the same long-game stutter by indexing kinship lookups by family group. If you use Living Voices 0.10.2 or later, disable **Living Voices Performance Hotfix** and keep **Living Voices** enabled. This add-on targets the Windows Workshop build of 0.10.1. [Upstream fix](https://github.com/teppuM/meitou-living-voices/commit/44c295aa4fa48a7763dc0363f409bd46436eff00)

A standalone Meitou add-on for the **Living Voices 0.10.1** Windows Workshop build on **Meitou 0.49.1**. It speeds up the recurring kinship refresh in the Living Voices inspector. The add-on depends on [Living Voices](https://steamcommunity.com/sharedfiles/filedetails/?id=3853166507), which continues to handle dialogue, simulation, and save data.

The hotfix builds a temporary index of connected kinship groups once per inspector refresh. It then calls the original relationship resolver only for members of the relevant group and preserves the original result order. Existing character IDs, bonds, and save format 11 are preserved.

## Profiler preview

**Before the hotfix** — recurring frame-time stalls, with a displayed maximum of 494.56 ms.

![Meitou profiler before the hotfix, showing repeated frame-time spikes](docs/profiler/before.png)

**After the hotfix at 6×** — a displayed maximum of 46.76 ms in this profiler window.

![Meitou profiler after the hotfix during the 6× playtest](docs/profiler/after.png)

The two captures use different graph scales. See the [verification results](VERIFICATION.md) for the measured timings and compatibility tests.

## Build and verify

This repository contains the source and tests. Use PowerShell 7 and .NET SDK 11.0.101 to build the local package. The build checks the exact Windows release assemblies for Meitou 0.49.1, Living Voices 0.10.1, and Fiefdom 1.0.2 from Workshop item `3843652260`.

```powershell
.\Build.ps1 -Verify
```

For a nonstandard install, pass `-MeitouBin`, `-LivingVoicesBin`, and `-FiefdomBin` with the directories containing the corresponding DLLs. The build writes `stage/Living-Voices-Performance-Hotfix-1.0.0.zip` and `stage/SHA256SUMS.txt` locally. The ZIP contains the add-on DLL, manifest, and empty Kenshi `.mod` file used for launcher discovery.

## Install

1. With Meitou closed, extract the ZIP and copy the **Living Voices Performance Hotfix** folder into `Kenshi\mods`.
2. In the Meitou launcher, enable **Living Voices Performance Hotfix** directly below **Living Voices** and save the load order.
3. Choose **Main menu**, then load a separate test copy of your campaign. **Continue** uses the mod list stored with the save, which can omit a newly installed add-on.
4. Check `%LOCALAPPDATA%\Meitou\versions\0.49.1\log.txt` for `Indexed Living Voices v0.10.1 inspector kinship refresh enabled.`

Some Meitou 0.49.1 installs ship a settings schema marked 0.49.0. The launcher can display that value in its mod compatibility warning even when **Main menu** starts the 0.49.1 client. Check the launch version and the game's startup log. If Steam updates Living Voices and its DLL hash changes, the hotfix stays inactive.

## Remove

Disable **Living Voices Performance Hotfix** in the launcher and restart Meitou. Keep **Living Voices** enabled. The original mod can load saves made with the add-on enabled. If prompted about the add-on, use the current mod list.

The implementation is based on the kinship code in the [Living Voices v0.10.1 source](https://github.com/teppuM/meitou-living-voices/tree/dd3f6ddc916e3164ab3f3372b480f9c426e310a5).
