# BlockFall expansion

The expansion turns the endless shift into a small campaign with a
meta economy: five sectors with environmental rules, a boss finale,
enemy machines, permanent upgrades, an equipment shop with sector
counters and consumables, per-run stage-up choices, local co-op, and
retention (stars, daily challenge, achievements, records). Everything
is code-built and self-bootstrapping — **BlockFall → Apply Everything
(Menu+Game)** also places the systems in the scenes for visibility,
but each one creates itself at runtime if setup was never re-run.

Base geometry is unchanged everywhere: drop zone **11 columns ×
0.95 = 10.45 units** (boxes 0.88, depth pass), delivery zones at
x = ±6.6, companions at x = ±6.85, spawn height 8.2, camera design
18.0 × 10.125 (arena fills screen width; grid/zones/clamp unchanged).

## Systems overview

| System | Where | What it does |
| --- | --- | --- |
| Movement | `PlayerController`, `PlayerInteractor`, `MovementUnlocks` | Dash with i-frames, unlockable double jump, wall-slide/wall-jump, ground-pound, carry-throw aiming |
| Co-op | `CoopManager` | P2 drops in any time and drives Rusty or Bolts directly |
| Sectors | `Sectors/` (`SectorCatalog`, `SectorRuntime`, `SectorSession`) | 5-sector campaign, goals, stars, hazards, complete screen |
| Retention | `SaveSystem`, `DailyChallenge`, `Achievements` | Unlocks/stars, daily challenge, 13 achievements, endless bests, last-10 run history |
| Enemies | `Enemies/` (`EnemyDirector`, machines, `TauntSystem`) | Sweeper, magnet crane, forklift, two drones; Optimizer taunts |
| Boss | `BossEncounter` | Construct Conductor, Sector 1 finale |
| Upgrades | `Upgrades/` (`UpgradeCatalog`, `UpgradeApplier`, `RunUpgradeSystem`) | 8 permanent 3-level upgrades + 1-of-3 run choice per stage up |
| Equipment | `Equipment/` (`EquipmentCatalog`, `EquipmentState`, `EquipmentEffects`) | Hat/Gloves/Boots/Suit shop, sector counters, consumables |
| Wallet | `MetaGears` (canonical), `GearsWallet` (sector view) | One persistent Gears balance shared by both shops and rewards |

### The Gears economy (single owner, no double-banking)

- **Run Gears** (`GameManager.Gears`) are earned inside a shift.
- **`UpgradeApplier.BankRunEarnings()` is the only place run earnings
  become meta Gears**, once per run: run Gears 1:1 + 1 per 50 Score +
  2 per stage past stage 1 (`MetaGears.ComputeEarned`; a typical
  shift banks ~50). It fires on game over, on sector/daily completion
  (called by `SectorRuntime`), or as partial progress if the scene is
  left mid-run.
- **Sector code deposits only its bonus** on top: first clear
  `gearsReward + 5 × stars`, replay `5 + stars`, daily 25 (first clear
  today) or 5. It never deposits run Gears again.
- **One balance:** `MetaGears` in PlayerPrefs `bf_gears_meta`.
  `GearsWallet` and `EquipmentState` delegate to it. A pre-unification
  `SaveData.gearsBalance` is moved into `MetaGears` exactly once
  (flag `gearsMigratedToMeta` in the save) by
  `GearsWallet.EnsureMigrated()`, which the upgrade bootstrap runs on
  every scene load, before any shop can open.
- Lifetime earned (for the Gear Hoarder achievement) is tracked in
  the save by watching `MetaGears` balance increases; the migration
  deposit is excluded because those Gears were counted when earned.

### Dash cooldown (two writers, no clobbering)

Oiled Boots (upgrades) write `bf_dash_mult_upgrades`
(1 / 0.85 / 0.70 / 0.55); Dash Boots (equipment) write
`bf_dash_mult_equipment` (0.70 equipped, else 1).
`PlayerController.EffectiveDashCooldown` multiplies both, each
clamped 0.3..1 and the product clamped 0.3..1 — max stack is
0.55 × 0.70 = 0.385 of the 1.2 s base. The old shared
`bf_dash_cooldown_mult` key is retired; writers delete it.

