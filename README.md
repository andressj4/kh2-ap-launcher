# KH2 AP Launcher

A small Windows launcher for playing **Kingdom Hearts II Final Mix (PC)** in **[Archipelago](https://archipelago.gg)** multiworlds. It sets everything up by itself (OpenKH components, Panacea, LuaBackend, game data, Archipelago mods), so you don't need to install or set up the OpenKH Mods Manager first.

> **Based on [OpenKH](https://github.com/OpenKH/OpenKh).** This launcher is built on top of OpenKH and uses its core functions: its patcher to build mods and apply seeds, Panacea to load mods in the game, and its tools to extract the game data. It is a separate, unofficial project that makes the KH2 Archipelago workflow simpler.
>
> **Kingdom Hearts II only.** The OpenKH Mods Manager also supports other games (KH1, Re:Chain of Memories, Birth by Sleep, Dream Drop Distance); this launcher only works with KH2, its `kh2` mod list and KH2 mods (`.kh2pcpatch`).

It installs your seed in **2–3 seconds** without rebuilding all your mods. It also manages and builds your mods, launches the game and checks that your setup is right. If you already use the OpenKH Mods Manager, the launcher works with your existing OpenKH folder too.

![Seeds tab](docs/screenshot-v2.0.0.png)

![KH2 Client tab, with the chat and the hints](docs/client-v2.0.0.png)

## Features

- **First-time setup, no OpenKH wizard.** Does what the OpenKH Mods Manager setup wizard does, for KH2:
  - the OpenKH components it needs come in the release zip (unmodified OpenKH 26.12.01 files; if they are missing it downloads just those, about 16 MB, and checks each one's SHA256);
  - installs **Panacea** and **LuaBackend** in the game folder (it backs up any file it replaces);
  - extracts the **game data** (about 42 GB);
  - installs the required Archipelago mods (and the optional ones you tick) and runs the first **Build**.
- **Install a seed in seconds.** It skips the OpenKH Mods Manager "Build", which redoes every mod (including those that are not related to AP) each time you change seeds (much slower with big mods such as HD textures, which can add up to tens of GB).
  - It uses OpenKH's own patcher.
  - It only touches the files the seed changes, and restores them when you switch seeds.
- **Download from a room link.** Works with [archipelago.gg](https://archipelago.gg) rooms and Ionium lobbies (`ap-lobby.ionium.us/room/...`). It picks your file by player name.
- **Install from a .zip.** Use your own KH2 `.zip`, or the full `AP_xxxx.zip` of the generation (it extracts yours by name). You can also drag and drop it onto the window.
- **My seeds.** Every seed you install is kept in a list. Double-click switches to it. Right-click lets you copy the server or name, show the file, or delete it.
- **Separate saves for each seed.** Every seed keeps its own save files, including the autosave. Switch seeds and come back later: your saves are where you left them.
- **Seed check (optional).** Connects to the Archipelago server and confirms the installed seed is the one running there, and that it is yours.
- **KH2 Client inside the launcher.** The **KH2 Client** tab runs the client of your own Archipelago installation, so you don't have to open it separately:
  - it connects by itself after installing a seed, and finds the room again if its port changes (rooms with a web page);
  - chat, `!commands` and `/commands`, in the same window;
  - **Hints**: type part of an item or location, pick it from the list, and see all your hints in a table you can sort by any column;
  - **Detach** moves it to its own window, for example on another monitor.
- **▶ Play KH2.** Starts the game with your mods, exactly like *Mod Loader → Run Only*, without opening the OpenKH Mods Manager.
- **Mod check.** Verifies:
  - the required Archipelago mods are installed, enabled and in the right priority order;
  - Panacea and LuaBackend are installed;
  - the build is up to date;
  - there are no leftover GoA scripts.
- **Fix mods.** One click reorders the list (GoA ROM last), enables required mods, removes seeds from the mod list and disables conflicting mods. It shows the changes first and keeps a backup.
- **Install AP mods.** Downloads missing Archipelago mods, including the optional ones, the same way the OpenKH Mods Manager does (git clone; without Git, it downloads the repository's zip).
- **My mods.** All your mods, like the OpenKH Mods Manager list: enable/disable, change priority, uninstall, and install **any** mod:
  - from GitHub/Codeberg (`author/repo` or the repository link);
  - from a file: `.zip` with a `mod.yml`, `.kh2pcpatch` or `.lua` (button or drag and drop).
- **Build.** Builds your mods exactly like the OpenKH Mods Manager's *Mod Loader → Build Only*, then re-applies your seed. It turns gold when your mod list changed since the last build.
- **Languages.** English by default; Spanish with the flag buttons.
- **Adjustable window.** Everything follows the Windows display scale; **A−** / **A+** (Ctrl − / Ctrl +) make the text smaller or larger. Drag the dividers to resize the sections, and click a section title on the left to fold it. The layout is remembered.

The launcher does **not** start PopTracker. Open it yourself, from wherever you keep it.

---

## Requirements

| What | Where to get it |
|---|---|
| Windows 10 / 11 | |
| Kingdom Hearts HD 1.5+2.5 ReMIX (PC, Steam or Epic) | |
| [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (x64) | |
| About **45 GB** free, plus whatever your mods take | For the game data and the mod build |
| [Archipelago](https://github.com/ArchipelagoMW/Archipelago/releases) | Needed for the **KH2 Client** tab, which uses its client and its KH2 apworld |
| [Git for Windows](https://git-scm.com/download/win) *(optional)* | Mods installed with Git can later be updated by the OpenKH Mods Manager |
| [OpenKH Mods Manager](https://github.com/OpenKH/OpenKh/releases) *(optional)* | Only if you want it; the launcher doesn't need it |
| [PopTracker](https://github.com/black-sliver/PopTracker/releases) + KH2 AP pack *(optional)* | Item tracker |

> **Tip:** unzip the launcher on a drive with enough space (ideally the **same drive as the game**), and **never inside OneDrive**.

---

## Full setup guide

This guide is adapted from the [KH2 Randomizer Panacea / Mod Loader guide](https://tommadness.github.io/KH2Randomizer/setup/Panacea-ModLoader/), the [KH2 Randomizer Archipelago guide](https://tommadness.github.io/KH2Randomizer/setup/Archipelago/) and the [Archipelago KH2 setup guide](https://archipelago.gg/tutorial/Kingdom%20Hearts%202/setup/en). Check those pages if something here is out of date.

### 1. Before you start

1. Launch **Kingdom Hearts HD 1.5+2.5 ReMIX** once, then close it.
2. **Verify the game files**:
   - Steam: *Properties → Installed Files → Verify*.
   - Epic: *Manage → Verify*.
3. If you used the KH2 Randomizer before, **empty** the old Lua scripts folder. Leftover scripts break the game.
   - Steam: `Documents\My Games\KINGDOM HEARTS HD 1.5+2.5 ReMIX\scripts\kh2`
   - Epic: `Documents\KINGDOM HEARTS HD 1.5+2.5 ReMIX\scripts\kh2`

### 2. Install the requirements

1. Install the **.NET 8 Desktop Runtime (x64)**.
2. Install **Archipelago**; the default components are fine.

### 3. Get the launcher and run the first-time setup

1. Download `KH2-AP-Launcher-vX.Y.Z.zip` from the [latest release](../../releases/latest).
2. Unzip it into **any folder you like** (see the tip above). It is portable: it keeps its settings (`state\`), your seeds (`Seeds\`) and OpenKH (`OpenKH\`) in that folder.
3. Run `KH2-AP-Launcher.exe`. The first time, the **First-time setup** window opens:
   - **Game:** found automatically in Steam or Epic; otherwise click **Browse…** and pick the game folder.
   - **Install folder:** `OpenKH` next to the launcher by default. It shows how much space is free.
   - **Archipelago mods:** GoA ROM Edition and APCompanion are always installed. Tick the optional ones you want:

     | Mod | What it does | |
     |---|---|---|
     | `KH2FM-Mods-Num/GoA-ROM-Edition` | Garden of Assemblage, the base of the randomizer | **Required** |
     | `JaredWeakStrike/APCompanion` | The Archipelago mod | **Required** |
     | `TopazTK/KH2-ArchipelagoEnablers` (Codeberg) | DeathLink, autosave and other quality-of-life tweaks | Recommended |
     | `JaredWeakStrike/AP_QOL` | Faster minigames and skips | Optional |

     > ⚠️ **Enablers** overwrites **save slot 99** with an autosave. Copy that slot elsewhere first (each seed has its own slot 99).
     > If you use `equations19/auto-save` or `soft-reset`, use **KH2-ArchipelagoEnablersLITE** instead. **Never install both Enablers**: the game won't start.
4. Click **Start setup**. It installs Panacea and LuaBackend, extracts the game data (a few minutes on an SSD, up to 30 on a hard drive), installs the mods and builds them. You can cancel and start again later: finished steps aren't redone.
5. Click **Open the launcher**. The mods panel should be **all green**.
6. *(Optional)* Click the 🇪🇸 flag for Spanish.

> Windows SmartScreen may warn about an unsigned app: click *More info → Run anyway*.

**Already have OpenKH set up with its wizard?** Click **I already have OpenKH…** in the setup window and pick `OpenKh.Tools.ModsManager.exe`. The launcher uses that folder (your mods, data and build) and remembers it. Then use **Install AP mods…**, **Fix mods** and **Build** in the mods panel if it shows anything missing.

### 4. Mods

The **Archipelago mods** panel keeps checking your setup:

1. **Install AP mods…** installs any Archipelago mod that is missing (required ones are ticked by default).
2. **Fix mods** (highlighted when needed) puts **GoA ROM Edition at the bottom** (lowest priority), so every Archipelago mod sits above it.
3. **Build** (it asks after installing or fixing mods) takes a few minutes, like the OpenKH Mods Manager's *Build Only*.
Other mods (HD textures, 60 FPS, recolors...) go in **My mods…**: paste `author/repo` or a link, or drop a `.zip` / `.kh2pcpatch` / `.lua`. New mods go to the top of the list; order them, **Save**, then **Build**.

If you also have the OpenKH Mods Manager, you can do this there too (*Mods → Install a new mod*); build there with **no seed in the list**.

**Recommended game settings:** 60 FPS limit, windowed or borderless (fullscreen can crash on alt-tab), and overlays off (Steam, NVIDIA, RivaTuner).

### 5. Create your game

1. Go to the [KH2 player options page](https://archipelago.gg/games/Kingdom%20Hearts%202/player-options).
2. Set your **Player Name** (this is your *slot name*) and your options.
3. Then:
   - **Solo:** *Generate Game*, then *Create Room*.
   - **Multiworld:** *Export Options*, send the YAML to the host, who generates the game and creates the room. The host can use archipelago.gg or an Ionium lobby.

### 6. Play (every session)

1. In **1 · Install a seed**, type your **name (slot)** exactly as in the room, then either:
   - paste the **room link** and click **Download and install**; or
   - if there is no web page, click **Install from .zip…** (or drag the file onto the window). Use your KH2 `.zip`, or the full `AP_xxxx.zip` from the host.

   A port alone is **not** enough: the Archipelago server doesn't keep players' patch files.
2. *(Optional)* In **2 · Seed check**, enter the server (`host:port`) and click **Check**. Web rooms fill it in for you.
3. Click **▶ Play KH2**. Start a **new save** and go to the **Garden of Assemblage**.
   - Each seed has its own save files, so any slot is fine.
   - If you continue a game, load your save and enter the GoA.
4. Check the **KH2 Client** tab: it connects by itself after installing the seed. If it doesn't, enter the server (`host:port`) there and click **Connect**.
   - If the room has a password, the launcher asks for it. It is never saved to disk.
   - Untick **Connect automatically** if you prefer to use Archipelago's own KH2 Client. Don't use both at the same time.
   - If you get *"Cannot Open Process"*, run the launcher as administrator.
5. *(Optional)* In **PopTracker**: *Load Pack → Kingdom Hearts 2 Archipelago*, then the **AP** button, with the same server and slot.

### Switching seeds / changing mods

- **Another seed:** double-click it in **My seeds**. ▶ marks the installed one. **Disable seed** goes back to no seed but keeps it in the list. **Remove seed** removes the selected seed from the list (to the Recycle Bin) and disables it if it's the installed one.
- **Your saves** switch with the seed, all slots and the autosave included. A new seed starts with none; the ones you had before using seeds come back with **Disable seed**.
  - They are kept in `Documents\My Games\KH2 AP Launcher\Saves`, one folder per seed. Removing a seed from the list doesn't delete them.
  - The switch needs the game closed. If you change seeds while playing, it happens the next time you press **▶ Play KH2**.
- **Changed your mods?** Click **Build**. Your seed is re-applied afterwards. If you built in the OpenKH Mods Manager instead, reinstall your seed from **My seeds**.
- **Never** add seeds to the OpenKH Mods Manager list. The launcher flags it in red, and **Fix mods** removes them.

### Troubleshooting

| Problem | Fix |
|---|---|
| HP/MP keep going up, or "dummy" items | Leftover Lua scripts (step 1), or APCompanion is below GoA ROM (**Fix mods**) |
| Twilight Town background / simulated Twilight Town loading | LuaBackend isn't set up right. Run `fastseed-cli setup --steps=luabackend` (or re-run the OpenKH wizard if you use it) |
| Game doesn't start | Both Enablers and Enablers LITE installed? OpenKH inside OneDrive? |
| Seed check says *mismatch* | You installed another room's or another player's file. Install the right one |
| The KH2 Client tab can't find Archipelago | Install [Archipelago](https://github.com/ArchipelagoMW/Archipelago/releases), or pick its folder when the launcher asks |
| The KH2 Client doesn't find the room | Its port may have changed: open the room's page, copy the new `host:port` into **Server** and click **Connect** |
| The launcher can't find OpenKH | Delete the `openkh=` line in `state\ui-settings.txt` next to the `.exe`; the setup window opens again |

For help, ask on the [KH2 Randomizer Discord](https://discord.gg/vKhdwNAmzE) (#help).

---

## Command line

The release also includes `fastseed-cli.exe`, for scripts and shortcuts:

```
fastseed-cli setup [--game=<folder>] [--root=<folder>] [--steps=download,config,panacea,luabackend,extract]
                                              first-time setup (all steps by default; mods: use installmod + build)
fastseed-cli apply <seed.zip> [--slot=Name]   install a seed (also the full AP_xxxx.zip)
fastseed-cli check <host:port> [--slot=Name]  compare the installed seed with the server
fastseed-cli remove                           go back to no seed
fastseed-cli status                           show paths and the installed seed
fastseed-cli doctor                           mod / Panacea / LuaBackend check
fastseed-cli fixmods [--yes]                  fix the mod list
fastseed-cli installmod <author/repo | link | file> [--force]
                                              install a mod (GitHub, Codeberg, .zip, .kh2pcpatch, .lua) and enable it
fastseed-cli mods                             list installed mods (enabled ones in priority order)
fastseed-cli build                            build the mods (same as Build Only) and re-apply the seed
fastseed-cli play                             start KH2 (same as Run Only)

Options: --openkh=<folder>  --lang=en|es
```

Put it in the same folder as `KH2-AP-Launcher.exe` so they share settings.

## How it works

A **Build** writes every enabled mod into `OpenKH\mod\kh2`, which Panacea loads when the game starts. The launcher's **Build** does the same as the OpenKH Mods Manager's (`ModsService.RunPatcherAsync` in OpenKH): it clears that folder, applies each enabled mod with `OpenKh.Patcher` from the lowest priority to the highest, and writes `patch-package-map.txt`.

The launcher takes that build as a **base** (with no seed) and patches only the seed on top of it, using `OpenKh.Patcher` from the `OpenKH\Apps` folder. Before overwriting a file it saves the original, so switching seeds puts the base back first.

When you change mods, run a new Build (here or in the OpenKH Mods Manager). The launcher notices it and uses it as the new base.

The **first-time setup** follows the OpenKH Mods Manager setup wizard (`SetupWizardViewModel.cs` and `GameDataExtractionService.cs` in OpenKH) for KH2 on PC: it copies `OpenKH.Panacea.dll` as `DBGHELP.dll` plus its `dependencies`, writes `panacea_settings.txt`, installs LuaBackend with your `mod\kh2\scripts` folder in `LuaBackend.toml`, and extracts the `kh2_*` `.hed`/`.pkg` files (original and remastered assets) into `data\kh2`. It writes a `mods-manager.yml`, so the OpenKH Mods Manager can use the same folder if you add it later.

The **KH2 Client** tab doesn't include a copy of the client: it runs the one in your Archipelago folder, with that folder's own Python, in a separate process (`ui/ApClient.py`). Archipelago's own files aren't modified (like any of its clients, it only remembers the last server you used), and updating Archipelago or the KH2 apworld updates the client too.

## Building from source

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) and an OpenKH install (to compile against `OpenKh.Patcher.dll` and `OpenKh.Egs.dll`).

```powershell
dotnet publish ui\FastSeedUI.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:OpenKhApps="C:\path\to\OpenKH\Apps" -o out
dotnet publish src\FastSeed.csproj  -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:OpenKhApps="C:\path\to\OpenKH\Apps" -o out
```

The OpenKH DLLs are not inside the `.exe`: at runtime they are loaded from `OpenKH\Apps`.

To build the release zip (launcher, CLI and the OpenKH files, downloaded from the pinned OpenKH release and checked against their SHA256):

```powershell
pwsh tools\package.ps1 -Version 2.0.0 -OpenKhApps "C:\path\to\OpenKH\Apps"
```

## Credits

- [OpenKH](https://github.com/OpenKH/OpenKh): OpenKH Mods Manager, Panacea and the patcher this tool uses.
- [KH2 Randomizer](https://github.com/tommadness/KH2Randomizer) team: GoA ROM Edition and the setup guides.
- [Archipelago](https://github.com/ArchipelagoMW/Archipelago), JaredWeakStrike (APCompanion, AP_QOL), TopazTK (Archipelago Enablers).
- [Ionium Archipelago lobby](https://github.com/ionium-ap/Archipelago-lobby).

This project isn't affiliated with Square Enix, Disney, OpenKH or Archipelago.

## License

This project is a derivative work of [OpenKH](https://github.com/OpenKH/OpenKh) and, like OpenKH, is licensed under the [Apache License 2.0](LICENSE). See [NOTICE](NOTICE).

- The mod **Build** and installing mods from `.zip` / `.kh2pcpatch` / `.lua` are adapted from the OpenKH Mods Manager (`OpenKh.Tools.ModsManager/Services/ModsService.cs`), limited to Kingdom Hearts II. The changes are described in comments next to that code in `src/Engine.cs`.
- The **first-time setup** (Panacea, LuaBackend, game data extraction) is adapted from the OpenKH Mods Manager setup wizard (`SetupWizardViewModel.cs`, `GameDataExtractionService.cs`), limited to KH2 on PC. The changes are described in `src/Setup.cs`.
- The release zip includes unmodified files from OpenKH 26.12.01 in `OpenKH\Apps` (the patcher and the libraries it needs, Panacea and its audio dependencies), with OpenKH's `LICENSE` and `NOTICE`. This repository contains no OpenKH binaries.
- [LuaBackend](https://github.com/Sirius902/LuaBackend) (GPL-3.0) is not included: the setup downloads it from its official release.
- "OpenKH" is the name of the OpenKH project; this launcher is not an official OpenKH product.