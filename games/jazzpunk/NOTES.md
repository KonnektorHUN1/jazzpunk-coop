# Jazzpunk: Director's Cut — co-op notes

## Phase 0: Triage (2026-11-30)

### Observations (checked on the owner's install)
- Store: Steam, appid `250260`, name "Jazzpunk: Director's Cut", buildid `2159353`, size on disk ~2.9 GB.
- Layout: `<game dir>\windows\jazzpunk.exe` plus `<game dir>\windows-flavourNexus\` (`FNDLC.txt`, `sharedassetsFN.assets`; the "Flavour Nexus" DLC content).
- `jazzpunk.exe` SHA-256 `cdf38de9bf3df435255f42577eb53f0f9e2e20a11814cba51500669e959f06ab`, PE machine `0x14c` (32-bit x86).
- Engine: Unity `4.7.2f1` (string in `jazzpunk_Data\mainData`), Mono scripting (`jazzpunk_Data\Managed\Assembly-CSharp.dll`, also `Assembly-UnityScript.dll`, `Boo.Lang.dll`).
- Third-party libs in `Managed`: `ES2.dll` (Easy Save 2 — save system), `SteamworksManaged.dll` + `Plugins\CSteamworks.dll` (Steamworks.NET-style wrapper), `poly2tri.dll`, `Elixis.dll`, PS4 Sony libs (leftovers from the PS4 port).
- 27 `levelN` scene files.
- Names found in `Assembly-CSharp.dll`: `WeddingQuake`, `WeddingQuakeLauncher`, `WeddingQuakeControl`, `SplitScreen`, `MultiplayerOptions`, `FlavourNexus`, and Unity legacy networking types (`NetworkView`, `NetworkPlayer`, `NetworkPeerType`, `NetworkConnectionError`). Whether that legacy-networking code is actually used: unknown.
- DIRECTORY.md / games/ in cranebeaker/coop-anything: no Jazzpunk entry. Web search: no Jazzpunk co-op mod found.

### Derived
- Unity 4 + Mono => BepInEx 5 (x86) + HarmonyX is the probable loader route; plugins must target .NET 3.5 (Unity 4 Mono profile). Not yet tested.
- Wedding Qake has a 4-player split-screen mode (announced for the PS4 Director's Cut). If the PC build exposes it, Steam Remote Play Together gives online play of that mode with zero modding. Not yet tested.

### Unknown
- Whether Unity legacy networking (RakNet) still works in this build and is used by anything.
- Whether BepInEx 5 loads on this exact build.
- How the story/levels/saves (ES2) are structured.

## Phase 2: Workspace (2026-11-30)
- Test copy: `test-install/` (full copy of `<game dir>`, exe SHA-256 matches). Owner install untouched.
- Downloads (pinned, hash-checked against GitHub's release digest):
  - `BepInEx_win_x86_5.4.23.6.zip` sha256 `a4024dafaca5d3784097e34b3c2921415030c0b461e52f30053ed8914be9622d` ✔
- Decompiler: `ilspycmd 9.1.0.7988` (ICSharpCode, nuget.org) installed with `--tool-path tools/ilspy`.

### Test: BepInEx 5.4.23.6 x86 on Unity 4.7.2f1 — FAILED (observation)
- With `winhttp.dll` (Doorstop) present: Unity logs `Loading ...\UnityEngine.dll into Unity Child Domain`, then `Crash!!!`. No `BepInEx\LogOutput.log` is written. Log kept at `test-install/output_log_bepinex_crash.txt`.
- Same copy with `winhttp.dll` renamed to `winhttp.dll.off`: game loads all assemblies and runs. So the crash is caused by BepInEx/Doorstop, not by the copy.
- **Contradiction with playbook** (`engine-families.md` says Unity games are easy targets via BepInEx): not true out of the box for this Unity 4.7.2 build. Stopped here per ground rule 6.
- Candidate fixes (untested): older BepInEx 5.4.21 (Doorstop 3) ; Doorstop debug/`dll_search_path_override` ; skip BepInEx and inject a loader call into `Assembly-CSharp.dll` of the test copy with Mono.Cecil.

## Phase 3: Understand (started 2026-11-30)
Decompiled to `decomp/` (git-ignored): Assembly-CSharp 1846 files, -firstpass 409, Assembly-UnityScript 109.

### Observations
- Only real networking code: `SonyNpSession.cs` / `SonyNpMain.cs` (Unity legacy `Network.InitializeServer` / `Network.Connect`) — PS4 SDK sample code, not used by gameplay as far as seen so far.
- `WeddingQuakeControl.SetUserPlayersNum(int)` handles 1–4 user players; `PlayerNumChosen()` adds `_player2Trans`... to `_playersList`. Local split-screen exists in the PC code. Whether the PC menu exposes it: unknown.
- Player classes: `PlayerController`, `FPSInputController`, `HighwayPlayerController`.
- Saves: Easy Save 2 (`ES2.Save` x9, `ES2.Load` x6 call sites). Levels change via `Application.LoadLevel` (40 sites) and `LoadLevelAdditive` (4).

## Phase 2b: Loader working (2026-11-30)

### Test: BepInEx 5.4.21 x86 with default entrypoint — FAILED (observation)
- Download: `BepInEx_x86_5.4.21.0.zip` from the official GitHub release v5.4.21. GitHub publishes **no digest** for this older release; size 634359 bytes matches the API listing. SHA-256 recorded on first download (trust-on-first-use, pin from now on): `f89f3f6b97e8f486ec8eeea489415d058233240fd6de79b3cbdd90e601fa6bbf`.
- The preloader runs (writes `BepInEx.cfg`, `cache/harmony_interop_cache.dat`), then Unity crashes at `Loading ...\UnityEngine.dll into Unity Child Domain`: `mono.dll caused an Access Violation (0xc0000005)`, read from `0x0000000c`.
- Cause (derived): the default entrypoint patches `UnityEngine.dll` (`Application..cctor`) in memory; Unity 4.7.2's Mono crashes loading the patched `UnityEngine.dll` into its child domain.

### Fix that works (observation, 3 test launches)
In `BepInEx\config\BepInEx.cfg`, section `[Preloader.Entrypoint]`:
```
Assembly = Assembly-CSharp.dll
Type = SteamManager
Method = Awake
```
Log: `Patching [Assembly-CSharp] with [BepInEx.Chainloader]` -> `Chainloader startup complete`; game keeps running. (One harmless warning: HarmonyX can't find `Application.isBatchMode`, which Unity 4 lacks.)
Not yet tested: whether this entrypoint also works with 5.4.23.6. `SteamManager.Awake` runs only when Steam is reachable — offline behaviour unknown.

### Test plugin `src/JazzpunkCoopProbe` (observation)
- Built with the .NET SDK's Roslyn (`csc.dll`) against the game's own `mscorlib`/`UnityEngine` (`-nostdlib`, C# 7.3); MSBuild `net35` needs a targeting pack we don't have. See `build.sh`.
- Log: `PROBE loaded, patches applied`, `PROBE Harmony postfix: MainMenu.Start ran`, `PROBE tick level=intro`. So BepInEx plugins + HarmonyX postfixes work on this build.
- Unity pauses when the window is unfocused: 1 tick in 45 s. With `Application.runInBackground = true` in the plugin: 8 ticks in 40 s. Co-op needs this on.
- First scene name: `intro`. `PlayerController.Start` patch not yet exercised (never left the menu).

### Proposed playbook fix (for the PR)
`engine-families.md`, Unity row: on Unity 4.x (seen on 4.7.2f1, Jazzpunk) BepInEx 5's default entrypoint (`UnityEngine.dll` `Application..cctor`) crashes Mono when Unity loads the patched `UnityEngine.dll` into its child domain; set `[Preloader.Entrypoint]` to an early game `MonoBehaviour` in `Assembly-CSharp.dll` (here `SteamManager.Awake`). Build plugins with Roslyn `-nostdlib` against the game's `Managed` DLLs if no net35 targeting pack is installed.

## Next
1. Bot step: from the plugin, load a story level directly (`Application.LoadLevel`) to reach `PlayerController` without driving the menu; dump the scene's interactables/triggers.
2. Map story state: ES2 save keys, level-transition calls, joke/trigger scripts.
3. Choose networking (playbook: networking-steam-spacewar.md vs plain TCP/UDP for LAN tests) and a design doc.

## Phase 2c: Test-copy isolation (2026-11-30) — IMPORTANT
### Observations
- PlayerPrefs (settings, some progress flags like `BlockbastardGotTape_*`, `catDamageNum`, `WQMarriageCount`) go to `HKCU\Software\Necrophone Games\Jazzpunk: Director's Cut`.
- ES2 saves go to `%USERPROFILE%\AppData\LocalLow\Necrophone Games\Jazzpunk_ Director_s Cut` (Unity `persistentDataPath`; folder was created 2026-11-30 11:26 by our first test launch and is empty, so the owner had no local saves there).
- **Both are shared by the test copy and the real install**: our first launches wrote to that registry key. Values there look like defaults (sensitivity, cInput bindings, resolution); nothing was deleted.
### Fix (verified)
Rename the company name in the test copy's `jazzpunk_Data\mainData` (same length, offset 178368 on this build, preceded by u32 length `0x10`): `Necrophone Games` -> `CoopTest-A Games`. Backup `mainData.orig` (sha256 `ecbd7de9…a11d`), patched `f1db96b6…15a5`. After launch: writes go to `HKCU\Software\CoopTest-A Games\...` and `LocalLow\CoopTest_A Games`. A second test copy for two-client tests uses `CoopTest-B Games`.
Playbook note: any Unity game — check PlayerPrefs/persistentDataPath sharing before the first test launch, not after.