Double jump is grant-only from either source (Spring Soles upgrade or
Double Jump Jets): neither unequipping nor lacking the other revokes
it (`bf_unlock_doublejump`).

## Controls

### Player 1 (the Sorter)

| Action | Keyboard | Gamepad (Xbox layout) |
| --- | --- | --- |
| Move | A / D (← / → also work solo; suppressed in co-op so P2 owns arrows) | Left stick / D-pad |
| Run | Shift | X or B / left trigger |
| Jump | Space or W | A |
| Headbutt | J (a jump into a box from below) | Y |
| Crouch | S, Ctrl or C | Left stick down / D-pad down |
| Catch | E or K (hold) | RB / right trigger (hold) |
| Dash (i-frames) | L or Left Alt | LB |
| Throw carried box | Hold F to aim (W/S steer), release to throw | Hold right-stick press, release |
| Ground-pound | Tap crouch mid-air | Tap stick down mid-air |
| Wall-slide / wall-jump | Hold toward a stack mid-air, then jump | Same |
| EMP Grenade (consumable) | Q | D-pad up |
| Companion Repair Kit (consumable) | G | D-pad left |
| Pause | Esc or P | Start |

Esc-pause is suppressed while either shop is open or the sector
complete screen is showing — those modals own Esc and the freeze.
Stage-up run choices re-pause if Esc is pressed behind them.

### Player 2 (co-op companion driver)

Join any time: **Numpad 0 / Right Ctrl**, or any button on a second
gamepad. P2 starts on the companion nearer P1.

| Action | Keyboard | Gamepad 2 |
| --- | --- | --- |
| Move / aim | ← / → move, ↑ / ↓ aim height | Left stick / D-pad |
| Catch / throw | Hold Right Ctrl or Numpad 0 to catch (empty hands) or aim (carrying), release to throw | Hold X, release to throw |
| Deliver | Numpad 1 (standing on either pad) | B |
| Hop | ↑ (not carrying) | A |
| Swap companion | Numpad 2 | Y |
| Drop out | Hold Backspace / Numpad . for 0.8 s | Hold Back/Start, or unplug |

While P2 drives a companion it catches any box type (Heavy Iron costs
it 1 HP; hazards bite Rusty, Bolts is built for them), delivers to
either pad, and throws as a friendly projectile. Offline companions
cannot move until they reboot — swap or wait.

## Sectors

Menu **SECTORS** opens the campaign map (plus Daily and Records).
**PLAY** is Endless. Clearing a sector unlocks the next; stars are
1 for clearing, +1 for finishing at ≥60% HP, +1 for beating par
(Sector 3: 8+ deliveries instead, since survival is the clock).

| # | Sector | Goal | Par | Hazard | Featured boxes | Clear bonus (first) | Width |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | Warehouse | Score 300, then boss | 150 s | None | — | 20 + 5/star | 11 cols |
| 2 | Cold Storage | Deliver 14 | 180 s | Ice floor: slide/drift | Ice (45% of hazards) | 30 + 5/star | 11 cols |
| 3 | Furnace Line | Survive 120 s | — | Conveyor drag + flame vents | Fire (40%) | 40 + 5/star | 11 cols |
| 4 | Magnetic Bay | Score 500 | 210 s | Magnets curve falling boxes | Magnetic (45%) | 50 + 5/star | 11 cols |
| 5 | Blackout Depot | Deliver 16 | 210 s | Darkness, spotlights, bright telegraphs | Radiation (25%) | 75 + 5/star | 11 cols |

Spawn pace and hazard share also tighten per sector
(`spawnIntervalScale` 1.0 → 0.85, `hazardWeightDelta` 0 → +0.12).

`SectorDefinition.playfieldColumns` (default 11) is applied by
`SectorSession` before GameScene loads; Endless/Daily reset to 11.
All five shipped sectors are 11. **Widening a sector
later is catalog data plus one more step:** delivery zones
(x = ±6.6), companions (x = ±6.85), background pads and sector props
are fixed-x and must move outward, or outer columns overlap them.
`PlayfieldWidthConfig` already re-frames the camera and player clamp
for 8–13 columns.

### Equipment counters in sector hazards

