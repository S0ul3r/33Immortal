# 33 Immortals Trainer

A standalone Windows trainer for **33 Immortals** (Steam 1.0) with a **Damage Multiplier**
and a **Resource Multiplier**. It attaches to the running game, scans `GameAssembly.dll`
for code signatures, and installs small, fully reversible code-cave hooks.

> This is a single-player / learning tool. It modifies the game's memory at runtime.
> Using it online may break the rules of the game. See the warning below.

## Requirements

- Windows 10/11 (x64)
- [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (or the SDK to build)
- **Run as Administrator** - reading and writing another process's memory requires elevation.
  The app already requests elevation via its manifest, so Windows will prompt you.

## Build

```bash
dotnet build 33Immortal.sln -c Release
```

The trainer is produced at:

```
src/33Immortal.Trainer/bin/x64/Release/net8.0-windows/33Immortal.Trainer.exe
```

The pattern file `patterns/steam_1.0.json` is copied next to the executable automatically.

## Usage

1. Launch **33 Immortals** and get into a state where you can act (hub or a run).
2. Start `33Immortal.Trainer.exe` (accept the UAC prompt).
3. Click **Attach**. The status bar shows the PID and the `GameAssembly.dll` base address.
4. Set the **Damage Multiplier** slider and tick **Enable**.
5. Set the **Resource Multiplier** slider and tick **Enable**.
6. Click **Detach** (or close the trainer) to remove every hook and leave the game untouched.

Sliders update live while a feature is enabled - no need to toggle off and on.

## How it works

The game is a Unity **IL2CPP** title, so all gameplay logic lives in `GameAssembly.dll`.
Two signatures from the community "V5" Cheat Engine table were re-validated against the
Steam 1.0 build and are still unique there:

| Feature | Signature site | What the hook does |
|---------|----------------|--------------------|
| Damage Multiplier | `mov rax,[rax+18]` (attack/stat getter) | Re-reads the stat, multiplies the value in-register by your multiplier, and continues. It never writes the stat back, so there is no runaway growth and nothing to clean up beyond the hook itself. |
| Resource Multiplier | end of the currency-add function | After the game stores the picked-up amount, the hook multiplies that integer by your multiplier before the function returns. |

All hooks save the original bytes, allocate a code cave within 2GB of the module (so a 5-byte
relative jump is enough), and are removed on **Detach** / exit.

## Project layout

```
33Immortal/
├── 33Immortal.sln
├── global.json                 # pins the .NET 8 SDK
├── patterns/steam_1.0.json     # versioned AOB signatures + metadata
└── src/
    ├── 33Immortal.Core/        # memory access, pattern scan, hooks, features
    │   ├── Memory/             # P/Invoke, GameProcess, scanner, hook manager, config page
    │   └── Features/           # DamageMultiplierFeature, ResourceMultiplierFeature
    └── 33Immortal.Trainer/     # WPF GUI (MVVM)
```

## Multiplayer / safety warning

The community has reported that editing health or resources **during live co-op runs** can
desync you from the server: other players may see you die, and you may be kicked into a solo
instance. The **Dark Forest** hub and solo play are the safer places to use memory edits, and
any cheating risks action on your account. Use this tool at your own risk; prefer solo/offline.

## Updating after a game patch

When the game updates, signatures can move or change. The trainer reports
"Signature not found in this build" for any feature whose pattern no longer resolves uniquely.

To fix:

1. Open `GameAssembly.dll` (or the live process) in Cheat Engine.
2. Re-find the relevant instruction (for example, "find out what accesses" the attack stat,
   or the currency value on pickup), and rebuild a unique array-of-bytes signature.
3. Update the matching `aob` in `patterns/steam_1.0.json` and set its `status` to `present`.
4. Re-launch the trainer - no recompile needed for pattern-only changes.

### Patterns that broke between GamePass and Steam 1.0

These were in the old table but are **not present** in the Steam 1.0 build and would need to be
re-discovered before they could be wired up: God Mode, Strongholds/Ascension, Max All Resources,
and Feat Points. The two multipliers above are the validated, working features.
