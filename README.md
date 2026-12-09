# KH2 AP Launcher

A small Windows launcher for playing **Kingdom Hearts II Final Mix (PC)** in **[Archipelago](https://archipelago.gg)** multiworlds with the **OpenKH Mods Manager**.

> **Kingdom Hearts II only.** The OpenKH Mods Manager also supports other games (KH1, Re:Chain of Memories, Birth by Sleep, Dream Drop Distance); this launcher only works with KH2, its `kh2` mod list and KH2 mods (`.kh2pcpatch`).

It installs your seed in **2–3 seconds** without rebuilding all your mods. It also manages and builds your mods, launches the game and checks that your setup is right, so after the first setup you don't need to open the OpenKH Mods Manager.

![Screenshot](docs/screenshot.png)

## Features

- **Install a seed in seconds.** It skips the OpenKH Mods Manager "Build", which redoes every mod (tens of GB) each time you change seeds.
  - It uses OpenKH's own patcher.
  - It only touches the files the seed changes, and restores them when you switch seeds.
- **Download from a room link.** Works with [archipelago.gg](https://archipelago.gg) rooms and Ionium lobbies (`ap-lobby.ionium.us/room/...`). It picks your file by player name.
- **Install from a .zip.** Use your own KH2 `.zip`, or the full `AP_xxxx.zip` of the generation (it extracts yours by name). You can also drag and drop it onto the window.
- **My seeds.** Every seed you install is kept in a list. Double-click switches to it. Right-click lets you copy the server or name, show the file, or delete it.
- **Seed check (optional).** Connects to the Archipelago server and confirms the installed seed is the one running there, and that it is yours.
- **▶ Play KH2.** Starts the game with your mods, exactly like *Mod Loader → Run Only*, without opening the OpenKH Mods Manager.
- **Mod check.** Verifies:
  - the required Archipelago mods are installed, enabled and in the right priority order;
  - Panacea and LuaBackend are installed;
  - the build is up to date;
  - there are no leftover GoA scripts.
- **Fix mods.** One click reorders the list (GoA ROM last), enables required mods, removes seeds from the OpenKH Mods Manager list and disables conflicting mods. It shows the changes first and keeps a backup.
- **Install AP mods.** Downloads missing Archipelago mods, including the optional ones, the same way the OpenKH Mods Manager does (git clone).
- **My mods.** All your mods, like the OpenKH Mods Manager list: enable/disable, change priority, uninstall, and install **any** mod:
  - from GitHub/Codeberg (`author/repo` or the repository link);
  - from a file: `.zip` with a `mod.yml`, `.kh2pcpatch` or `.lua` (button or drag and drop).
- **Build.** Builds your mods exactly like the OpenKH Mods Manager's *Mod Loader → Build Only*, then re-applies your seed. It turns gold when your mod list changed since the last build.
- **Languages.** English by default; Spanish with the flag buttons.

The launcher does **not** start the KH2 Client or PopTracker. Open those yourself, from wherever you keep them.

---

## Requirements

| What | Where to get it |
|---|---|
| Windows 10 / 11 | |
| Kingdom Hearts HD 1.5+2.5 ReMIX (PC, Steam or Epic) | |
| [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (x64) | Needed by both the OpenKH Mods Manager and this launcher |
| [OpenKH Mods Manager](https://github.com/OpenKH/OpenKh/releases) | Set up with its wizard: PC release, Panacea, Lua Backend, extracted game data |
| [Archipelago](https://github.com/ArchipelagoMW/Archipelago/releases) | Includes the **KH2 Client** |
| [Git for Windows](https://git-scm.com/download/win) *(optional)* | Lets the OpenKH Mods Manager update the mods that this launcher installs |
| [PopTracker](https://github.com/black-sliver/PopTracker/releases) + KH2 AP pack *(optional)* | Item tracker |

> **Tip:** keep the OpenKH folder on the **same drive as the game**, and **never inside OneDrive**.
> The launcher's `.exe` can live in any folder. Putting it next to (or on the same drive as) OpenKH is easiest.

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
3. Unzip the **OpenKH Mods Manager** into a folder on the same drive as the game.

### 3. OpenKH Mods Manager setup wizard

1. Open `OpenKh.Tools.ModsManager.exe`. The setup wizard opens; click **Next**.
2. **Game Edition:** `PC Release`. **Launcher:** `Steam` or `Epic Games Store`.
3. Click **Detect Installations**. If that fails, browse to the game folder yourself. Then **Next**.
4. **Panacea:**
   - Game Collection: `KINGDOM HEARTS 1.5 + 2.5 ReMIX`.
   - Click **Install Panacea for Windows**, then **Next**.
   - `DBGHELP.DLL` and a `Dependencies` folder should now be in the game folder.
5. **Lua Backend:** same Game Collection, tick **KH2**, click **Install and Configure Lua Backend**, then **Next**.
6. **Extract Game Data:** keep the default path and click **Extract Game Data**.
   - It takes 15–30 minutes and can sit at ~75% for a while. Wait until it says it finished.
7. **Next**, then **Finish**.

### 4. Get the launcher

1. Download `KH2-AP-Launcher.exe` from the [latest release](../../releases/latest).
2. Put it in **any folder you like**. It is portable: it keeps its settings (`state\`) and your seeds (`Seeds\`) next to the `.exe`.
3. Run it. If OpenKH is not right next to it, it asks once where `OpenKh.Tools.ModsManager.exe` is, and remembers it.
4. *(Optional)* Click the 🇪🇸 flag for Spanish.

> Windows SmartScreen may warn about an unsigned app: click *More info → Run anyway*.

### 5. Install the mods

The **Archipelago mods** panel shows what is missing. Close the OpenKH Mods Manager, then:

1. Click **Install AP mods…** and tick what you want. Required mods are ticked by default.

   | Mod | What it does | |
   |---|---|---|
   | `KH2FM-Mods-Num/GoA-ROM-Edition` | Garden of Assemblage, the base of the randomizer | **Required** |
   | `JaredWeakStrike/APCompanion` | The Archipelago mod | **Required** |
   | `TopazTK/KH2-ArchipelagoEnablers` (Codeberg) | DeathLink, autosave and other quality-of-life tweaks | Recommended |
   | `JaredWeakStrike/AP_QOL` | Faster minigames and skips | Optional |

   > ⚠️ **Enablers** overwrites **save slot 99** with an autosave. Copy that slot elsewhere first.
   > If you use `equations19/auto-save` or `soft-reset`, use **KH2-ArchipelagoEnablersLITE** instead. **Never install both Enablers**: the game won't start.

2. Click **Fix mods** if it is highlighted. It puts **GoA ROM Edition at the bottom** (lowest priority), so every Archipelago mod sits above it.
3. Click **Build** (it asks after installing or fixing mods). It takes a few minutes, like the OpenKH Mods Manager's *Build Only*, which you can still use instead (with **no seed in the list**).
4. Back in the launcher, the mods panel should be **all green**.

Other mods (HD textures, 60 FPS, recolors...) go in **My mods…**: paste `author/repo` or a link, or drop a `.zip` / `.kh2pcpatch` / `.lua`. New mods go to the top of the list; order them, **Save**, then **Build**.

You can also do all of this by hand in the OpenKH Mods Manager: *Mods → Install a new mod*, then tick and order the mods as above.

**Recommended game settings:** 60 FPS limit, windowed or borderless (fullscreen can crash on alt-tab), and overlays off (Steam, NVIDIA, RivaTuner).

### 6. Create your game

1. Go to the [KH2 player options page](https://archipelago.gg/games/Kingdom%20Hearts%202/player-options).
2. Set your **Player Name** (this is your *slot name*) and your options.
3. Then:
   - **Solo:** *Generate Game*, then *Create Room*.
   - **Multiworld:** *Export Options*, send the YAML to the host, who generates the game and creates the room. The host can use archipelago.gg or an Ionium lobby.

### 7. Play (every session)

1. In **1 · Install a seed**, type your **name (slot)** exactly as in the room, then either:
   - paste the **room link** and click **Download and install**; or
   - if there is no web page, click **Install from .zip…** (or drag the file onto the window). Use your KH2 `.zip`, or the full `AP_xxxx.zip` from the host.

   A port alone is **not** enough: the Archipelago server doesn't keep players' patch files.
2. *(Optional)* In **2 · Seed check**, enter the server (`host:port`) and click **Check**. Web rooms fill it in for you.
3. Click **▶ Play KH2**. Start a **new save** and go to the **Garden of Assemblage**.
   - Use a different save slot for each seed.
   - If you continue a game, load your save and enter the GoA.
4. Open the **Archipelago Launcher → KH2 Client**. Type `server:port`, click **Connect**, and enter your slot name (and the room password, if there is one).
   - The game must be open **before** you connect.
   - If you get *"Cannot Open Process"*, run the client as administrator.
5. *(Optional)* In **PopTracker**: *Load Pack → Kingdom Hearts 2 Archipelago*, then the **AP** button, with the same server and slot.

### Switching seeds / changing mods

- **Another seed:** double-click it in **My seeds**. ▶ marks the installed one. **Remove seed** goes back to no seed.
- **Changed your mods?** Click **Build**. Your seed is re-applied afterwards. If you built in the OpenKH Mods Manager instead, reinstall your seed from **My seeds**.
- **Never** add seeds to the OpenKH Mods Manager list. The launcher flags it in red, and **Fix mods** removes them.

### Troubleshooting

| Problem | Fix |
|---|---|
| HP/MP keep going up, or "dummy" items | Leftover Lua scripts (step 1), or APCompanion is below GoA ROM (**Fix mods**) |
| Twilight Town background / simulated Twilight Town loading | Lua Backend isn't set up right. Re-run the wizard (step 3) |
| Game doesn't start | Both Enablers and Enablers LITE installed? OpenKH inside OneDrive? |
| Seed check says *mismatch* | You installed another room's or another player's file. Install the right one |
| The launcher can't find OpenKH | Delete the `openkh=` line in `state\ui-settings.txt` next to the `.exe` and pick the folder again |

For help, ask on the [KH2 Randomizer Discord](https://discord.gg/vKhdwNAmzE) (#help).

---

## Command line

The release also includes `fastseed-cli.exe`, for scripts and shortcuts:

```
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

The launcher takes that build as a **base** (with no seed) and patches only the seed on top of it, using `OpenKh.Patcher` from your OpenKH install. Before overwriting a file it saves the original, so switching seeds puts the base back first.

When you change mods, run a new Build (here or in the OpenKH Mods Manager). The launcher notices it and uses it as the new base.

## Building from source

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) and an OpenKH install, which provides `OpenKh.Patcher.dll`.

```powershell
dotnet publish ui\FastSeedUI.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:OpenKhApps="C:\path\to\OpenKH\Apps" -o out
dotnet publish src\FastSeed.csproj  -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:OpenKhApps="C:\path\to\OpenKH\Apps" -o out
```

`OpenKh.Patcher.dll` is not bundled: at runtime it is loaded from the user's own `OpenKH\Apps` folder.

## Credits

- [OpenKH](https://github.com/OpenKH/OpenKh): OpenKH Mods Manager, Panacea and the patcher this tool uses.
- [KH2 Randomizer](https://github.com/tommadness/KH2Randomizer) team: GoA ROM Edition and the setup guides.
- [Archipelago](https://github.com/ArchipelagoMW/Archipelago), JaredWeakStrike (APCompanion, AP_QOL), TopazTK (Archipelago Enablers).
- [Ionium Archipelago lobby](https://github.com/ionium-ap/Archipelago-lobby).

This project isn't affiliated with Square Enix, Disney, OpenKH or Archipelago.

## License

This project is a derivative work of [OpenKH](https://github.com/OpenKH/OpenKh) and, like OpenKH, is licensed under the [Apache License 2.0](LICENSE). See [NOTICE](NOTICE).

- The mod **Build** and installing mods from `.zip` / `.kh2pcpatch` / `.lua` are adapted from the OpenKH Mods Manager (`OpenKh.Tools.ModsManager/Services/ModsService.cs`), limited to Kingdom Hearts II. The changes are described in comments next to that code in `src/Engine.cs`.
- No OpenKH binaries are included in this repository or in the releases: `OpenKh.Patcher.dll` is loaded at runtime from your own OpenKH installation.
- "OpenKH" is the name of the OpenKH project; this launcher is not an official OpenKH product.