`SectorRuntime` reads `EquipmentState` directly:

- **Ice Cleats** — ice-floor drift skipped entirely (and ice-box slow
  immunity via `PlayerStatus`).
- **Magnet-Proof Boots** — conveyor player-push skipped; magnet curve
  on falling boxes weakened to ×0.4.
- **Headlamp** — blackout overlay alpha 0.58 → 0.30 and ambient
  light 0.35× → 0.65×, on top of the lamp itself.

## Enemies and boss

`EnemyDirector` schedules machines against stage/time: 20 s grace,
≥5 s between spawns, concurrency cap 2 early → 4 deep, one per kind.
Spawns pause during the boss (`BossModeActive`), behind the sector
complete screen and while a shop is open (`SuppressSpawns`, owned by
`SectorRuntime` in GameScene). One headbutt-launched box shoots a
drone down; launched boxes also damage companions, so aim matters.

| Machine | From | Behaviour |
| --- | --- | --- |
| Sweeper Bot | Stage 2 | Floor patrol; shoves the top block of low stacks one column sideways |
| Fast Dropper drone | Stage 3 | Hovers and drops telegraphed boxes faster than the spawner |
| Magnet Crane | Stage 3 | Ceiling rail; locks on while you carry, steals the box, drops it in a random column |
| Sniper drone | Stage 4 | Tracks you with a lens barrel, then drops on your column |
| Rogue Forklift | Stage 4 | Horn + lane telegraph, then charges across the floor (2 damage + knockback; jump it) |

**Construct Conductor (Sector 1 boss).** Reaching Sector 1's score
goal summons the gantry-crane boss instead of completing the sector;
the sector completes when it falls (if the boss cannot start, the
sector completes normally). Normal spawns pause; the boss conducts
box volleys on the beat, adds a floor sweep and magnet pull in
phase 2, and enrages in phase 3 (health thirds; 12 HP). Periodically
it lowers its glowing core into launch range — launched boxes are
the only weapon (1 damage, Heavy Iron 2; armoured hits clang off).
Victory pays +300 Score / +15 run Gears (banked with the run),
reports the boss kill achievement, and the Optimizer taunts.
Dying to the boss is a normal game over; run earnings still bank.

The Optimizer (`TauntSystem`) comments on starts, hurts, combos,
companion outages, stage ups, the boss and sector clears — one line
at a time, high-priority events jump the cooldown.

## Permanent upgrades (UPGRADES shop)

Paid in meta Gears, 3 levels each, applied live by `UpgradeApplier`.
Maxing everything costs 3,880 Gears — a long-term sink at ~50/run.

| Upgrade | L1 / L2 / L3 cost | Effect |
| --- | --- | --- |
| Hard Hat Shield | 80 / 200 / 400 | Block 1 / 2 / 3 damaging boxes per stage (refills each stage) |
| Magnet Gloves | 40 / 100 / 220 | Catch reach +0.30 / +0.60 / +0.95 |
| Oiled Boots | 40 / 90 / 180 | Dash cooldown −15% / −30% / −45% (stacks with Dash Boots) |
| Auto-Dodge | 50 / 120 / 240 | Companions dodge 25% / 45% / 65% of launched boxes |
| Gear Magnet | 50 / 120 / 260 | +15% / +30% / +50% bonus run Gears (fraction carried) |
| Spring Soles | 150 / 260 / 420 | Double jump; then +15% / +30% double-jump power |
| Extra Heart | 60 / 140 / 300 | +2 / +4 / +6 max HP (heals the gain) |
| Combo Keeper | 40 / 100 / 220 | Combo window +1 s / +2 s / +3 s |

**Run choices:** every stage up pauses for a 1-of-3 pick
(Common 62% / Rare 30% / Epic 8% per slot, no duplicates, heals not
offered at full HP): move speed, catch reach, score bonus, heal,
combo window, shield charge, and Epic combos. They stack and last
until the scene reloads.

## Equipment shop (EQUIPMENT)

Alien-Shooter style: buy permanent gear that counters sector hazards
(auto-equips on buy; one item per slot, previously equipped stays
owned), plus stackable consumables (max 5 each). Same Gears balance
as upgrades.

