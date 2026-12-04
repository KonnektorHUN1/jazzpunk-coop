# Jazzpunk Co-op

**Online co-op for _Jazzpunk: Director's Cut_ — play the story together with friends, over Steam invites or by IP.**

An unofficial, free fan mod (a [BepInEx](https://github.com/BepInEx/BepInEx) plugin). Not affiliated with or endorsed
by Necrophone Games or Adult Swim Games. You need your own copy of Jazzpunk: Director's Cut on Steam.

**Website:** https://konnektorhun1.github.io/jazzpunk-coop/ · **Download:** [latest release](https://github.com/KonnektorHUN1/jazzpunk-coop/releases/latest)

> **Status: early alpha (0.4.0).** Everything below "Fully synced" passed automated tests with two real game clients,
> but the mod has **not yet been played by real people over the internet**. Expect bugs; please report them.

## Install (Windows)

1. Download `JazzpunkCoopInstaller.exe` from the [latest release](https://github.com/KonnektorHUN1/jazzpunk-coop/releases/latest).
2. Run it. It finds Jazzpunk in your Steam libraries (or click **Browse** and pick the `Jazzpunk` folder). Click **Install**.
3. Click **Launch from Steam** (or start Jazzpunk from Steam as usual).
4. In the game's main menu choose **Multiplayer**.

Every player needs the mod. **Uninstall** in the same installer puts the game folder back exactly as it was.
Windows SmartScreen may warn because the installer isn't code-signed: *More info → Run anyway*.

<details><summary>Manual install</summary>

1. Download [BepInEx 5.4.21 x86](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.21) (`BepInEx_x86_5.4.21.0.zip`,
   SHA-256 `f89f3f6b97e8f486ec8eeea489415d058233240fd6de79b3cbdd90e601fa6bbf`) and unzip it into `…\steamapps\common\Jazzpunk\windows\`.
2. Put `JazzpunkCoop.dll` (from the release, or `build/` in this repo) into `windows\BepInEx\plugins\`.
3. Start the game once, close it, and in `windows\BepInEx\config\BepInEx.cfg` set:
   ```
   [Preloader.Entrypoint]
   Assembly = Assembly-CSharp.dll
   Type = SteamManager
   Method = Awake
   ```
   (Jazzpunk runs on Unity 4.7.2, which crashes with BepInEx's default entrypoint.)
</details>

## How to play

In the main menu (or the pause menu in a level) choose **Multiplayer**:

- **Host Game** — start hosting, then **Invite Steam Friends** (Steam overlay, or pick a friend from the list in the
  menu). Friends accept the invite, or right-click you in Steam → **Join Game**. No IPs, no port forwarding.
- **Join by IP** — type the host's address and port (default **27960**). The host must forward that TCP port or you
  use a VPN (e.g. a LAN-style VPN).

The host decides the level: start or load a game after hosting and everyone follows. Players who join later get the
host's story progress. The Multiplayer page lists everyone in the session by Steam name. **F8** opens a small backup
menu. Settings: `windows\BepInEx\config\jazzpunk.coop.cfg`.

## What's synced

### ✅ Fully synced (passes automated two-client tests)
- **Seeing each other:** other players appear as the game's black, white-tie human with a name tag; positions match within 0.5 m (0.000 m once settled).
- **Levels:** the host chooses; everyone follows. A level exit taken by any player moves everyone (the host loads it).
- **Story progress from any player:** when anyone (host or client) advances the story — talks an NPC through a
  quest, uses an item on someone, finishes a gag — the game's own saved story state reaches everyone within a few
  seconds (4 levels tested, 0 differing story values; without it the host misses the client's progress).
- **Story progress on join:** a late joiner gets the host's save state (all 50 tested story values matched).
- **Host loads a save:** everyone re-syncs to it.
- **World interactions** (127 kinds of objects: doors, props, switches, many NPC gags): played on every player's game; 9/10 objects that visibly changed ended identical.
- **Hosting / joining from the game's own menu**, by IP; disconnect detection.
- **You can't walk through each other** — you get gently pushed apart (can be turned off: `[Player] Collision`).
- **Every level loads for everyone:** 13 story levels pass the two-player test; in the minigame levels (highway, koi
  pond, pizza, Subway Part Deux, tiki room) the client follows the host and each player plays their own minigame.
- **Fell out of the world?** You're put back next to a teammate after 5 s of falling.

### 🟡 Works, needs review by more players
- **Steam invites, Join Game and play over Steam P2P.** Lobby creation, Steam names and the friend list work on a real
  account; the full invite → join → play path ran only on a simulated Steam. First real sessions welcome.
- **Playing over the internet by IP** (only tested on one PC).
- **3–4 players** (designed for up to 4; tested with 2).
- **The grocery store level** (loads and the client follows, but the test bot saw no players there).

### 🟠 Buggy but works
- **Steam overlay** may not open in this old Direct3D 9 game; the menu then shows a friend list to invite from instead.
- **Ambient NPCs and idle animations** run on each player's own clock, so they're out of step between players (harmless).
- **Scripts with randomness** (e.g. the praying mantis): both games now start from the same random seed, but longer
  gags can still play out slightly differently per player.
- **Esc pause** pauses only your own game (the game itself treats "time stopped" as "menu open").
- When another player does a player-bound thing (see below), you get the *result* (door open, quest done), not the gag.
- Developer note: in tests a second game copy occasionally quit silently during startup (cause unknown).

### 🕺 By design
- Other players **slide** around without a walk animation — like every character in Jazzpunk.

### ⚪ Not tested yet
- A full playthrough of the story in co-op.
- Real two-account Steam sessions; real internet latency.
- Playing inside the minigames (they load for everyone; untested beyond that), Wedding Qake, the Flavour Nexus DLC content.
- Typing an address with a real keyboard in the Join by IP page (the bot fills it directly).

### ❌ Not synced
- **Player-bound interactions** (234 kinds: picking up items, giving items to NPCs, NPCs reacting to or chasing the
  player who used them) — only that player sees the gag play out. The story progress they cause *is* shared (above).
- **Inventories** — each player keeps their own items, and everyone can pick up their own copy of an item.
- **Sitting, riding the Tiki elevator or the koi train, pizza VR** — your own, not shared.
- **NPC movement / AI, physics objects** — each game simulates its own.
- **Minigames and Wedding Qake** (Wedding Qake keeps its own local split-screen mode).
- Settings, achievements, extras unlocks (stay per player).

## How it works

- **Loader:** BepInEx 5.4.21 x86 on the game's Unity 4.7.2 Mono runtime; the plugin hooks game code with HarmonyX.
- **Network:** host-authoritative. TCP for IP play; Steam P2P (old `ISteamNetworking` with relay) for Steam play, through
  a friends-only lobby under Jazzpunk's own app id using the game's own Steamworks.NET. 20 Hz player state, 1 s keep-alive.
- **Interactions:** every "use" in Jazzpunk goes through one method (`Player_Activate.Activate`). The mod sends it to
  everyone, but only for objects whose scripts don't act on the player who pressed the key. That split comes from a
  static census of all 370 interaction scripts (`tools-src/classify_activate.py`).
- **Story from anyone:** every 2 s each game asks every saveable script for its save values (in memory, nothing
  written); a value that changed and settled is sent and applied with the game's own `Load()` on just that script.
  Sitting, riding and held items are excluded (their `Load()` would act on the receiving player).
- **Story on join:** the host saves into a separate file with the game's own save system and sends it; joiners load it with the
  game's own load path (your real save slots are never touched).
- **Menu:** the "Multiplayer" item is drawn by the game's own menu code, so it looks and navigates like the rest.

## For developers

| Path | What |
|---|---|
| `src/JazzpunkCoop/` | The plugin (C# 7.3, .NET 3.5). `build.sh` compiles with the .NET SDK's Roslyn against the game's `Managed` DLLs; deterministic. |
| `build/JazzpunkCoop.dll` | Current build (SHA-256 in `games/jazzpunk/NOTES.md`, latest session). |
| `installer/` | The installer (WinForms, .NET Framework 4.8); `build_installer.sh` embeds the hash-checked BepInEx zip and the plugin. CLI: `--find`, `--install <dir>`, `--uninstall <dir>`. |
| `harness/` | Automated two-client tests (bots drive the real game): presence, interactions, level exits, late join, host load, story sync, collision, level sweep, menu, config, fake-Steam, names. |
| `tools-src/` | Interaction census and policy generator. |
| `games/jazzpunk/NOTES.md` | The full lab notebook: every test, failure and fix, with sources. |
| `docs/` | The website (GitHub Pages). |

Testing uses copies of the game whose company name in `jazzpunk_Data\mainData` is changed, so they never share the
real game's settings and saves (details in `NOTES.md`). Decompiled game code and game files are not in this repo.

Built by Claude agents following the [coop-anything playbook](https://github.com/cranebeaker/coop-anything);
AI agents continuing the work: read `CLAUDE.md`, then `games/jazzpunk/NOTES.md`.

Third-party: BepInEx, HarmonyX, MonoMod and Mono.Cecil (MIT), bundled in the installer with their license.