## Phase 3: Understand — levels and story state (2026-11-30)

### Build scenes (from `mainData`, index order)
0 intro, 1 Subway_Station_D_01, 2 Russian_Consolate_D_01, 3 koi_pond_03, 4 Subway_Part_Deux, 5 Sushi_Alley_02g, 6 Temple_01, 7 Subway_Part_Trois, 8 tiki_hotel_2, 9 Wetworks_03, 10 tiki_hotel_night_1, 11 travel_map, 12 Subway_Part_Quatre, 13 bachelor_pad_02, 14 pizza, 15 WeddingQuake, 16 Director_Intestines_01, 17 beatUpCar, 18 tiki_hotel_room_separated_1, 19 highway, 20 WQBachelorPad, 21 WQChapel, 22 WQSushi, 23 WQTiki, 24 WQCyberpunk, 26 groceryStore, 27 groceryStoreMain.

### Bot: `src/JazzpunkCoopProbe` + `harness/run_level.sh` (observation)
`jazzpunk.exe -probeLevel <scene> -probeDump -probeQuit` loads the scene 3 s after the main menu, waits 8 s, writes `BepInEx/probe/<scene>.txt` (player, script census, trigger colliders, path-duplicate count) and quits. 17/18 story scenes: OK. `groceryStoreMain` redirects straight to `tiki_hotel_night_1` (sub-area); probe now refuses to dump a redirected scene.
Pitfall: BepInEx's disk log is not flushed when `Application.Quit` runs soon after a write — check output files, not the log tail.

| scene | player | triggers | transforms | duplicate paths |
|---|---|---|---|---|
| Subway_Station_D_01 | yes | 5 | 200 | 10 |
| Russian_Consolate_D_01 | yes | 81 | 1393 | 303 |
| Sushi_Alley_02g | yes | 113 | 3803 | 1689 |
| Temple_01 | yes | 3 | 275 | 12 |
| tiki_hotel_2 | yes | 60 | 2459 | 832 |
| Wetworks_03 | yes | 42 | 2241 | 1876 |
| tiki_hotel_night_1 | yes | 41 | 25604 | 24389 |
| bachelor_pad_02 | yes | 256 | 77200 | 75127 |
| Director_Intestines_01 | yes | 19 | 326 | 14 |
| beatUpCar | yes | 8 | 186 | 9 |
| Subway_Part_Trois / _Quatre, travel_map | yes | 0 / 7 / 0 | | |
| highway, koi_pond_03, pizza, Subway_Part_Deux | no `PlayerController` | | | |
(`highway` uses `HighwayPlayerController`; pizza and Subway_Part_Deux are loaded additively by other scenes; koi_pond is a minigame.)

### How the game works (for co-op) — observations from decompiled code
- **Interaction choke point:** `Player_Activate.Activate()` raycasts from the camera and does `hit.gameObject.SendMessage("Activate", transform)`. Every "use" goes through here.
- **Level exits:** `Trigger_Level` (`OnTriggerEnter` / `ForceTrigger` -> `Invoke("LoadLevel")` -> `Application.LoadLevel(_levelStr)`), 40 `LoadLevel` call sites overall.
- **Saves:** `NecroTool.BroadcastAll("Save")` (from `MainMenu`, `ConsoleModes`) sends `Save` to every root object; 35 classes implement `Save()`/`Load()` and write tagged keys via `PSSaveLoad` into one ES2 file (`LoadMenu._loadFileStr`, files `saveGame_<n>`). Load = load the level, then `BroadcastAll("Load")`. `PlayerController.Save` stores `myPos`/`myAngles`/`myPar` and calls `ItemManager.EZSave` (held items).
- **Inventory:** `ItemManager` (static; `MainCamChildren`, `activeItemStr`), `MissionItem`.
- **Paths are not unique:** up to 97% duplicate transform paths (bachelor_pad_02). An object-id scheme needs sibling indices (or a scene-load-order index), not names alone — the Firewatch lesson again.

