# BlockFall — gameplay, background, menu/HUD: setup guide

## Quick start (2 minutes)

1. Pull branch **`feature/expansion`** and open the project in Unity.
2. In the top menu bar click **BlockFall → Apply Everything (Menu+Game)**.
   Click **Save** if Unity asks about unsaved scenes.
3. It leaves **MainMenu** open. Press **Play** (top centre).
4. Play is already selected — press **Enter** or gamepad **A** to start.

Apply Everything is **idempotent**: run it again any time, it cleans up its
own `BF_` objects and reapplies. It hides the old hand-built menu/HUD
canvases (they stay in the scenes, just inactive), attaches the Sorter +
gameplay components to Player, adds GameManager/HUD/background, retunes
the playfield sizing, and sets Build Settings to MainMenu → GameScene
(SampleScene removed from build).

If you never run it, the game still runs the old way — but boxes, scoring
and difficulty only fully come alive after Apply Everything.

## Controls

| Action | Keyboard / Mouse | Gamepad |
|---|---|---|
| Move | A/D or ←/→ | Left stick |
| Run | Shift | X or B |
| Jump / Headbutt | Space (jump into a box from below) | A (bottom button) |
| Crouch | Ctrl or S | Left stick down |
| Catch | Automatic: stand under a falling Useful/Light box | same |
| Deliver | Walk into Rusty's orange pad (left) / Bolts' blue pad (right) | same |
| Push | Walk into a landed top box to shove it sideways | same |
| Pause | Esc or P, or click ❚❚ | Start |
| Menu navigate | Mouse, or arrows + Enter | Left stick + A, B = back |

## How a shift plays

- Boxes fall into the **drop zone** with a warning telegraph on the
  landing cell. Dodge, headbutt (Light/Ice break for +5, others launch
  for +3, Heavy Iron launches but hurts you 1), or catch.
- **Useful** boxes → deliver left to **Rusty** for Score.
  **Hazard** boxes (Fire/Ice/Radiation/Magnetic) → deliver right to
  **Bolts** for Gears. Wrong robot still accepts, small reward.
  Hazards bite while carried (burn/slow/disrupt). Heavy Iron can't be
  caught — it stuns and deals 3.
- Score fills the **stage meter**; spawns get faster and more hazardous
  over ~3 minutes. Death shows the SHIFT OVER panel (Retry / Menu).
- The red eye on the back wall is **The Optimizer**. It watches you.

## Playfield sizing (tuning)

Single source of truth: **GridManager** fields in the Inspector
(select `GridManager` in GameScene). Apply Everything sets:

| Setting | Value | Why |
|---|---|---|
| columns | 11 | drop zone 11 × 0.95 = **10.45 units** of the 18.0-wide screen (~58%) |
| columnWidth | 0.95 | block visual 0.88 → small gap between columns |
| blockHeight | 0.95 | matches columnWidth, stacks stay square |
| maxRows | 7 | stack top 6.8, clear under the 8.2 spawn point |
| groundY | 0.15 | top face of the ground slab |
| BlockSpawner.spawnY | 8.2 | inside camera view y −0.25..9.87 (focus y 4.8125), boxes visible from release |
| CameraFitter | 18.0 × 10.125, focus (0, 4.8125) | arena fills screen width at exact 16:9 (~1.18 dead margin past clamp/side); HUD is screen-space, unchanged |
| Zones | x = ±6.6, ~2.2 wide | aprons inside the 18.0 width (zone edge ±7.7, clamp ±7.825, frame ±9.0); drop zone ends at ±5.225 |
| Player jumpForce | 7.6 | ≈2.9-unit jump, clears 3 blocks (2.85) |

To retune: change GridManager `columns`/`columnWidth`/`maxRows`, then
keep `dropZoneHalfWidth` on `BF_Background` (= columns × columnWidth / 2),
zone positions, and `spawnY` consistent. Re-running Apply Everything
resets these to the table above.

## Settings

Menu → Settings: Music volume, Sound FX volume (drives AudioListener
until audio clips land), Quality (cycles Unity quality levels),
Fullscreen, Vibration (stored for when rumble is wired). All saved in
PlayerPrefs.

## Test checklist (first Play)

