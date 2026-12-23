# Equipment shop (expansion stream E)

Alien Shooter style gear shop: permanent hazard-counter gear in four
equip slots (Hat / Gloves / Boots / Suit, one each) plus two stackable
consumables. Prices assume ~50 Gears/run and 20-75 Gears/sector clear.

## Items

| Item | Slot | Price | Effect |
| --- | --- | ---: | --- |
| Thermal Suit | Suit | 280 | Fire boxes cannot burn you |
| Radiation Suit | Suit | 320 | Radiation: no damage, no slow |
| Gear Magnet | Suit | 180 | Pickup/bonus radius +1.5, delivery zones +0.3 |
| Ice Cleats | Boots | 180 | Ice-floor grip, ice boxes cannot slow |
| Magnet-Proof Boots | Boots | 220 | Conveyor / magnetic-pull resistance |
| Dash Boots | Boots | 200 | Dash cooldown x0.70 |
| Double Jump Jets | Boots | 450 | Double jump unlock |
| Headlamp | Hat | 150 | Light2D radius (bright in blackout) |
| Reinforced Hard Hat | Hat | 240 | 2 shield charges per run |
| Insulated Gloves | Gloves | 200 | Magnetic disrupt immunity |
| Magnet Gloves | Gloves | 160 | Catch radius +0.35 |
| EMP Grenade | Use | 60 | [Q] clear all falling boxes (max stack 5) |
| Companion Repair Kit | Use | 40 | [G] reboot offline companions (max stack 5) |

Buying permanent gear auto-equips it. Consumables are not consumed when
they would do nothing (no falling boxes / companions already online).

## Controls

Checked against `PlayerInputReader` (Headbutt = J / pad Y, Run =
Shift / pad X+B, Catch = E / RB, Dash = L / LB in the movement stream):

- EMP Grenade: **Q** / gamepad **D-pad Up**
- Companion Repair Kit: **G** / gamepad **D-pad Left**

## Persistence and shared keys

- `bf_equipment_v1` — JSON: owned ids, equipped id per slot, counts.
- `bf_gears_meta` — Gears wallet (int). If a `MetaGears` type with
  static `Get/Add/Spend` exists after the merge, the shop uses it via
  reflection so a cached balance is never overwritten.
- Written on equip change: `bf_catch_radius_bonus`,
  `bf_gear_magnet_bonus`, `bf_dash_cooldown_mult` (0.70 with Dash
  Boots, reverted to 1.0 on unequip; only touched once Dash Boots have
  been equipped), `bf_unlock_doublejump = 1` while Jets are equipped
  (never cleared here, so a separately bought unlock survives).

## Coordinator merge hooks

1. **Dash multiplier**: if the upgrades stream also writes
   `bf_dash_cooldown_mult`, combine multiplicatively
   (final = upgrade x equipment) instead of overwriting.
2. **Sector runtime** should read `EquipmentState` flags and skip the
   effect at the source for the cleanest feel:
   - ice-floor friction: `IceCleatsEquipped` (runtime damping in
     `EquipmentEffects.FixedUpdate` is the fallback),
   - conveyor drag / magnetic pull on the player: `ConveyorResist` /
     `MagnetPullResist`,
   - blackout darkness: `HeadlampEquipped` (the lamp itself reads
     `SectorEffects.Blackout` by reflection and brightens).
   `SectorEffects.IceFloor / ConveyorFloor / Blackout` static bools are
   already polled by reflection; no code change needed there.
3. **Pause vs shop Esc**: `GameManager` toggles pause on Esc/P. While
   `EquipmentShopUI.Instance.IsOpen`, suppress pause handling, or Esc
   closing the shop between sectors will also toggle pause.
4. **Between sectors**: call `EquipmentShopUI.Open(onClose)`; it freezes
   and restores `Time.timeScale` itself.
5. **Playfield width**: add `playfieldColumns` to `SectorDefinition`
   and call `PlayfieldWidthConfig.SetWidth(columns)` before loading
   the game scene (`SetWidth(11)` for base sectors; base stays
   11 x 0.95 = 10.45). `GridManager.Awake` and the player clamp
   already read it, and camera framing re-applies on scene load.
   Wider than 11 also needs delivery zones/companions (base
   x +/-6.6 / +/-6.85)
   moved outward.
6. **Gear pickup attraction** (if sectors add pickups): read
   `bf_gear_magnet_bonus` / `EquipmentState.GearMagnetBonus`.
7. **Catch radius**: wired standalone via the magnet catch trigger;
   `bf_catch_radius_bonus` is also published, and a
   `catchRadius`-style float field on `PlayerInteractor` would be
   picked up by reflection if one is added.

## Files

- `EquipmentCatalog.cs` — item data (EditMode-tested).
- `EquipmentState.cs` — persistence, wallet, derived flags/prefs.
- `EquipmentShopUI.cs` — full-screen shop (menu + between sectors).
- `EquipmentEffects.cs` — self-spawning runtime: immunities, guards,
  headlamp, consumable input, HUD overlay, sector-flag reflection.
- `EquipmentGuards.cs` — hard-hat shield plate, magnet catch field.
- `PlayfieldWidthConfig.cs` — sector playfield width + camera framing.

Small edits outside this folder: `PlayerStatus` (immunity flags +
granular clears + slow source), `MainMenuUI` (EQUIPMENT button),
`GridManager` / `PlayerController` (playfield width, one line each).
