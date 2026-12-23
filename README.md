# BlockFall

**Survive the shift.** You are the Sorter — the only human in OmniCorp
Sector 7 — and the warehouse's rogue Optimizer AI has decided the fastest
way to sort boxes is to drop them on you. Catch useful boxes and deliver
them to **Rusty** (left) for Score, recycle hazards to **Bolts** (right)
for Gears, headbutt what you can break, and don't get flattened as the
drop rate and hazard share ramp up. A semi-3D side-view warehouse
survival game with Stack Attack in its DNA: controller-first,
keyboard + mouse playable.

- **Engine:** Unity 6000.6.5f1, URP (2D renderer — see decision below)
- **Status:** playable vertical slice plus expansion pass — five-sector
  campaign with a boss finale, enemy machines, permanent upgrades,
  equipment shop, per-run choices, local co-op and retention
  (see [docs/EXPANSION.md](docs/EXPANSION.md)); written and statically
  reviewed without Unity, first compile/Play is the desktop checklist
  in that doc
- **Playfield:** drop zone 11 columns × 0.95 = **10.45 units** wide,
  boxes 0.88, delivery zones at x = ±6.6, spawn height 8.2, camera
  design 18.0 × 10.125 (arena fills the screen width: drop zone
  ≈ 58% of screen width, ~1.18 units dead margin past the player
  clamp per side, Sorter visualScale 1.18 ≈ 25% of screen height)

## Controls

| Action | Keyboard | Gamepad (Xbox layout) |
| --- | --- | --- |
| Move | A / D or ← / → | Left stick |
| Run | Shift | X or B |
| Jump | Space | A |
| Crouch | Ctrl or S | Left stick down |
| Catch | E or K (hold) | RB / right trigger (hold) |
| Climb stack | Hold W/↑ + toward the stack; W/S climb up/down, toward at the top mantles on, away lets go, Space jumps off | Stick up + toward; same |
| Lift topmost block | E/K at the climb top hang or stood on the stack top | RB / right trigger |
| Headbutt | J (jump into a box from below) | Y |
| Dash (i-frames) | L or Left Alt | LB |
| Throw carried box | Hold F to aim, release to throw | Hold right-stick press |
| Ground-pound | Tap crouch mid-air | Tap stick down mid-air |
| Deliver | Walk into Rusty's (left) or Bolts' (right) pad while carrying | Same |
| EMP / Repair kit | Q / G | D-pad up / D-pad left |
| Pause | Esc or P | Start |
| P2 join (co-op) | Numpad 0 or Right Ctrl — then arrows drive a companion | Any button on a second gamepad |

Boxes arrive by delivery drone: it flies in from far off-screen
gripping the next box, hovers over its target column, drops it and
flies away (the next courier is already inbound at high pace).
Tall stacks can be climbed: grip the side, climb past whatever is
stacked midway — landed Fire/Ice/Radiation/Magnetic boxes telegraph
then bite on a cooldown while you grip past them, and Heavy Iron
crushes your grip — then lift the topmost block with Catch.

Box types: **Useful** (score), **Light** / **Medium** (headbutt or
deliver), and the hazards **Heavy Iron** (3 damage, stuns), **Fire**
(burns while carried), **Ice** (slows), **Radiation** (damage + slow),
**Magnetic** (disrupts, attracts Heavy Iron). Hazard share ramps from
25% to 45% over three minutes; every 100 score is a new stage (and a
1-of-3 run-upgrade choice).

## Expansion

Menu **PLAY** is Endless; **SECTORS** is the campaign — Warehouse
(score 300, then the Construct Conductor boss), Cold Storage (ice
floor), Furnace Line (conveyors + vents), Magnetic Bay (curving
drops), Blackout Depot (darkness) — with stars, unlocks and a daily
challenge. Enemy machines (sweeper, magnet crane, forklift, drones)
join from stage 2, and the Optimizer taunts throughout. Run earnings
bank into one meta-Gears wallet (`MetaGears`, `bf_gears_meta`) that
both shops spend: **UPGRADES** (8 permanent 3-level upgrades) and
**EQUIPMENT** (hat/gloves/boots/suit sector counters + EMP/repair
consumables). P2 can drop in any time and drive Rusty or Bolts.
Full systems, tables, save keys, deferrals and the desktop test
checklist: **[docs/EXPANSION.md](docs/EXPANSION.md)**.

## How to run

1. Open the project in **Unity 6000.6.5f1** (Unity Hub → Add → this folder).
2. Run **BlockFall → Apply Everything (Menu+Game)** once. It wires both
   scenes (Sorter, boxes, background, HUD, menu, difficulty), creates
   the config assets under `Assets/_Project/Config/` if missing, adds
   the global post-processing Volume, and sets Build Settings to
   MainMenu → GameScene. It is idempotent — safe to re-run; existing
   config assets are never overwritten.