- [ ] Menu: crate-tile title, Play selected, gamepad navigates, Settings sliders move
- [ ] Game: Sorter visible (no capsule), warehouse + Optimizer eye tracking you
- [ ] Boxes fall with telegraphs, land, stack in 11 columns
- [ ] Catch a Useful box → carry pose → left pad → +Score, sparkle
- [ ] Headbutt a Light box → breaks +5; Heavy Iron → launches, you take 1
- [ ] Push a landed top box sideways
- [ ] Esc/Start pauses; death → SHIFT OVER → Retry works with gamepad

## Failsafe — back to the exact checkpoint

Pre-character state is tagged **`checkpoint-2026-12-23-pre-character`**
(commit `7a65b97`). This work is on **`feature/sorter-character`**, not pushed.

- Look at old state: `git checkout checkpoint-2026-12-23-pre-character`
- Back to this work: `git checkout feature/sorter-character`
- Undo Apply Everything scene changes only:
  `git checkout feature/sorter-character -- Assets/Scenes/ ProjectSettings/EditorBuildSettings.asset`
  (then re-run Apply Everything when ready)

## Known risks / unverified

- Written without Unity available: first compile is on your desktop.
  Built-in APIs only (Unity 6 `rb.linearVelocity`, old Input Manager).
  Red Console error → screenshot it, quick fix.
- UI text uses the built-in font (TMP font assets weren't guaranteed);
  glyphs ♥ ★ ⚙ ❚❚ ▶ may render as boxes on some fonts — tell me and
  I'll swap them for drawn shapes.
- No audio clips yet: SFX slider drives AudioListener.volume, music
  volume is stored for later. Vibration toggle is stored, no rumble yet.
- Companions Rusty/Bolts are Pretom's — delivery pads/glow are ready for
  his prefabs at x=±6.6.
- Before a player build: materials are created in code via `Shader.Find`,
  which Unity strips from builds if nothing references the shader. Add
  **Universal Render Pipeline/Unlit** and **Particles/Unlit** to
  **Project Settings → Graphics → Always Included Shaders** first,
  or boxes/character/effects can render magenta in the build.

## Professional pass (Apply Everything v2)
Setup now also: creates GameConfig + BoxData assets in Assets/_Project/Config
(never overwrites hand tuning), a global post-processing Volume (bloom,
vignette, colour grade), Rusty/Bolts companions and the ceiling drone, and
the audio/feel systems (AudioManager, camera shake, hit-stop, combos).
Everything is BF_-prefixed and idempotent: re-running cleans and rebuilds
only its own objects. Companions: Rusty (left) takes useful boxes for
Score, Bolts (right) recycles hazards for Gears; launched boxes can damage
them, correct deliveries heal them, offline companions pay half reward
until they reboot. Controls add Headbutt (J / gamepad Y) and Catch
(E / RB); pause Esc/P/Start. Music/SFX sliders drive the audio buses.

## Expansion pass (sectors, boss, enemies, upgrades, equipment, co-op)

Apply Everything now also wires the expansion systems as BF_ scene
objects (cleaned and rebuilt on every re-apply, so still idempotent):

- **GameScene:** `BF_CoopManager`, `BF_EnemyDirector`, `BF_TauntSystem`,
  `BF_SectorRuntime`, `BF_UpgradeApplier`, `BF_RunUpgradeSystem`,
  `BF_EquipmentEffects`, `BF_EquipmentShop`.
- **MainMenu:** `BF_UpgradeApplier`, `BF_RunUpgradeSystem`,
  `BF_EquipmentEffects`, `BF_EquipmentShop` (the shops behind the
  UPGRADES / EQUIPMENT menu buttons).

Every one of these also self-bootstraps at runtime (`Ensure()` or a
scene-load hook), so the game works even if setup was never re-run;
the scene copies exist so the systems are visible in the hierarchy
and tunable in the Inspector, and their singleton checks keep exactly
one live instance. Full systems/controls/save-key documentation and
the desktop test checklist live in `docs/EXPANSION.md` at the repo
root.

First-Play checks for the expansion: SECTORS opens the campaign map;
Sector 1 summons the Construct Conductor at 300 score and completes
when it falls; UPGRADES and EQUIPMENT shops spend the same Gears
balance; P2 joins with Numpad 0 / Right Ctrl or a second gamepad.