| Item | Slot | Price | Effect |
| --- | --- | --- | --- |
| Headlamp | Hat | 150 | Lights the floor; thins Blackout Depot darkness (overlay 0.58 → 0.30) |
| Reinforced Hard Hat | Hat | 240 | 2 shield charges per run; a charge breaks a falling box that would hit you |
| Insulated Gloves | Gloves | 200 | Magnetic boxes cannot disrupt your suit |
| Magnet Gloves | Gloves | 160 | Catch reach +0.35 (catch field above the hat) |
| Ice Cleats | Boots | 180 | No ice-floor drift; ice boxes cannot slow you |
| Magnet-Proof Boots | Boots | 220 | No conveyor push; magnet curve ×0.4 |
| Dash Boots | Boots | 200 | Dash cooldown ×0.70 (stacks with Oiled Boots) |
| Double Jump Jets | Boots | 450 | Double jump (grant-only, same unlock as Spring Soles) |
| Thermal Suit | Suit | 280 | Fire boxes cannot set you burning |
| Radiation Suit | Suit | 320 | Radiation boxes deal no damage and no slow |
| Gear Magnet | Suit | 180 | Wider delivery-zone radius (+0.3 zone half-width) |
| EMP Grenade | Consumable | 60 | Q / D-pad up: fries every falling box on screen |
| Companion Repair Kit | Consumable | 40 | G / D-pad left: instantly reboots offline companions (not consumed if both online) |

Note the deliberate overlaps with upgrades (Magnet Gloves, Gear
Magnet, double jump, hat shields): equipment is the per-slot,
swap-before-the-sector version; upgrades are always-on levels. Both
shield sources can be live at once.

## Retention

- **Campaign:** sector unlocks + best stars per sector.
- **Daily challenge:** date-seeded modifier (Ice Rain, Iron Rush,
  Fire Sale, Magnet Storm, Radiation Leak, Useful Surge) with a
  350–550 score goal; same for everyone on the day, best score and
  clear recorded per date, 25-Gear first-clear bonus.
- **Endless:** best score/stage/time.
- **Records:** last 10 runs (mode, result, score, Gears, stage,
  deliveries, best combo, time).
- **Achievements (13):** deliveries 1/25/100/500, combo ×4, combo
  streak 12, first sector, all sectors, flawless sector, daily clear,
  Endless 1000, 250 lifetime meta Gears, boss kill. Toasts pop on
  unlock.

## Save keys (PlayerPrefs)

| Key | Type | Owner | Contents |
| --- | --- | --- | --- |
| `bf_gears_meta` | int | `MetaGears` | **Canonical meta-Gears balance** |
| `bf_save_v1` | JSON | `SaveSystem` | Unlocks, stars, lifetime Gears, achievements, bests, daily, history; legacy `gearsBalance` + `gearsMigratedToMeta` flag |
| `bf_upgrades_v1` | JSON | `UpgradeCatalog` | Owned permanent-upgrade levels |
| `bf_equipment_v1` | JSON | `EquipmentState` | Owned/equipped gear, consumable counts |
| `bf_dash_mult_upgrades` | float | `UpgradeApplier` | Oiled Boots dash multiplier |
| `bf_dash_mult_equipment` | float | `EquipmentState` | Dash Boots dash multiplier |
| `bf_unlock_doublejump` | int | `MovementUnlocks` | Double-jump grant (either source) |
| `bf_doublejump_power_mult` | float | `UpgradeApplier` | Mirror of Spring Soles power scale (applied to the controller directly) |
| `bf_catch_radius_bonus` | float | `EquipmentState` | Mirror of Magnet Gloves bonus (guard reads state directly) |
| `bf_gear_magnet_bonus` | float | `EquipmentState` | Mirror of Gear Magnet bonus (effects read state directly) |
| `bf_music`, `bf_sfx`, `bf_quality`, `bf_fullscreen`, `bf_vibration` | mixed | `BlockFallSettings` | Settings |

Retired keys, deleted by their writers on next write:
`bf_dash_cooldown_mult`, `bf_equip_dash_written`.

## Known deferrals

