# BlockFall — Sorter character, boxes & effects: setup guide

Everything here is **additive**: no existing script was changed. The new code
only runs when you attach the components below, so if anything looks wrong you
can remove the components (or revert the commit) and the game is back to the
checkpoint exactly as it was.

## What was added

| File | What it does |
|---|---|
| `Scripts/Character/SorterVisualBuilder.cs` | Builds The Sorter model from primitives at runtime (big yellow hard hat, teal shirt, orange hi-vis vest, navy pants, boots, gloves) |
| `Scripts/Character/SorterAnimator.cs` | Procedural animation: idle breathe/blink, run cycle, jump stretch, fall pose, land squash, crouch, headbutt, hurt, carry, deliver |
| `Scripts/Character/SorterDebugTester.cs` | Preview keys (editor only): H / C / J / V / P |
| `Scripts/Character/BlockFallMaterials.cs` | Shared material helper (URP Lit, Standard fallback) |
| `Scripts/Effects/BlockFallEffects.cs` | Particle bursts, floating text, warning telegraph disc |
| `Scripts/Boxes/BoxType.cs` | Box type enum + gameplay data (damage, headbutt, catch effect) |
| `Scripts/Boxes/BoxVisualBuilder.cs` | Builds all 8 box looks from primitives |
| `Scripts/Boxes/BoxFallAnimator.cs` | Release wobble, speed lines, warning shadow, landing squash + dust |

## Step 1 — Put the Sorter on the Player (2 minutes)

1. Open the project in Unity and open **Assets/Scenes/GameScene**.
2. In the **Hierarchy** (left panel), click **Player**.
3. In the **Inspector** (right panel), click **Add Component**.
4. Type `SorterVisualBuilder`, click it. Repeat for `SorterAnimator` and
   `SorterDebugTester`.
5. Press **Play** (top centre). The Sorter appears on the player and idles,
   blinks, and runs/jumps/crouches with your existing controls.
6. The old placeholder capsule is still visible inside him. To hide it:
   select Player, find **Sorter Visual Builder** in the Inspector, and tick
   **Hide Existing Renderers**. (Or select Player and untick the checkbox
   next to **Mesh Renderer** — same thing, your choice.)
7. If he looks too big/small, adjust **Visual Scale** on SorterVisualBuilder
   (1 = fills the 2-unit capsule).

## Step 2 — Preview the animations (while Play is running)

Click on the **Game** tab first so it has keyboard focus, then:

- **H** — headbutt (dip → hat thrust → recover, hat flash, star burst)
- **C** — toggle carry pose (arms up) + pickup sparkle
- **J** — hurt (red flash, knockback tilt, hat wobble, "-1" popup)
- **V** — deliver toss + sparkle + "+10" popup
- **P** — pickup sparkle + "CAUGHT!" popup

Run left/right, jump, fall and crouch (Ctrl/S) to see the automatic poses.

## Step 3 — Try the box looks (optional preview)

The boxes are not wired into the spawner yet (that is gameplay logic, next
step). To preview a look quickly:

1. In the Hierarchy, right-click → **Create Empty**, name it `BoxPreview`.
2. Add this tiny test via any script, or ask for the spawner hookup:
   `BoxVisualBuilder.Build(BoxType.Fire, transform);` inside a `Start()`.
3. Valid types: `Useful, Light, Medium, HeavyIron, Fire, Ice, Radiation,
   Magnetic`. Default size 0.7 matches the current grid cell.

When a block spawns for real, the hookup will be: build the visual as a child
of the block, then add `BoxFallAnimator` to the block — it auto-detects
landing from the existing `Block.isLanded` and shows the warning telegraph at
the landing cell. No changes to `Block.cs` are needed.

## Step 4 — Triggering from gameplay code (for later)

```csharp
SorterAnimator anim = player.GetComponent<SorterAnimator>();
anim.PlayHeadbutt();          // when the hat connects with a block
anim.PlayHurt();              // when PlayerHealth takes damage
anim.SetCarrying(true);       // caught a useful box
anim.PlayDeliver();           // handed it to Rusty/Bolts

BlockFallEffects.HeadbuttBurst(block.transform.position);
BlockFallEffects.PickupSparkle(player.transform.position + Vector3.up);
BlockFallEffects.DeliverSparkle(companion.transform.position);
BlockFallEffects.FloatingText(pos, "+10", Color.green);
```

## Failsafe — get back to the exact checkpoint

The state before this work is tagged **`checkpoint-2026-12-23-pre-character`**
(commit `7a65b97`). This work lives on branch **`feature/sorter-character`**
and has **not** been pushed.

- Just look at the old state: `git checkout checkpoint-2026-12-23-pre-character`
- Go back to this work: `git checkout feature/sorter-character`
- Throw this work away completely:
  `git checkout main` then `git branch -D feature/sorter-character`
  (the checkpoint tag and main are untouched either way)

In Unity, if the scene was saved with the new components attached and you
revert the code, Unity will show "Missing Script" on Player — select Player
and remove those components, or restore the scene with
`git checkout checkpoint-2026-12-23-pre-character -- Assets/Scenes/GameScene.unity`.

## Known risks / unverified

- This code was written without Unity available, so the first compile happens
  on your desktop. It uses only built-in UnityEngine APIs (Unity 6:
  `rb.linearVelocity`). If the Console shows a red error, send a screenshot
  of it and it will be fixed.
- Proportions are tuned to the current Player (capsule height 2, scale 0.8).
  If you resize the player, use **Visual Scale** to compensate.
- The warning telegraph is a disc facing the camera at the landing cell
  (a ground shadow would be edge-on in side view). Tell me if you prefer a
  vertical column highlight instead.