### Derived design sketch (not built)
- Host-authoritative, 2+ players, host picks the level; clients follow `LoadLevel`.
- Join/level change: host does `BroadcastAll("Save")` into a temp ES2 file, sends bytes; client loads level + `BroadcastAll("Load")` from it (same as Firewatch's `vgSaveManager.Load` snapshot).
- Players: 20 Hz transform sync; remote players drawn as a puppet.
- Interactions: Harmony prefix on `Player_Activate.Activate` -> send target id; peers `SendMessage("Activate")` on the same object. Which interactions are safe to replay on both sides vs host-only: unknown, needs a per-class census.
- Transport: TCP/UDP on LAN for tests first; Steam P2P (game's own Steamworks) later, see playbook networking-steam-spacewar.md.

## Next
1. Id scheme with sibling indices + test that ids resolve identically on two clients for all 17 scenes.
2. Second test copy (`CoopTest-B`), two-client launcher, minimal TCP channel; sync player transforms; bot test: A moves, B sees puppet within tolerance.
3. Census of `Activate` receivers by class.

## Phase 5: Networking v0 — player presence (2026-11-30)

### Built (`src/JazzpunkCoop`, plugin `jazzpunk.coop` 0.1.0)
- `Net.cs`: thread-based TCP (.NET 3.5), frames `[u16 len][u8 type][payload]`, host relays. Types: Hello, Welcome, State, Level, Leave, Names.
- `Coop.cs`: `-coopHost <port> [-coopBind <ip>]` / `-coopJoin <ip:port>`, `-coopName <n>`. Host-authoritative level: host broadcasts `Level` on every `OnLevelWasLoaded`; clients `Application.LoadLevel` the host's level once `MainMenu.Start` has run. 20 Hz `State` (level, pos, yaw, cam pitch); host only relays a client's own id.
- `Puppet.cs`: remote players are the game's basic black human NPC — mesh `polymsh2` (376 verts), material `Human_NPC_01-human_white_tie_01` (shader `Self-Illumin/Diffuse`, texture `tie_large_01`); the most common NPC (40 in Russian_Consolate_D_01). Harvested from the running scene into a `DontDestroyOnLoad` template; also written to `BepInEx/cache/coop_human_model.bin` (mesh arrays readable; texture copied through a RenderTexture because it isn't CPU-readable) so levels without that NPC (e.g. Subway_Station_D_01) still show it. Feet aligned via the local `CharacterController` (mesh bottom -1.087, feet -1.0). Fallback: black capsule. Name tag via built-in Arial TextMesh. No collider (players pass through each other).
- Harmony prefix skips `PlayerController.OnApplicationFocus` during co-op: vanilla opens the pause menu (`timeScale = 0`) on any focus change, which froze the unfocused client.
- `Bot.cs`: `-botWalk <t>`, `-botReport <file>`, `-botShot <t> <file>`, `-botQuitAfter <t>`.

### QA (automated, two real clients on one PC, loopback)
`harness/two_clients.sh <level> [outdir]` + `harness/check_two_clients.py`. A hosts and loads the level, B joins from the main menu, A walks a 4 m square, both report once a second, both screenshot the other player.
```
Russian_Consolate_D_01 (model harvested): SUMMARY 11/11 passed   (A's puppet on B: d=0.000 m; B on A: d=0.000 m; B saw A move span 5.3 m)
Subway_Station_D_01   (model from cache): SUMMARY 11/11 passed
```
Screenshots checked by eye: the black white-tie human, upright, on the floor, correct name tag.
Earlier failures and fixes: walk stalled at `Time.deltaTime == 0` (focus pause, above); client saw host as "player 0" (host now sends `Names`); bot camera inside a wall in the subway (bot now shoots from the observer's side).

### Not done / known gaps (honest list)
- No interaction sync (`Player_Activate.Activate`), no story/save snapshot on join, no item/inventory sync.
- A client that walks into a `Trigger_Level` loads another level, then is pulled straight back to the host's level (follow loop). Needs: block client level exits, or forward them to the host.
- Pressing Esc still pauses only that player's game.
- No walk animation (the NPC mesh is a rigid single mesh; NPCs bob via scripts like `NodTalker` — unchecked).
- Plain TCP, no auth, no NAT traversal: LAN or port-forwarding only. Steam P2P not started.
- Only tested with 2 players on one PC; 3–4 players and real network latency untested.

## Phase 5b: Interaction sync (2026-11-30)

### Design (built)
- **Hook:** Harmony prefix on `Player_Activate.Activate` repeats the vanilla raycast (camera pos/forward, `_rayDistNum` 2.7 m) and passes the hit object to `Interactions.Local`. Skipped in Wedding Qake levels (`WQ*`) and for the magazine/logo special cases.
- **Policy per object** = most restrictive policy of the scripts on it that receive `Activate`, from a static census (`tools-src/classify_activate.py` -> `games/jazzpunk/activate_census.tsv` -> generated `Policy.cs`). It follows `Activate()` and same-class calls/`Invoke`s and flags level loads, items/camera/player access. 370 receiver classes: **229 world, 133 player, 8 level**. This is static and approximate (a guess per class, to be corrected by tests).
  - `world`: actor runs it locally and sends `Interact(actor, id, pos)`; host relays; every other peer does `SendMessage("Activate")` on the resolved object.
  - `player`: actor only (items attach to the actor's camera, NPCs read the actor's held item, etc.). Others don't see the effect yet.
  - `level`: on a client, not run locally; forwarded to the host which runs it (so the host's level change moves everyone).
- **Object ids:** `name[k]` segments, k = index among same-named siblings; roots ordered by (name, position at level load). Ids carry the world position; the resolver checks the path result is within 1 m and otherwise takes the nearest same-named object within 1 m.
- **Level changes from clients:** Harmony prefixes on `Application.LoadLevel(string)` and `(int)`: on a client, loading any level other than the host's becomes `LevelRequest` to the host; the host loads it and clients follow. Covers `Trigger_Level` and the ~40 scripted call sites in one place. Client "back to menu" is blocked (client stays with the host). Build index -> name table is hard-coded from `mainData` (Unity 4 has no API for it).
- No arbitration yet: two players toggling the same object at the same moment can desync.

### QA method
`harness/interact_test.sh <level> <n>`: host bot picks up to n `world` objects with colliders, one per receiver class, uses each through `Interactions.Local` (the same path as a key press, minus the raycast), 2.5 s apart. Both clients fingerprint each used object's subtree (active, renderer/collider/script enabled, local pos 0.1 m, rot 10°) before and after; `check_interactions.py` compares. `-coopNoReplay` on B is the control run (receive, don't apply).
First run (consulate, alphabetical pick, 15 objects): 5/5 checks, 4/4 changed objects matched — but mostly one domino line of NPCs; switched to one object per class.

### Interaction sync results — six levels, one object per receiver class (2026-11-30)
Build: plugin before `LevelSync.cs` (the installed DLL during this run). 0 unresolved ids and 100% delivery everywhere.

| level | used | delivered | changed on A | identical on B | checks |
|---|---|---|---|---|---|
| Russian_Consolate_D_01 | 18 | 18/18 | 7 | 6/7 (86%) | 5/5 |
| Sushi_Alley_02g | 18 | 18/18 | 10 | 5/10 (50%) | 4/5 |
| tiki_hotel_2 | 17 | 17/17 | 9 | 6/9 (67%) | 4/5 |
| Wetworks_03 | 7 | 7/7 | 2 | 1/2 (50%) | 4/5 |
| bachelor_pad_02 | 13 | 13/13 | 6 | 5/6 (83%) | 5/5 (clients killed at timeout after the checkpoint) |
| Director_Intestines_01 | 1 | 1/1 | 0 | — | 3/5 (only one world object with a collider; it had no visible effect) |
| **total** | 74 | 74/74 | 34 | 23/34 (68%) | |

**Mismatched objects (observation)** — all of them *did* change on B too (`changedB=True`), but ended in a different state:
- Russian_Consolate_D_01: `People/person_windowwasher_01` (AI_Washer)
- Sushi_Alley_02g: `Animals/BowerBirdPie` (BowerFemale), `EatingSystem/noodleBowl` (NoodleBowl), `People/person_cowboy_chaser` (AI_Cowboy), `Props/KnifeJogger/person_chief_police` (AI_ChiefOfPolice), `Props/MantisLemonaid/Mantis` (PrayingMantis)
- tiki_hotel_2: `CommonProps/FightScene/Mantis` (PrayingMantis, BattleSpider), `CommonProps/FightScene/spider` (BattleSpider), `People/bartenderWetBar` (TikiCyborg, AI_Bartender2)
- Wetworks_03: `GagContainer/bugSystem` (WetworkButterflyControl)
- bachelor_pad_02: `Pad/PillowFight/person_pillowWoman` (PillowFightWoman)

**Guess (not verified):** these are moving or long-running effects (walking/chasing NPCs, fight scenes, butterflies, eating) that were still in progress or random at fingerprint time, so A and B were sampled at different points; the fingerprint compares exact pose. Could also be real divergence (randomness in the scripts, or effects that read the local player). Next: re-fingerprint B after the same delay since *its* replay as A had since its use, run the `-coopNoReplay` control, and read these classes' `Activate` code for `Random`.

Untested: `LevelSync.cs` (client level loads forwarded to host) and `harness/exit_test.sh`.

## Session 2026-12-03

### Client level exits (observation)
`harness/exit_test.sh Subway_Station_D_01`, build with `LevelSync.cs`: **6/6**. B fired `Triggers[0]/Trigger_Level[0]` (-> Russian_Consolate_D_01); B logged "client asked host to load", A logged "host loads ... for player 1"; both ended in Russian_Consolate_D_01; B was never in a level A wasn't in.

### Why 11 objects mismatched (observation, from fingerprint diffs: `harness/diff_sigs.py`)
- **6 of 11 already differed before the interaction** (A.before != B.before): window washer, bower bird, tiki fight mantis + spider, bartender, butterflies. Ambient idle animations run on separate clocks because B loads the level ~15 s after A. Not caused by sync. The checker now excludes these and prints them as "ambient".
- **5 diverged after**: NoodleBowl, AI_Cowboy, AI_ChiefOfPolice, PrayingMantis (lemonade), PillowFightWoman. Reading their code:
  - `NoodleBowl.EatNoodles`: `transform.parent = JazzTool.GetPlayerCamTrans()` -> replay puts the bowl in the *replaying* player's hand. Real co-op bug.
  - `AI_Cowboy`: `_playerTrans = JazzTool.GetPlayerTrans()` in Start; `Update` chases it after Activate sets a flag -> on B it chases B.
  - `AI_ChiefOfPolice`, `PillowFightWoman`: cache the player, lock/unlock the player, use `Random`.
  - `PrayingMantis`: `Random.Range` timings.
- **Root cause in the census:** v1 did not know `JazzTool.GetPlayer*()` (the game's own local-player helpers) and, because of a shell-quoting bug, did not follow `Invoke("X")` / `SendMessage("X")` / iTween `"oncomplete"` targets.

### Census v2 (`tools-src/classify_activate.py`, rewritten)
- Follows Invoke/SendMessage/BroadcastMessage/StartCoroutine and iTween `oncomplete/onupdate/onstart` names.
- `player` flag also for `JazzTool.GetPlayer|PlayerTrans|PlayerCamObj|PlayerCamTrans|CarryCam*|HighestCam|Item(`, `"LockPlayer`/`"UnlockPlayer` messages.
- Player references cached in fields (any `x = JazzTool.GetPlayer...(` / `GameObject.Find("/Player...")` / `Camera.main`) count when used from Activate's call graph (`player`) or from any method other than Start/Awake/OnEnable (`player-later`, e.g. Update chasing).
- New informational flag `random` (`Random.`): replays but may diverge.
- Result: **127 world, 234 player, 9 level** (v1: 229 / 133 / 8). Much more conservative: fewer interactions shared, but none should hand an effect to the wrong player. Visible cost: many NPC conversations are now actor-only.
- `--debug <Class>` prints followed methods and cached fields.

### Build
`build.sh` now passes `-deterministic+`; two builds give the same hash.

### Pitfall
Writing Python through a bash heredoc turned `\b` into a literal backspace (0x08) twice. Write tool files, or check with `grep -c $'\x08'`.

### Results with census v2 (build sha256 `9524d55c2d1731132415a4d636a129cf5db7cf120b0801109b2e70fb8ac560e2`, deterministic)
Checker v2: objects that differed between clients *before* use are reported as ambient and excluded.

| run | delivered | unresolved | changed on A (non-ambient) | identical on B | ambient excluded |
|---|---|---|---|---|---|
| Russian_Consolate_D_01 | 10/10 | 0 | 2 | 2/2 | 0 |
| Sushi_Alley_02g | 12/12 | 0 | 3 | 2/3 | 1 |
| tiki_hotel_2 | 11/11 | 0 | 3 | 3/3 | 1 |
| Wetworks_03 (rerun) | 6/6 | 0 | 0 | — | 2 |
| bachelor_pad_02 | 5/5 | 0 | 2 | 2/2 | 0 |
| **total** | 44/44 | 0 | 10 | **9/10** | 4 |
| control: Sushi_Alley_02g with `-coopNoReplay` on B | 12/12 | 0 | 3 | **0/3** | 1 |

- The control shows the matches come from the replay, not from both games doing the same thing on their own.
- Remaining mismatch: `Props/MantisLemonaid/Mantis` (PrayingMantis, flag `random`): iTween helper count and a 10° torso angle differ. Randomness in replayed scripts is a known limit (idea, untested: seed `UnityEngine.Random` from the object id on every peer right before `Activate`; only helps random calls made immediately).
- Regression: presence `two_clients.sh` 11/11, level exit `exit_test.sh` 6/6.
- Flake (observation, cause unknown): in the first Wetworks_03 run B never joined (host logged no join, no B report); the harness timed out. Rerun joined normally. Logs were overwritten by later runs. TODO: keep per-run copies of B's Unity `output_log.txt` and make the checker report "B never joined" explicitly.
- Cost of census v2: fewer shared interactions (127 world classes). Player-bound effects (items, NPCs reacting to the actor, chases) are actor-only until NPC ownership sync exists (playbook `actor-ownership.md`).

## Phase 5c: Story sync on join (2026-12-03)

### How the game saves and loads (observation, decompiled code)
- Save: `MainMenu.SaveGame` -> `PSSaveLoad.Save(level, "savedLevelStr")`, `"gameTimestamp"`, then `NecroTool.BroadcastAll("Save")`. Each saveable script writes tagged keys via `PSSaveLoad.Save(object, string)` -> `ES2.Save(value, LoadMenu._loadFileStr + "?tag=" + key)`. `ConsoleModes.SaveGame(file)` shows the pattern for saving into another file (swap `_loadFileStr`, restore).
- Load: `LoadMenu.LoadFile(file)` reads `savedLevelStr`, sets `_fileLoadingStr`, `Application.LoadLevel`; `LoadMenu.OnLevelWasLoaded` swaps `_loadFileStr` and does `BroadcastAll("Load")`.
- 35 classes implement `Save()`; most are player-bound for interactions (items, doors, phones), so the snapshot is what carries them.
- **Vanilla gaps:** some keys are saved but never read back by the game itself, e.g. `CartridgeItem` has `Save()` but no `Load()` (`cartridgePickedUp`), `AI_PigeonMan.Load` restores `pigeonManComplete` but not `pigeonManSaid`. A normal single-player save/load loses these too.

### Design (built, `Snapshot.cs`)
- Host: delete then write `coop_snapshot.txt` in `persistentDataPath` (never the player's slots) exactly like `SaveGame`; send it in 30 KB chunks (`MsgType.Snapshot`). Sent to a joining client right after `Welcome` (Welcome now carries `snapshotComing`), and to everyone 3 s after the host loads a save (`LoadMenu.LoadFile` prefix).
- Client: holds the file as pending until `MainMenu.Start` ran, then applies: if already in that level, in-place (`_loadFileStr` swap + `BroadcastAll("Load")`); else `LoadMenu.LoadFile("coop_snapshot.txt")` with `LevelSync.AllowLocalLoad`. The follow-the-host loop waits while a snapshot is expected or being applied.
- Client keeps its own inventory: `ItemManager.EZLoad` skipped while applying. Position comes from the host's save (`myPos`), so the client then steps 1.6 m behind/beside the host if within 1 m.
- QA hooks: `-coopNoSnapshot` (control), `PSSaveLoad.Save` capture into a verify dump (`coop_verify.txt`), and `PSSaveLoad.Exists/Load*` prefixes record which keys the game reads while applying.

### QA method: `harness/late_join_test.sh` + `check_late_join.py`
A hosts Russian_Consolate_D_01 and uses up to 10 objects whose scripts have both `Activate` and `Save` (`-botStory`); B starts 75 s later. 6 s after B applied the snapshot, both run the game's Save into a verify file and log every key/value, twice 3 s apart. Compared: keys the game reads back on load, minus player keys (`myPos`, `myAngles`, `myPar`, items, timestamp) and minus ambient keys (changed between the two dumps).

### First run (before the loaded-keys / ambient filter)
Snapshot 3164 bytes, applied by loading the level from it; client kept its inventory and stepped aside 1.61 m. 57/73 keys equal. The 16 differences: `cartridgePickedUp` and `pigeonManSaid` (never read back by vanilla Load, see above) and 14 `rusPigeon*` positions/rotations (flying pigeons). This is why the checker now restricts to read-back, non-ambient keys.

### Results (build sha256 `9ff5923980d2d5747ebd5c7ef50632515be39f73aaa3cee6cd9d7a95d9efef0e`)
| run | result |
|---|---|
| `late_join_test.sh` Russian_Consolate_D_01 | **8/8**. 73 story keys saved; 50 are read back by the game's own Load; 14 ambient (pigeons); **0 of 50 differ** between host and late joiner. Client kept own inventory, stood 1.61 m from host. |
| control, B with `-coopNoSnapshot` | 5/5: B differs from A in 5 keys — `froggerFrog_talkCountNum`, `froggerItem_usedBln`, `pigeonManComplete` (read back by Load, carried by the snapshot in the real run) and `cartridgePickedUp`, `pigeonManSaid` (never read back by vanilla). |
| regression `two_clients.sh` / `exit_test.sh` | 11/11, 6/6 |

Keys saved but never read back by vanilla Load in this level (not compared, also lost by a normal save/load): cartridgeEjected, cartridgePickedUp, cerealAngles, cerealPos, pigeonManSaid, pizzaLaptopPrevPlayerPos/Rot, rusPigeon* (pigeons).

### Not done / limits
- Only tested on one level, one late join. Host loading a save mid-session (resend to all) is built but **untested**.
- Story state between joins is still carried only by interaction replay + level follow; no periodic resync. A client that misses something (player-bound interaction by the other player) diverges until the next snapshot.
- Client inventory is its own; items the story needs that only the host picked up are not shared.
- Snapshot also overwrites client-side state the client changed itself (it is a full host-authoritative load).

## Session 2026-12-03 (later): host-loads-save, config, menu

### Host loads a save mid-session (observation)
`harness/host_load_test.sh`: B joins early (join snapshot = fresh level), A uses 10 saveable objects, saves (`ConsoleModes.SaveGame("cooptest")`, in the A test copy's own save folder), then loads it. The `LoadMenu.LoadFile` prefix flags it; 3 s after the level is up the host sends snapshot 2 to all; B applies it **in place**. First run: **8/8, 0 of 50 read-back keys differ**.

### Config + in-game menu (built, `Plugin.cs`, `Menu.cs`)
- `BepInEx/config/jazzpunk.coop.cfg`: `[Network] Mode = Off|Host|Join`, `HostAddress`, `Port` (27960), `Bind` (empty = all interfaces); `[Player] Name`; `[UI] MenuKey` (F8). `-coop*` command-line args override (bots), `-coopOff` forces off.
- F8 menu: status, name/address/port fields, Host / Join / Disconnect; values saved back to the config. `Coop.StartHost/StartJoin/Stop` can now be called at runtime.
- `harness/config_test.sh`: no `-coop` args; A hosts from config on port 27961; B starts Off and joins via the menu's Join code path (`-botMenuJoin`); presence checks **11/11**; B's config afterwards holds `Name = Bob`, `HostAddress = 127.0.0.1`, `Port = 27961`.
- Menu drawing pitfalls (observation, screenshots): (1) the game leaves global GUI state changed; (2) a background drawn with `GUI.DrawTexture` outside `GUI.Window` ends up *over* the window contents (windows draw in a separate pass) — draw it inside the window function; (3) `Invoke` uses game time, frozen on the title screen (timeScale 0) — bot timers use `realtimeSinceStartup`. On the title screen the game's 3D side bars draw over the right edge of the menu; readable anyway.

### Flaky client start (observation, cause unknown)
3 times in ~30 launches, client B exited silently during startup: Unity `output_log.txt` ends after `<RI> Input initialized.`, no BepInEx log, no crash folder, nothing in the Windows Application event log. `harness/launch_b.sh` (used by all two-client scripts) now detects it (process gone, no "Chainloader startup complete"), keeps the Unity log as `B_failed_start_<n>.log`, and relaunches once. Not seen on the host copy (it always starts first and alone) — unknown whether it's about two instances starting close together.

### Regression batch (build sha256 `4233e4c0e4a949bae99687d7628fa97662a4636e8a039428ada895fe127bdcce`, plugin 0.2.0)
host_load 8/8 (0/50 keys differ) · host_load control (`-coopNoSnapshot`) 5/5 with 7 differing keys · late_join 8/8 · interact (consulate) 5/5 · exit 6/6 · presence 11/11 · config/menu 11/11. No client start failures in this batch.

## Phase 5d: Multiplayer in the game's own menu + Steam invites (2026-12-03)

### Main menu (built, `MultiplayerMenu.cs`) — observations from `MainMenu.cs`
- Items are a string array `_titleArr` (title: `_titleBeginArr`, pause: `_titleFullArr`; the game also builds trimmed copies, e.g. without "Load" when there are no saves). `OnGUI` calls `SetupRectangles()` every frame and draws each item with `_style` / `_highlightedStyle` (`BuildMenuItem`); `SelectMenuItem(int)` switches on the item text. `_rectArr` has 9 slots but only 0–6 are animated in -> **max 7 items per list**.
- Design: let the game draw our items. `OnGUI` prefix inserts "Multiplayer" before "Options" into whatever top-level list is showing; choosing it swaps `_titleArr` to our page; a `SelectMenuItem` prefix handles our item texts. Same font, colours, highlight, mouse/keyboard/gamepad navigation and `sfx/guiSwitch` sound as the game.
- Pages: root (Host Game / Join by IP / Back; when connected: status, Invite Steam Friends, Stop Hosting or Disconnect), Join by IP (Address, Port, Connect, Back — selecting a field enters typing mode: `_lockdownBln` locks the game's menu input, `Input.inputString`, Enter/Esc to finish), Invite (Open Steam Overlay, 3 online friends per page, More Friends, Back).
- Screenshots checked: title menu shows `Start New Game / Chapter Select / Multiplayer / Options / Extras* / Quit Game`; pause menu `Continue / Save / Objectives* / Multiplayer / Options / Exit To Main Menu`; Join page in the same orange script font, selected item white.
- **Not tested by a bot:** real keyboard typing in the address field (bot sets the field directly with `@addr=`).

### Steam (built, `SteamLobby.cs`, `Net.cs` Steam peers)
- Uses the game's own Steamworks.NET (`Assembly-CSharp-firstpass`, `using Steamworks`) and app id 250260; `SteamManager.Update` calls `SteamAPI.RunCallbacks`, so `Callback<T>`/`CallResult<T>` are used. `SteamManager.Initialized` must not be used (its `Instance` getter creates a second SteamManager, which throws); read `s_instance`/`m_bInitialized` instead.
- Host: `CreateLobby(FriendsOnly, 4)` -> `SetLobbyData`, rich presence `connect = +connect_lobby <id>`; invite via `ActivateGameOverlayInviteDialog` or `InviteUserToLobby` from our friends page (`GetFriendCount(Immediate)`, online only). Accepts `P2PSessionRequest` from lobby members + polls `AcceptP2PSessionWithUser` for members every 2 s. `AllowP2PPacketRelay(true)`.
- Joiner: `GameLobbyJoinRequested` (invite accepted in game), `GameRichPresenceJoinRequested` (Join Game), or `+connect_lobby <id>` / `-steamjoin <id>` on the command line -> `JoinLobby` -> `LobbyEnter` -> P2P to `GetLobbyOwner`.
- Transport: one P2P reliable packet per frame (old `ISteamNetworking`, channel 0); `Ping` every 1 s from everyone; a Steam peer silent for 20 s is dropped (no disconnect event). Client losing the host resets to offline.
- `[Steam] Enabled` (config) / `-coopNoSteam`: all IP-path bot tests run with Steam off so they never create lobbies on the owner's account.

### QA
- `mp_menu_test.sh` (Steam off): A Multiplayer > Host Game, B Multiplayer > Join by IP > Connect; presence **11/11**.
- `steam_fake_test.sh`: `-coopFakeSteam <n>` swaps the Steam calls for UDP on localhost with fake SteamIDs (1001, 1002); covers everything after the Steam API (peer creation on Hello, framing, snapshot over P2P, timeout). A hosts from the menu, B launched like an accepted invite (`-steamjoin 1001`): **8/8, 0 of 50 story keys differ**; host killed -> B noticed after ~22 s ("lost connection to host").
- **Not tested:** anything that talks to real Steam (lobby create/enter, callbacks, overlay, InviteUserToLobby, real P2P). Needs the owner's OK for a one-account smoke test (lobby create, overlay) and a second account/friend for a real join.

### Regression (build sha256 `957b55a8025485d4b0bf3186d125f1547971fc8417a1621d37d2d1baca1d6a47`, plugin 0.3.0)
steam_fake 8/8 + host-loss detected (~22 s) · mp_menu 11/11 · late_join 8/8 · exit 6/6 · config 11/11 · interact (consulate) 5/5.
Fixes found by the batch: (1) the bot's quit timer only ran while connected, so a client that lost the host (and now resets to offline) never quit -> timer is now independent of the connection; (2) presence check compared B's very last position while an NPC had just bumped B 3 m and A's puppet was still interpolating -> compare at the last moment B had been still for 2 ticks. Network data was right in both cases.

## Player names + first real-Steam smoke test (2026-12-03)

### Player list (built)
- Display name = Steam persona name when Steam is up (looked up at Host/Join time, because Steam initializes after the plugin loads), else the config name; `-coopName` (bots) wins. The host takes a Steam peer's name from `GetFriendPersonaName` of its SteamID, not from the Hello.
- Multiplayer page when connected: one line per player, host first, tagged "(host)" / "(you)", then Invite Steam Friends (host with Steam), Stop Hosting / Disconnect, Back (max 4 players shown within the 7-line limit, then "+N more").
- `harness/names_test.sh` (Steam off): host page "Alice (host) (you) / Bob / Stop Hosting / Back", client page "Alice (host) / Bob (you) / Disconnect / Back" (screenshots checked).

### Real Steam, one account, owner approved (observation)
Test copy started directly (not through Steam), title screen, Multiplayer > Host Game:
- Steam up; `CreateLobby` -> LobbyCreated OK -> host's own LobbyEnter response 1, owner = self. Rich presence connect set.
- Player list showed the owner's Steam persona name as "(host) (you)" (screenshot checked).
- Invite page listed the online friends (count only recorded here).
- **Overlay: `SteamUtils.IsOverlayEnabled()` = false** -> menu showed "Overlay unavailable - pick a friend below". Guess: the overlay is only injected when the game is launched by Steam, not when the exe is started directly as in our tests. **Unknown** whether it opens when launched from Steam.
- Stop Hosting -> `LeaveLobby` + `ClearRichPresence` (second run; the first run's bot script never reached Stop Hosting and the lobby ended when the process was killed).
- **Not tested:** `InviteUserToLobby` (no invite sent), accepting an invite, Join Game, `+connect_lobby` launch, real P2P packets between two accounts. Needs a friend with a second account.
- Privacy slip: the first run's bot log printed the invite page's menu items, i.e. online friends' names, into the local log (git-ignored, not committed); its screenshot caught the invite page and was deleted unviewed. The bot log now redacts invite items and player names.
- Regression after these changes: steam_fake 8/8 + timeout detected; names screenshots OK. Build sha256 `2114ae8317ce2998270d7553e13edbf8d7a31777b3e31cb9048a891f81dc2289`.

## Phase 7: Shipping (2026-12-03)

### Installer (`installer/`, observation)
- WinForms, .NET Framework 4.8 (in Windows 10/11), compiled with Roslyn against the 4.8 reference assemblies; embeds the hash-checked BepInEx 5.4.21 x86 zip, `build/JazzpunkCoop.dll` and BepInEx's license (BepInEx 5 is **MIT**, not LGPL). SHA-256 `6205ca5fdbb75859e6f61f4b8bc4b3814a294309931f5db8ff6b9f482c771f71`.
- Finds the game: Steam path from `HKCU\Software\Valve\Steam\SteamPath` / HKLM `InstallPath`, libraries from `steamapps\libraryfolders.vdf`, `appmanifest_250260.acf` `installdir`, fallback Uninstall key `Steam App 250260`. Accepts the game root or its `windows` folder. Warns if `jazzpunk.exe` is not the tested build.
- Install: BepInEx files, plugin, license, `[Preloader.Entrypoint]` Assembly-CSharp.dll / SteamManager / Awake (edits an existing BepInEx.cfg in place), manifest `jazzpunk_coop_installed.txt` listing created files. Uninstall removes those, BepInEx's runtime cache/logs and our config (unless BepInEx was there before), and empty folders. Offers to restart as administrator on access denied. "Launch from Steam" = `steam://rungameid/250260`.
- Test on a fresh isolated copy (`test-install-c`, company name `CoopTest-C Games`): `--find` found the real install (read only); `--install` -> game launched, BepInEx loaded the plugin, "Multiplayer" in the menu, BepInEx kept our entrypoint after regenerating its config; `--uninstall` -> file list identical to vanilla (Unity's own `output_log.txt` excluded). First uninstall left `BepInEx\cache\chainloader_typeloader.dat`; fixed (cache folder cleared).
- GUI screenshot checked (black/orange style). Unsigned: SmartScreen warning expected.

### Website (`docs/`, GitHub Pages)
Single `index.html` styled after the game's title menu (owner's reference screenshot): drifting wavy-line background, red-orange title with white outline (Anton, narrowed), Yellowtail script menu that slides in item by item, white selection with mouse or arrow keys, red/white bars with climbing chevrons. No game assets or fonts are used. Sections: Download, Install, How to Play, What's Synced (fully synced / needs review / buggy but works / not tested / not synced), How it Works, Troubleshooting. Checked at 1280x720 and 375x812; no console errors.

## Session 2026-12-04: second PC, story sync from any player, level sweep, 0.4.0

### Workspace on a second PC (observation)
- Fresh clone; game installed from Steam (buildid 2159353, `jazzpunk.exe` sha256 `cdf38de9…06ab`, same as phase 0).
- `test-install/`, `test-install-b/`: full copies, `mainData` company name patched at offset 178368 (orig `ecbd7de9…`, A `f1db96b6…`, B `b611f448…`); BepInEx 5.4.21 x86 zip hash matched the pinned `f89f3f6b…`.
- `[Steam] Enabled = false` written into both copies' `jazzpunk.coop.cfg` **before** the first launch, so no bot ever creates a lobby on the owner's account.
- `ilspycmd 9.1` needs the .NET 8 runtime; this PC only has .NET 10: `DOTNET_ROLL_FORWARD=Major` works. Decompile counts identical (1846 / 409 / 109).
- `build.sh` with SDK 10.0.401's Roslyn produced a **byte-identical** `JazzpunkCoop.dll` (`2114ae83…`) to the committed 0.3.0 build. Pass the csc path as 2nd arg (the script defaults to 10.0.300).
- 0.3.0 regression on this PC: presence 11/11, exit 6/6, late_join 8/8, interact 5/5, host_load 8/8, config 11/11, mp_menu 11/11, steam_fake 8/8.

### Owner decision
- **No walk animation for puppets.** Every character in Jazzpunk slides around; that is the game's look. Gliding puppets are correct, not a bug.

### Story sync from any player (built, `StorySync.cs`)
Problem: 234 of 370 `Activate` classes are player-bound (actor only), so story progress made by a client never reached the host, and the next host snapshot (late join, host loads a save) wiped it.
Design:
- Every 2 s each peer calls `Save()` on every MonoBehaviour that has one (reflection, walking base classes; same set `BroadcastAll("Save")` reaches), with the `PSSaveLoad.Save` prefix capturing key/value/owner component **in memory** (the real ES2 write is skipped). Checked first: no `Save()` in the game has side effects (only reads into locals), and nothing story-related writes ES2/PlayerPrefs outside `PSSaveLoad.Save`.
- A key that changed and then held still for one poll is sent (`MsgType.StoryDelta`, typed values: string/bool/int/float/Vector3/string[] — the only types `PSSaveLoad.Save` handles). Client → host; host applies and relays. Keys changing in >= 4 polls are ambient and never sent. Player keys (`myPos`, `myAngles`, `myPar`, items, timestamp, level) never sent.
- Receiver: if its own value differs (Vector3 0.05 m / float 0.01 tolerance), writes all its current keys plus the change into `coop_story.txt` (never the player's slots), swaps `LoadMenu._loadFileStr`, and calls the game's own `Load()` only on the components that own the changed keys. Baseline is then re-taken so nothing echoes back.
- **Private classes** (read every `Load()` in the decompiled game): their state is the acting player's own, or their `Load()` is not repeatable; never sent, never Load()ed: `BenchSitControl, SitController, EatSitControl, VIPSitControl, DirSitController` (Load calls `Activate` = sits the local player down), `KoiTrain` (grabs the local camera), `PizzaLaptop` (puts the local player in VR), `PizzaCutter, PizzaShovel` (Load calls `Activate` = picks it up into the local hand), `PackageItem`, `CerealItem` (Load instantiates a whistle every time), `PigeonFlyer` (pigeons scatter when anyone walks near; first run ping-ponged their positions), `Elevator` + keys `tikiElevPos/Angles` (first Tiki run: B rode it up, A's elevator moved then came back; a ridden physical object stays per player).
- QA flags: `-coopNoStory` (control), `-botSaveCmpAt <t>`, bot lines `STORYSYNC`, `PRIVATEKEYS`.

QA: `harness/story_sync_test.sh <level>` + `check_story_sync.py`. A hosts, B joins early, **B** (the client) uses up to 10 objects with both `Activate` and `Save` (incl. player-bound ones), both dump their save keys at B's t=70 s; compared: keys read back by vanilla Load, minus player, private, ambient, and keys no Load reads back.

| run | result |
|---|---|
| Russian_Consolate_D_01 | 6/6, 0 of 33 keys differ (froggerFrog_talkCountNum, froggerItem_usedBln, cartridgePickedUp went B -> A) |
| control, `-coopNoStory` on both | 4/4: A differs from B in froggerFrog_talkCountNum, froggerItem_usedBln |
| Sushi_Alley_02g | 6/6, 0 of 22 (blockReturnSlotTiki_usedBln, sushiOpt_beenToRestaurantBln, sushiGreeter_saidNoShoesBln, sushiKidney_pickedUpBln B -> A) |
| tiki_hotel_2 | 6/6, 0 of 121 (receptionist, bell, return slot, high heels B -> A) |
| bachelor_pad_02 | 6/6, 0 of 109 (jello spoon, dishes B -> A) |

Not shareable by design of the game (vanilla save/load loses them too): keys no `Load()` reads, e.g. `cartridgePickedUp`, `tikiTelescopeBondUsed` (static field, 6 telescopes write one key, no Load). Vanilla bug: `VaseController.Save` writes a string, `Load` reads it as an array, so `sushVaseHitArr` grows by one "SA:" per save/load cycle (the join snapshot included); the checker ignores it.

Limit: `Load()` restores *state*, not the animation/gag the other player saw; the second player gets the result (door open, NPC done, quest flag), not the show.

### Shared items (decision, no code)
Picking up is player-bound: each player can take their own copy of an item, and what used to block co-op — *using* it (giving it to an NPC, finishing a gag) — is now shared by story sync. Moving items between players would fight that "everyone gets a copy" behaviour, so no item transfer was built.

### Players can't walk through each other (built, `Coop.PushApart`)
No collider on puppets on purpose: a moving collider could set off trigger volumes (level exits, gags) on the wrong game, and would block the use-raycast. Instead the local player is pushed out of any puppet closer than 0.6 m horizontally (within 1.5 m height), through the game's own `CharacterController.Move` (walls still block), max 4 m/s. Config `[Player] Collision` (default true).
QA `harness/collide_test.sh`: B teleports exactly onto A (`-botStepInto 15`): distance 0.11 m -> 0.76 m one second later, stays. 3/3.

### Shared random seed for replayed interactions (built)
Right before a `world` Activate runs on any peer (actor's prefix and every replay), `UnityEngine.Random.seed` = FNV-1a of the object id. Random calls made inside `Activate` itself now match; later ones (Invoke'd methods, Update) still diverge. Measured: interact test Sushi_Alley_02g still 2/3 — `Props/MantisLemonaid/Mantis` (PrayingMantis) still diverges, so its randomness is in the later Invoke'd methods; the seed did not fix it. Kept (harmless, helps scripts that roll inside Activate).

### Esc pause (decision, no code)
Kept local. The game uses `Time.timeScale == 0` as "a menu is open" in dozens of places (MainMenu draws only then, HUDs/timers hide, input locks), so running the world under an open pause menu would break the menu itself.

### Level sweep (`harness/level_sweep.sh`, presence test per level)
| result | levels |
|---|---|
| 11/11 | Subway_Station_D_01, Russian_Consolate_D_01, Sushi_Alley_02g, Temple_01, Subway_Part_Trois, tiki_hotel_2, Wetworks_03, tiki_hotel_night_1, travel_map, Subway_Part_Quatre, bachelor_pad_02, beatUpCar, Director_Intestines_01 (after the fix below) |
| client follows the host into the level, no exceptions; no `PlayerController`, so no puppet (minigame: each plays their own) | Subway_Part_Deux, koi_pond_03, pizza, highway, tiki_hotel_room_separated_1 |
| loads and client follows, but the bot saw no player movement and no puppets (only one report tick: the player object likely appears later or is a different controller) — **unknown, not investigated** | groceryStore |

**Bug found (existed in 0.3.0):** Director_Intestines_01: after the join snapshot the client "stepped aside" 1.61 m from the host onto a spot with no solid floor and fell forever (y = -520 and falling). Fixes: (1) step-aside now tries 5 offsets and needs a non-trigger collider within 0.6 m of the host's floor height (still picked a bad spot in the Director level: the ray hits something that the CharacterController falls through — cause unknown); (2) **fall rescue**: not grounded for 5 s and >= 30 m below a teammate in the same level -> moved next to that teammate. Rerun: B fell, was rescued, 11/11.

### Regression on the final 0.4.0 build (sha256 `e506644a143e865804d6c9a2271fc718eaddbeb3ba2da9c331e87443e0b7cfe2`, deterministic)
presence 11/11 · exit 6/6 · late_join 8/8 · late_join control 5/5 · interact consulate 5/5 · interact Sushi Alley 4/5 (mantis, as in 0.3.0) · host_load 8/8 · config 11/11 · mp_menu 11/11 · steam_fake 8/8 · story sync 4 levels 6/6 each · collide 3/3 · Director presence 11/11. No client start failures this session (~45 launches).
Installer 0.4.0 (sha256 `6c9476dc736cc0eea54ac7691ab4315273e1820dee8815264a1ef9dbf3051d7c`) on a fresh isolated copy `test-install-c` (`CoopTest-C Games`): `--install` -> game launched, "Jazzpunk Coop 0.4.0 loaded", entrypoint kept; `--uninstall` -> file list identical to vanilla.

Published 2026-12-04 (owner approved): `main` at ac52a18, GitHub release v0.4.0 with installer, plugin DLL and SHA256SUMS; the "latest" download link serves the 0.4.0 installer (hash checked); Pages rebuilt from ac52a18.