3. Press **Play** from MainMenu.

> The scenes in git are a skeleton until step 2 has run and been saved.
> Baking the applied scenes and retiring setup to a repair tool is a
> tracked roadmap item.

## Architecture

All code is namespaced `BlockFall.*` by folder and split into three
assemblies, so a stray `Block`/`GameManager` from another package can
never collide with ours, and recompiles stay scoped:

| Assembly | Path | Contents |
| --- | --- | --- |
| `BlockFall.Runtime` | `Assets/Scripts/` | All gameplay code |
| `BlockFall.Editor` | `Assets/Editor/` | `BlockFallSetup` (Apply Everything); Editor-only, references Runtime + URP |
| `BlockFall.Tests` | `Assets/Tests/EditMode/` | EditMode tests; references Runtime + Test Framework |

Namespaces: `BlockFall.Gameplay` (Block, spawner, grid, GameManager,
interactor, status, object pool, co-op), `.Character` (Sorter
visual/animator, player controller/health, shared materials), `.Boxes`
(box types, visual builder, fall animator), `.UI` (HUD, menu, sector
select, UI factory, settings), `.Environment` (warehouse background,
camera fitter), `.Effects` (particle bursts, floating text, warning
telegraph), `.Config` (ScriptableObjects), `.Sectors` (campaign,
save/retention, daily, achievements), `.Enemies` (director, machines,
boss, taunts), `.Upgrades` (meta wallet, permanent + run upgrades),
`.Equipment` (shop catalog/state/effects, playfield width), `.Audio`,
`.Feel`, `.Companions`, `.Input`, `.Editor` (setup tooling). All
runtime code is the single `BlockFall.Runtime` assembly, so expansion
systems reference each other directly.

Design notes worth knowing before changing things:

- **Much of the game is built in code at runtime** (Sorter, box visuals,
  background, HUD, menu) from primitives + a shared, cached material
  palette (`BlockFallMaterials`, cache keyed by colour + parameters;
  returned materials are read-only — the one per-instance animator,
  `WarningTelegraph`, uses `MakeTransparentUnique`). This keeps the
  project asset-light and setup one-click; converting builders to
  prefabs is a roadmap item, not a bug.
- **Tuning lives in ScriptableObjects** (`GameConfig`, one `BoxData`
  per box type) with defaults identical to the original hard-coded
  values. Consumers treat the asset as optional: unassigned = old
  defaults, so nothing changes until someone deliberately tunes.
  `BoxTypes.Get()` is still the runtime source for box data; the
  `BoxData` assets are the migration target (see the header of
  `Assets/Scripts/Config/BoxData.cs` for the exact next step).
- **Pooling:** floating-text popups reuse instances via the generic
  `ObjectPool<T>`. Box pooling is deliberately deferred: `Block`
  destroys itself from three places and carries per-type visuals, grid
  registration and animator state, so safe reuse needs a reset pass
  first (documented in `ObjectPool.cs`).
- **HUD updates on change only** (cached last values — no per-frame
  string allocations), and uses text labels (HP / SCORE / GEARS / II)
  instead of glyph icons that render as boxes in the built-in font.
- **Debug keys** (`SorterDebugTester`, H/C/J/V/P animation previews)
  are `#if UNITY_EDITOR` only — an inert shell in any build.
- **Pure logic is extracted for tests:** grid column/stack math
  (`GridManager.ColumnX/StackY`), stage math
  (`GameManager.StageForScore/...`) and the spawn-weight table
  (`BlockSpawner.TypeForRolls`) are static and scene-free.

### Renderer decision (this pass)

**Staying on the URP 2D renderer for now.** The game is 3D primitives
lit by the 2D renderer's Mesh2D-Lit shader; switching to the URP 3D
renderer would give real shadow maps and lit materials but risks
re-opening the invisible-materials bug class across every builder, and
needs a visual pass in the editor to validate. This pass instead adds a
global Volume (subtle Bloom / Vignette / ColorAdjustments, profile at
`Assets/_Project/Config/BF_PostProfile.asset`) with camera
post-processing enabled, and grounding stays **blob shadows** (the
warning telegraph disc + contact shading) rather than shadow maps.
Depth pass on top of that: boxes get extruded top/side faces, bevelled
corners, a painted front gradient and two-layer contact shadows, and
the Sorter/warehouse share one fake light rig (warm key top-left, cool
rim right — `BlockFallMaterials.KeyTint/RimTint`), all still URP Unlit
on meshes, never Sprites/Default.
Revisit the 3D-renderer switch as its own deliberate change with
before/after screenshots — it is the fastest "looks professional"
upgrade available once it can be eyeballed.

### TextMeshPro migration (deferred, deliberately)

