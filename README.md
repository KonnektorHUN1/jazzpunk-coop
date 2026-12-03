# Jazzpunk: Director's Cut — co-op mod (work in progress)

A BepInEx plugin that adds online co-op to Jazzpunk: Director's Cut (Steam appid 250260, buildid 2159353,
Unity 4.7.2f1, Mono, 32-bit). Built by Claude agents following the
[coop-anything playbook](https://github.com/cranebeaker/coop-anything) (`AGENTS.md`).

**Not playable with friends yet.** Two copies of the game connect, see each other, share world interactions and level exits, and a
player who joins late gets the host's story progress. Shared items and internet play (Steam) are not done.

## For the next agent: start here

1. Read `games/jazzpunk/NOTES.md` top to bottom. It is the lab notebook: every test, failure, fix and
   source, with observations / derived / unknown kept apart. This README is only the summary.
2. Follow the playbook's ground rules (`AGENTS.md` in coop-anything): never touch the owner's real install
   or saves, ask before installs/downloads/publishing, verify before claiming, no game files in git.
3. The owner's machine-specific state (install path etc.) lives in `local/`, which is git-ignored and **not
   in this repo**. Recreate it on a new machine.

## What exists

| Path | What |
|---|---|
| `src/JazzpunkCoop/` | The plugin (C# 7.3, targets the game's own .NET 3.5 Mono). `build.sh` compiles with the .NET SDK's Roslyn against the game's `Managed` DLLs. |
| `build/JazzpunkCoop.dll` | Build of the current source (sha256 `2114ae8317ce2998270d7553e13edbf8d7a31777b3e31cb9048a891f81dc2289`; `build.sh` is deterministic, so a rebuild must match). |
| `install/BepInEx-entrypoint.txt` | The BepInEx config change Jazzpunk needs (default entrypoint crashes Unity 4). |
| `harness/` | Bot test scripts: `run_level.sh` (single client scene dump), `two_clients.sh` (presence), `interact_test.sh` (interaction sync), `exit_test.sh` (client-triggered level exit), `late_join_test.sh` (story snapshot on join), `host_load_test.sh`, `config_test.sh`, `mp_menu_test.sh` (Multiplayer in the game menu), `steam_fake_test.sh` (Steam path on a fake Steam); `launch_b.sh` starts client B with a retry. Checkers in Python. |
| `tools-src/` | `classify_activate.py` (static census of the 370 `Activate` receivers from decompiled code) and `gen_policy.py` (makes `Policy.cs`). |
| `games/jazzpunk/` | `NOTES.md` (everything), `activate_census.tsv` (class -> world/player/level policy). |

Not in the repo on purpose: game files, the two test copies, decompiled game code (`decomp/`, regenerate
with `ilspycmd -p`), downloads, test screenshots, `local/`.

## How it works (short)

- **Loader:** BepInEx 5.4.21 x86 with the entrypoint moved to `Assembly-CSharp.dll` `SteamManager.Awake`.
- **Transport:** TCP or Steam P2P (friends-only lobby, invites; `SteamLobby.cs`), host relays (`Net.cs`). Multiplayer entry in the game's own menu (`MultiplayerMenu.cs`). Config file + F8 menu (`Plugin.cs`, `Menu.cs`); bots use `-coopHost <port> [-coopBind <ip>]`, `-coopJoin <ip:port>`, `-coopName <name>`.
- **Presence:** 20 Hz position/yaw/pitch; remote players drawn as the game's basic black human NPC
  (mesh `polymsh2`, material `Human_NPC_01-human_white_tie_01`) harvested from the running game and cached in
  `BepInEx/cache/coop_human_model.bin` (`Puppet.cs`). Name tags.
- **Levels:** host-authoritative. Clients follow the host; any client level load becomes a request to the host (`LevelSync.cs`, untested).
- **Story on join:** the host saves into `coop_snapshot.txt` with the game's own save broadcast and sends it; the joiner loads it with the game's own load path, keeps its own inventory and steps aside (`Snapshot.cs`).
- **Interactions:** Harmony prefix on `Player_Activate.Activate` (the one choke point for "use"). Policy per
  object from the census: `world` replays on every peer, `player` stays local, `level` runs on the host (`Interactions.cs`, `Policy.cs`).
- **No focus pause:** vanilla opens the pause menu on window focus change; skipped during co-op.

## Playing (once a build is ready for friends)

Each player needs Jazzpunk: Director's Cut (Steam), BepInEx 5.4.21 x86 with the entrypoint change in
`install/BepInEx-entrypoint.txt`, and `JazzpunkCoop.dll` in `BepInEx/plugins/`. In the game's main menu (or the
pause menu) choose **Multiplayer**:
- **Host Game**, then **Invite Steam Friends** (Steam overlay or pick a friend from the list). Friends accept the
  Steam invite or use Join Game in the Steam friends list. The page lists everyone in the session by Steam name.
  *Inviting and joining between two real accounts is not tested yet.*
- or **Join by IP** (host's address and port, default 27960; the host must forward the port or use a VPN).
F8 opens a small debug menu with the same options. Settings live in `BepInEx/config/jazzpunk.coop.cfg`. No installer yet.

## Test setup (one PC, two clients)

1. Copy `<game dir>` to `test-install/` and `test-install-b/` (git-ignored).
2. In each copy's `windows\jazzpunk_Data\mainData`, replace the 16-byte company name `Necrophone Games`
   (offset 178368 on this build) with `CoopTest-A Games` / `CoopTest-B Games`. Without this the copies share
   the real game's registry PlayerPrefs and save folder. Keep `mainData.orig`.
3. Install BepInEx 5.4.21 x86 into each `windows\` folder, launch once, apply `install/BepInEx-entrypoint.txt`.
4. `sh src/JazzpunkCoop/build.sh <copy>/windows` then copy `out/JazzpunkCoop.dll` to each `BepInEx/plugins/`.
5. Run a harness script, e.g. `sh harness/two_clients.sh Russian_Consolate_D_01`.

## Results so far (automated, two real clients, loopback)

- Presence (`two_clients.sh`): **11/11** in Russian_Consolate_D_01 (model harvested) and Subway_Station_D_01 (model from cache); puppet position error 0.000 m after settling; screenshots checked by eye.
- Interactions (`interact_test.sh`, one object per receiver class, census v2): **44/44 delivered, 0 unresolved ids, 9/10 changed objects identical** on the client across five levels (ambient animation that already differed before use is excluded). Control run without replay: 0/3. The one miss is a script that uses `Random`. Census v2 (127 world / 234 player / 9 level) fixed a real bug where replays handed items (noodle bowl) to the wrong player. Details in `NOTES.md`.
- Level exit fired by a client (`exit_test.sh`): **6/6**, host loads it and both end up together.
- Story on late join (`late_join_test.sh`): **8/8**. Of 50 story keys the game reads back on load, 0 differ between host and late joiner (pigeon positions and keys vanilla never reloads are excluded). Control without the snapshot: 5 keys differ. Host loading a save mid-session (`host_load_test.sh`): 8/8, control 7 keys differ.
- Config file + F8 menu, joining by pressing Join (`config_test.sh`): 11/11.
- Multiplayer in the game's main menu, host and join by IP (`mp_menu_test.sh`): 11/11. Steam path on a fake Steam (UDP, fake SteamIDs; `steam_fake_test.sh`): late join 8/8, host loss detected in ~22 s. Real Steam (one account): lobby create/enter, Steam name in the player list, friend list, Stop Hosting all work; the overlay reported disabled when the exe is started directly (not via Steam); real invites/joins between two accounts **untested**.

## Next steps

1. Real two-account Steam test with a friend: invite, accept, Join Game, P2P play; check the overlay when launched from Steam.
2. Story sync on more levels; periodic or event-driven resync.
3. Player-bound interactions visible to others (items, NPCs reacting to the actor): NPC ownership by the host (playbook `actor-ownership.md`).
4. Randomness in replayed scripts (seed `Random` per object id); find why client B sometimes exits during startup (`launch_b.sh` retries it).
5. An installer (playbook `shipping-to-players.md`).
6. Give back to coop-anything: directory entry, `games/jazzpunk/README.md`, playbook fixes (Unity 4 BepInEx entrypoint; PlayerPrefs/save sharing between test copies; JazzTool-style player helpers in effect census).
