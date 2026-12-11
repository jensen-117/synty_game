# Synty Zombie Game

Unity 6 LTS (URP) project for a suburban zombie survival game built on Synty POLYGON packs.

> **Third-party assets never go in this repo.** Synty and Asset Store packs are imported locally on each machine.
> `.gitignore` whitelists only `Assets/_Project/`, so anything a package imports elsewhere in `Assets/` is ignored automatically.
> Keep all of our own work inside `Assets/_Project/`.

## Folder layout

```
Assets/
  _Project/                 <- ours, tracked in git
    Scripts/
      Procgen/              <- pure C# (no UnityEngine): layout generation, unit-testable
      Runtime/              <- MonoBehaviours, ScriptableObjects, scene building
      Editor/               <- inspectors, menu items
    Tests/EditMode/         <- NUnit tests (Window > General > Test Runner)
    Data/                   <- our ScriptableObject assets (created by menu items)
    Settings/               <- URP pipeline assets
    Scenes/
  Synty/, PolygonTown/, ... <- third-party, imported locally, ignored by git
Packages/manifest.json      <- tracked
ProjectSettings/            <- tracked
```

Binary files we *do* author (textures, audio, models) go through Git LFS, see `.gitattributes`.

## First-time setup (Windows)

1. **Install** Unity Hub and **Unity 6000.6.3f1** (the version the project is on). Install [Git LFS](https://git-lfs.com/) and run `git lfs install` once.
2. **Clone to a short path** (Synty folder names are long and Windows has a 260-character path limit):
   ```
   git clone https://github.com/jensen-117/synty_game.git C:\Dev\synty_game
   ```
   Keep the pack downloads where they are (`Documents\SyntyGame`); don't clone into that folder.
3. **Open it**: Unity Hub > Add > Add project from disk > `C:\Dev\synty_game`. If Hub asks about the editor version, pick 6000.6.3f1. The first open takes a while.
4. **URP** is already set up and committed (`Assets/_Project/Settings/URP_Default.asset`). If you ever need to redo it: **SyntyGame > Setup > Configure URP**, or manually:
   - Project window: right-click `Assets/_Project/Settings` (create the folder if needed) > Create > Rendering > **URP Asset (with Universal Renderer)**.
   - Edit > Project Settings > Graphics > **Default Render Pipeline**: pick that asset.
   - Edit > Project Settings > Quality: set **Render Pipeline Asset** to the same asset for each quality level.
5. **Import packs**: Assets > Import Package > Custom Package..., from `Documents\SyntyGame`. Start with **POLYGON_Town_Unity_2022_3** (the neighborhood generator uses it). If materials show pink, check the pack's own URP notes (Synty ships URP shaders/upgrade steps) or try Window > Rendering > Render Pipeline Converter.
6. **Commit** the generated `ProjectSettings/` and `Packages/packages-lock.json` from that first open so everyone shares them.

## Neighborhood generator (Milestone 1)

Builds one suburb quadrant on a flat map: an N-S main street on the east edge, 3 dead-end side streets running west, 3 houses each side plus an east-facing end house per street, and one street ending in a square cul-de-sac court. 21 houses, 25 x 40 m lots, all on the 2.5 m POLYGON grid. Quadrant is 135 x 300 m.

1. Open or create a scene, then **SyntyGame > Neighborhood > Create Builder In Scene**.
   This creates `Assets/_Project/Data/Neighborhood/` with a layout asset and a prefab set, auto-fills the prefab set from POLYGON Town (house presets 01-11 + garage preset, garden shed, wood fence + posts), and adds a `Neighborhood_Q1` object.
2. You'll see the layout as gizmos (lots green, end lots blue, house zones red, yellow arrows = which way each house faces).
3. Press **Build**. Houses, roads, driveways, sheds and fences appear under `Generated_Neighborhood`. **Clear** removes them; **New Seed + Generate** re-rolls.

Tuning:
- **Layout asset**: seed, lot sizes, setback, road widths, cul-de-sac street (-1 = random), shed chance, front-yard fences.
- **Prefab set**: which houses/shed/fence to use, road/driveway/ground materials (blank = plain generated colours).
  Town presets don't all face the same local direction, so the set has a per-house **House Yaw Offsets** list (Auto-fill sets it). For a new house pack, run **SyntyGame > Setup > Capture House Preset Views** and set each offset so the "front" image shows the door.
- Houses are placed by their measured bounds (front face on the setback line), so prefab pivots don't matter. Fence sections are measured and laid end to end.

**Looking around:** press Play (Ctrl+P). A debug walk camera spawns on the main street: click to capture the mouse, WASD to move, Shift to run, Space to jump, F to toggle fly mode (Q/E down/up), Esc to release the mouse.

How it works: `NeighborhoodGenerator` (pure C#, seeded) > `NeighborhoodLayoutAsset` (stores the result) > `NeighborhoodSceneBuilder` (places prefabs). Tests: Window > General > Test Runner > EditMode.

Command line (what was used to set this project up):
```
Unity.exe -batchmode -projectPath C:\Dev\synty_game -importPackage <POLYGON_Town .unitypackage> -logFile import.log -quit
Unity.exe -batchmode -projectPath C:\Dev\synty_game -executeMethod SyntyGame.Editor.Setup.ProjectSetup.BatchSetupAndBuild -logFile setup.log
```
Screenshots land in `Screenshots/` (git-ignored).

## Zombies (gallery and crowd)

**SyntyGame > Zombies > Build Zombie Roster and Gallery** imports any `*Zombie*.unitypackage` in `Documents\SyntyGame` it hasn't imported yet, finds every rigged zombie model, makes each one Humanoid with URP-safe materials, and saves (all in the git-ignored `Assets/_Local/Zombies`):
- `Resources/ZombieRoster.asset`: the models and their crowd weights (bosses rare; non-zombies and non-Humanoid models at 0, so they're in the gallery but not in crowds). Edit weights there and tick Keep Weight so a rebuild doesn't reset them. SIMPLE zombies (a blocky style, ~1.5x POLYGON size) start at 0.
- `ZombieGallery.unity`: every model in labelled rows. Press Play there to see them idle.
- `Screenshots/zombies/`: gallery rows, crowd shots in the neighbourhood, `roster.tsv`, and `inventory.txt` (zombie packs, Mixamo zombie clips, and the clip list inside the MoCap Online Zombie Pro package).

On Play in the neighbourhood a seeded crowd (`ZombieCrowd`, placed by the pure-C# `CrowdPlanner`: clusters plus stragglers on roads and yards, never in houses) stands around idling. F7 rerolls the seed, F8 hides/shows it. No AI yet.

```
Unity.exe -batchmode -projectPath C:\Dev\synty_game -importPackage "<each zombie .unitypackage>" -quit   (once per pack)
Unity.exe -batchmode -projectPath C:\Dev\synty_game -executeMethod SyntyGame.Editor.Setup.ZombieSetup.BatchBuild -skipImport -logFile zombies.log [-crowdSeed 12345] [-crowdCount 80] [-skipMocapList]
```

### Zombie body and Play as Zombie

Needs the roster above, the survivor (for the window-climb clip) and **MoCap Online Zombie Pro** imported at `Assets/Zombie_27` (extract `Unity_Zombie_27_Pro.unitypackage` from its zip, then `Unity.exe -batchmode -projectPath C:\Dev\synty_game -importPackage "<that file>" -quit`). Then **SyntyGame > Zombies > Build Zombie Body** (or `-executeMethod SyntyGame.Editor.Setup.ZombieBodySetup.BatchBuild`) makes `Assets/_Local/Zombies/Body/Zombie.controller`, five movement styles (MoCap walk/chase/sprint sets 1-5, speeds taken from the clips so feet don't slide), `Resources/ZombieAnimSet.asset`, `Screenshots/zombies/body_clips.txt` and pose strips (`body_actions*.png`, `body_styles*.png`). Falls and deaths are matched to the hit direction by measuring which way each clip travels.

The zombie is the survivor's `CharacterMotor` body plus `ZombieBody` (health, actions, reactions; implements `IHittable`) and `ZombieAnimator`. `ZombieFactory.Create` assembles one from any roster model and style.

**Play as Zombie:** press **F2** as the survivor. WASD move, V shamble/chase, Shift sprint, C crawl, LMB swipe, RMB bite, F scream (a noise event), E at a window bashes it or climbs through if it's open/broken. Test keys: 1-4 hit from front/back/left/right, 5 heavy hit (stumble back), G/H knock down from front/back, Space get up, K kill/revive, J kill from behind, `[` `]` change model, `,` `.` change style. F2 again returns to the survivor and leaves the zombie standing as a dummy.

### Zombie brains

Once the zombie body is built, the crowd on Play is real zombies (`ZombieFactory` bodies) with a `ZombieBrain` and `ZombieSenses`, walking a NavMesh baked from the scene's colliders when Play starts (`ZombieNav`; no NavMeshAgent, the brain steers the motor).

- **Senses:** sight is a view cone with line of sight, and awareness builds faster the closer and more centred you are, and movement gives you away (standing still 0.6x, jogging 1.25x, sprinting 1.5x, crouching halves it). Within 2 m they notice you from any angle, but slower the stiller and lower you are (crouched and still buys a few seconds). They don't look more than 55° up or down, so standing on a balcony right over one keeps you out of sight. Hearing listens for `Noise.Emit`: footsteps (crouch 3.5, walk 7, jog 12, sprint 18 m), breaking glass (40 m), banging on a window (14 m), hammering a board on (18 m), screams (22 m), and for later gunshots (100 m), suppressed shots and engines (20 m, `Noise.Gunshot` etc.). Each zombie's hearing multiplies the radius (crowd zombies roll 0.85-1.2, minus 0.2 by day). Loud noises are placed exactly; in the quiet tail a zombie only heads for a rough guess (up to 15% of the distance off) and corrects as it hears more. One fence or wall in the way cuts how far a noise carries by a quarter, and two or more halve it.
- **Brain:** idle and wander near home; investigate a noise or something half-seen; search the spot for a while; hunt what it's sure it saw, and swipe or bite in reach. It loses interest and drifts (where it gave up becomes home). It sometimes screams on spotting you, and the scream is a noise that pulls others in.
- **Getting past things:** once a noise draws a zombie, it stays interested for at least 10 s. If the path can't reach the noise, it clambers over a low fence (up to 1.3 m; taller fences are walls to it) or goes to the nearest window leading to the far side: it climbs through if the window is open or broken, otherwise it bashes the glass and boards, up to 120 hits. More noise from inside resets that count; a much louder noise elsewhere pulls it away. Once through, it searches inside. The banging (14 m) draws others to the same window. Overlay state: Breach, with its hit count.
- **Hordes:** when two or more zombies close together (6 m) head for the same place (within 8 m), they form a horde and one howls (a scream other zombies hear). Zombies that hear a howl go and catch the horde up; idle ones it shambles past within 6 m join in; two hordes that meet merge (the bigger one keeps its way), up to 12 by day and 25 at night, so you get several roving packs rather than one blob. Stragglers and merges join quietly; the horde howls again only as it grows past 6, 12 and 20. If one member spots you, the whole pack surges to where you were seen. A member that falls 18 m behind its place drops out. At a house, at most 3 zombies work one window or door and the rest pick other ways in. The leader walks the path and the rest keep places in a loose pack behind it; it slows when someone falls 5 m behind. Followers climb fences after it; one that sees someone, or hears something much louder, breaks off. When the leader gets there, they spread out and each searches on its own, longer for a bigger horde. Horde numbers are on the ZombieCrowd inspector (Horde) and change live in play. Overlay: horde count and biggest; labels show `H<id>` (pink), with `lead (size)` on the leader.
- **Windows and doors:** zombies see through unboarded glass (boards block sight), and a zombie that spots you through a window goes for that window. Doors take a beating: 300 hits beats a hole through (the door hangs askew, zombies see and hear through it, and the zombie at it starts its count again), and 150 more knocks it flat so the doorway is open (noise: 14 m a hit, 30 m holed, 40 m down). Zombies pick the cheapest way in: walking distance plus 0.1 m for every hit still needed, so glass beats boards beats doors. They give up on a door after 350 hits unless they can see or hear someone inside. Door leaves are left out of the NavMesh bake and cut themselves back out at runtime, so zombies walk through open or broken doors but not shut ones. Test as the survivor with H at a door (Shift+H: 25 hits).
- **Day/night** (`WorldClock`, **N** toggles for now): by day they shamble and see 25 m. At night they see 35 m, hear better, chase to investigate and sprint to hunt. They remember where they lost you for 6 s by day and 12 s at night, then search the spot for 8-15 s.
- **Keys:** N day/night, F9 state labels over heads, F7 new crowd, F8 hide.
- **Check without Play:** **SyntyGame > Zombies > Check Zombie Navigation** (or `-executeMethod SyntyGame.Editor.Setup.ZombieBrainCheck.BatchRun`) bakes the NavMesh, measures crowd spots on it and paths between them (`Screenshots/zombies/nav_check.txt`), and shoots the mesh (`nav_*.png`).

Next steps (not in Milestone 1): Synty road/sidewalk tiles instead of flat surfaces, mirroring Q1 into Q2-Q4 by rotation, enterable modular houses (Storm), loot.
