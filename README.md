# Jazzpunk: Director's Cut â€” co-op mod (work in progress)

A BepInEx plugin that adds online co-op to Jazzpunk: Director's Cut (Steam appid 250260, buildid 2159353,
Unity 4.7.2f1, Mono, 32-bit). Built by Claude agents following the
[coop-anything playbook](https://github.com/cranebeaker/coop-anything) (`AGENTS.md`).

**Not playable with friends yet.** Two copies of the game connect, see each other, and share most world
interactions; story progress, items and internet play (Steam) are not done.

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
| `build/JazzpunkCoop.dll` | Build of the current source (sha256 `2202187044bbb46040c2fe7aa82ee3f64d3aa4d9738064c3070c9aa24e49f419`). Includes `LevelSync.cs` and `-botExit`, which are **compiled but not yet tested**. |
| `install/BepInEx-entrypoint.txt` | The BepInEx config change Jazzpunk needs (default entrypoint crashes Unity 4). |
| `harness/` | Bot test scripts: `run_level.sh` (single client scene dump), `two_clients.sh` (presence), `interact_test.sh` (interaction sync), `exit_test.sh` (client-triggered level exit, not yet run). Checkers in Python. |
| `tools-src/` | `classify_activate.py` (static census of the 370 `Activate` receivers from decompiled code) and `gen_policy.py` (makes `Policy.cs`). |
| `games/jazzpunk/` | `NOTES.md` (everything), `activate_census.tsv` (class -> world/player/level policy). |

Not in the repo on purpose: game files, the two test copies, decompiled game code (`decomp/`, regenerate
with `ilspycmd -p`), downloads, test screenshots, `local/`.

## How it works (short)

- **Loader:** BepInEx 5.4.21 x86 with the entrypoint moved to `Assembly-CSharp.dll` `SteamManager.Awake`.
- **Transport:** plain TCP, host relays (`Net.cs`). `-coopHost <port> [-coopBind <ip>]`, `-coopJoin <ip:port>`, `-coopName <name>`.
- **Presence:** 20 Hz position/yaw/pitch; remote players drawn as the game's basic black human NPC
  (mesh `polymsh2`, material `Human_NPC_01-human_white_tie_01`) harvested from the running game and cached in
  `BepInEx/cache/coop_human_model.bin` (`Puppet.cs`). Name tags.
- **Levels:** host-authoritative. Clients follow the host; any client level load becomes a request to the host (`LevelSync.cs`, untested).
- **Interactions:** Harmony prefix on `Player_Activate.Activate` (the one choke point for "use"). Policy per
  object from the census: `world` replays on every peer, `player` stays local, `level` runs on the host (`Interactions.cs`, `Policy.cs`).
- **No focus pause:** vanilla opens the pause menu on window focus change; skipped during co-op.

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
- Interactions (`interact_test.sh`, one object per receiver class, six levels): **74/74 interactions delivered, 0 unresolved ids**; of the 34 objects that visibly changed on the host, **23 (68%) ended identical on the client**. Per level: consulate 6/7, Sushi Alley 5/10, Tiki Hotel 6/9, Wetworks 1/2, bachelor pad 5/6, Director level had no usable object. Every mismatched object did react on the client but ended in a different state (moving NPCs, fight scenes, butterflies) — likely timing/randomness, **not verified**. Table and object list in `NOTES.md`.

## Next steps

1. Investigate the 11 mismatched objects (listed in `NOTES.md`): timing of the fingerprint vs real desync (randomness, effects reading the local player). Run the `-coopNoReplay` control.
2. Run `exit_test.sh` for the client level-exit forwarding.
3. Story state on join / level change: host `NecroTool.BroadcastAll("Save")` into a temp ES2 file, send it, client loads + `BroadcastAll("Load")`.
4. `player`-policy effects (items, NPC reactions) visible to others.
5. Steam P2P / invites instead of raw TCP; then an installer (playbook `shipping-to-players.md`).
6. Give back to coop-anything: directory entry, `games/jazzpunk/README.md`, playbook fixes (Unity 4 BepInEx entrypoint; PlayerPrefs/save sharing between test copies).