TMP essential resources are in the project (`Assets/TextMesh Pro/`
Fonts/Resources/Shaders — kept; only Examples & Extras were deleted),
but the HUD/menu still use legacy `Text` via the `BlockFallUI` factory.
Migrating is **not** low-risk without the editor: `BlockFallUI.Label`
returns `Text` and every caller depends on that type, the default TMP
font asset/settings need verifying in-editor, and button label layout
(autosizing, padding) differs enough to need a visual check. The
migration is: add a `TmpLabel` path in `BlockFallUI` behind the same
signature shape, swap HUD/menu callers, verify glyphs/layout in Play,
then delete the legacy path. Until then, text labels replace glyph
icons so nothing renders as a box.

## Project structure

```
Assets/
  _Project/        Target layout for new assets (Art, Audio, Config,
                   Prefabs, Scenes, Scripts, UI) — see its README for
                   the editor-only migration path. Config assets and
                   the post profile already live here.
  Scripts/         Runtime code (BlockFall.Runtime.asmdef)
    Boxes/ Character/ Config/ Effects/ Environment/ Gameplay/ UI/
  Editor/          BlockFallSetup (BlockFall.Editor.asmdef)
  Tests/EditMode/  EditMode tests (BlockFall.Tests.asmdef)
  Scenes/          MainMenu.unity, GameScene.unity (build order as listed)
  Prefabs/         Block.prefab (spawner template)
  Settings/        URP assets, Input System actions
  TextMesh Pro/    TMP essential resources (Examples & Extras removed)
Packages/          manifest.json (template bloat pruned; see below)
ProjectSettings/   Unity project settings
.github/           CI workflow + no-licence structure check
```

Existing assets were **not** moved into `_Project/` in this pass:
moving files without the Unity editor risks GUID/.meta mismatches that
break scene references. `Assets/_Project/README.md` documents the
folder-by-folder migration to do inside the Project window.

Package pruning: `com.unity.learn.iet-framework`, `com.unity.collab-proxy`
and `com.unity.visualscripting` were removed (no code, scene or settings
references). Kept deliberately: Input System, Test Framework, uGUI/TMP,
URP, 2D Sprite — and `com.unity.vectorgraphics` (preview), because the
SVG icons in `Assets/UI/Icons/` import through it; removing it would
break those assets. The 2D animation/Aseprite/PSD/Tilemap/Timeline
packages are unused today but kept until they can be removed with the
editor open to confirm nothing references them. Unity regenerates
`packages-lock.json` on next open.

## Tests & CI

EditMode tests (`Assets/Tests/EditMode/`) cover box-data sanity, grid
geometry (including the 10.45-wide drop zone), stage/score math, the
spawn-weight table, config defaults, the equipment catalog, and
expansion pure logic (meta-Gear conversion, dash multiplier combine,
sector catalog shape/width, upgrade costs, daily determinism). Run
them in Unity via **Window → General → Test Runner → EditMode**.

CI (`.github/workflows/unity-ci.yml`) has two tiers:

1. **Structure check** — runs on every push/PR today, no licence
   needed: namespaces, brace balance, `.meta` GUID uniqueness,
   asmdef/manifest JSON validity, template-bloat guard
   (`.github/scripts/check.py`, also runnable locally).
2. **EditMode tests via GameCI** — activates automatically once repo
   secrets `UNITY_LICENSE` (contents of the `.ulf` file), `UNITY_EMAIL`
   and `UNITY_PASSWORD` are set. Until then the job is skipped, not
   failed. For a Personal licence, request an activation file with
   `game-ci/unity-request-activation-file`, activate it at
   license.unity3d.com/manual, and store the returned `.ulf` contents
   as `UNITY_LICENSE` — or use a self-hosted runner with Unity already
   activated and drop the licence env vars.

## Roadmap

- **Next:** bake applied scenes + demote Apply Everything to a repair
  tool; audio pass (mixer, SFX, music intensity); Input System action
  map (rebinding, proper gamepad abstraction, rumble); companion
  prefabs (Rusty/Bolts) against a defined interface; game-feel pack
  (coyote time, jump buffer, screen shake, hit-stop).
- **Then:** events over HUD polling + TMP migration; box pooling after
  a `Block` reset pass; `BoxData` assets become the runtime source;
  renderer decision revisited with screenshots; prefab-ify the runtime
  builders; PlayMode smoke test in CI.
- **Later:** boss framework (Construct Conductor), Gears upgrade shop,
  companion health/repair loop, save system, build/release pipeline.

## Credits

- **Arrafy Prappo** — design, gameplay systems, Sorter, UI/HUD, tooling
- **Pretom** — companions (Rusty, Bolts, drone) and box variants

## License

MIT — see [LICENSE](LICENSE). Copyright (c) 2026 Arrafy Prappo.