- **Depth lanes:** assessed and deliberately not implemented. The
  grid, catch/headbutt checks, push and delivery zones all assume
  the z = 0 plane, so a lane shift would either dodge every box
  (trivialising the drop zone) or keep catching on lane 0 while
  looking elsewhere. Revisit only with a grid/catch redesign.
- **Wider sectors:** `playfieldColumns` plumbing is live, but all
  sectors stay at 8 until zones/companions/props move outward with
  the width (see Sectors above).
- **Between-sector shop flow:** shops open from the main menu today;
  the complete screen goes Next/Replay/Menu. `EquipmentShopUI.Open`
  and `UpgradeShopUI.Show` already accept an on-close callback for a
  between-sector stop.
- **Bosses beyond Sector 1:** only the Conductor exists;
  `BossEncounter.AutoTriggerStage` can summon it by stage in Endless
  but defaults off.
- **Reflection leftovers, on purpose:** equipment headlamp Light2D
  (URP assembly is not referenced by the Runtime asmdef) and camera
  framing re-apply. Wallet, dash, sector flags and double jump are
  all direct references now (single `BlockFall.Runtime` assembly).
- **Catch-radius pref mirrors** (`bf_catch_radius_bonus`,
  `bf_gear_magnet_bonus`, `bf_doublejump_power_mult`) are written for
  future readers; current effects read state/controller directly.

## Desktop test checklist (first Play)

Setup: open in Unity 6000.6.5f1, run **BlockFall → Apply Everything
(Menu+Game)**, press Play from MainMenu. Watch the Console — this
pass was written and statically reviewed without Unity.

- [ ] Compiles clean; menu shows PLAY / SECTORS / UPGRADES /
      EQUIPMENT / SETTINGS / QUIT, daily hint, controls hint
- [ ] SECTORS: map shows Sector 1 unlocked, 2–5 locked, Gears balance;
      Daily and Records open and close
- [ ] Sector 1: goal pill counts to 300, then the Construct Conductor
      arrives (banner, health bar, volleys); normal spawns pause
- [ ] Boss: core exposes periodically; launched boxes damage it,
      armoured hits clang; on defeat the sector completes, stars +
      clear bonus show, Sector 2 unlocks, taunt fires once
- [ ] Die to the boss once: SHIFT OVER, run Gears still banked
      (check balance in either shop — both shops show the same number)
- [ ] Complete screen: Esc does not pause/unpause behind it;
      Next / Replay / Menu all work, time resumes
- [ ] Sector 2 ice floor slides; buy/equip Ice Cleats, replay:
      no drift. Same pattern: Magnet-Proof Boots in Sectors 3–4,
      Headlamp visibly thins Sector 5 darkness
- [ ] Sectors 3/4/5 goals, vents, magnet curve, blackout telegraphs
      all read clearly; complete each once
- [ ] Enemies appear from stage 2 (sweeper), 3 (dropper, crane),
      4 (sniper, forklift); none spawn behind complete screen/shop
- [ ] UPGRADES: buy Oiled Boots + equip Dash Boots, dash cooldown is
      visibly shorter than either alone; Spring Soles double jump
      works, Jets also grant it, unequipping Jets keeps it
- [ ] Stage up: 1-of-3 run choice pauses, pick applies, Esc behind
      the choice does not unpause the game
- [ ] EQUIPMENT: buy/equip/unequip every slot, preview recolours,
      consumables stack to 5; EMP (Q) clears falling boxes, Repair
      (G) reboots an offline companion and is not wasted when both
      are online; Esc closes the shop without toggling pause
- [ ] Movement: dash i-frames pass through a falling box, wall-slide
      and wall-jump on a tall stack, ground-pound breaks a Light/Ice
      stack top, throw aim arc + release
- [ ] Co-op: P2 joins (Numpad 0 / second pad), drives a companion,
      catches/delivers/throws/swaps, drops out cleanly; P1 arrows
      suppressed while P2 is in
- [ ] Daily: goal/modifier match the menu hint; clear pays 25 once,
      replay pays 5; Endless bests and Records update
- [ ] Quit and relaunch: balance, unlocks, stars, upgrades, equipment
      and achievements all persist; balance is not doubled
- [ ] EditMode tests pass (Window → General → Test Runner), including
      `ExpansionLogicTests` and `EquipmentCatalogTests`
