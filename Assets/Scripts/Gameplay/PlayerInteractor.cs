using BlockFall.Audio;
using BlockFall.Boxes;
using BlockFall.Character;
using BlockFall.Companions;
using BlockFall.Effects;
using BlockFall.Feel;
using BlockFall.Input;
using UnityEngine;

namespace BlockFall.Gameplay
{

    /// <summary>
    /// Catch / carry / deliver / push / carry-throw for The Sorter.
    /// Block.cs decides headbutt vs catch vs damage on contact and calls
    /// TryCatch here. A landed box can also be lifted: press Catch
    /// (E/K, right shoulder/trigger) while grounded near a landed
    /// stack-top (adjacent column, same column, or the top stood on),
    /// or hanging from a stack climb near its top (PlayerController),
    /// and the topmost landed block becomes the carried box,
    /// delivered/thrown as usual.
    /// Only stack-tops lift, so a buried box must be uncovered first;
    /// Heavy Iron lifts too but stuns via its catch effect, unlike a
    /// falling Heavy Iron which cannot be caught at all.
    /// Delivery: walk into a side zone (LeftZone = Rusty,
    /// Score for useful boxes; RightZone = Bolts, Gears for hazards;
    /// wrong zone still accepts for a small reward).
    /// Push: walk into a landed top block to shove it one column sideways.
    /// Carry-throw: while carrying, HOLD Throw (F / right stick press)
    /// or hold Catch (E/K/RB/RT) to aim — move input flips the aim side,
    /// W/S (Up/Down, stick Y) raises/lowers the arc, a dotted trajectory arc
    /// previews it — and RELEASE to throw the carried box as a friendly
    /// projectile (ThrownBox). Landing it on a companion delivers it
    /// with the same rewards as walking it in (AwardDelivery).
    /// </summary>
    public class PlayerInteractor : MonoBehaviour
    {
        [Header("Zones (auto-found by name if empty)")]
        public Transform leftZone;
        public Transform rightZone;
        public float zoneHalfWidth = 1.15f;  // zones ~2.2 wide at x=+/-6.6   // deliver when this close to zone centre

        [Header("Push")]
        public float pushCooldown = 0.35f;

        [Header("Landed pickup (Catch press)")]
        [Tooltip("Horizontal reach from box centre: adjacent column centre is 0.95.")]
        public float pickupRangeX = 1.3f;
        [Tooltip("Vertical reach from box centre: covers the top stood on (~1.57 below) and a top one row overhead.")]
        public float pickupRangeY = 1.75f;

        [Header("Carry-throw")]
        public float throwSpeed = 11.5f; // legacy mid-charge reference
        public float throwMinSpeed = 6.5f;   // tap: short lob
        public float throwMaxSpeed = 17.5f;  // full hold: far throw
        public float throwChargeTime = 1.1f; // seconds hold to full
        public float throwMinAngle = 12f;   // degrees above horizon
        public float throwMaxAngle = 78f;
        public float throwAimRate = 65f;    // degrees per second of aim input

        public bool IsCarrying { get { return carriedType.HasValue; } }
        public BoxType? CarriedType { get { return carriedType; } }
        /// <summary>True while holding Throw/Catch to aim a carry-throw.
        /// PlayerController slows movement and suppresses jump/crouch
        /// while this is set so W/S can steer the arc.</summary>
        public bool IsAiming { get { return aiming; } }
        /// <summary>Current aim angle 0..1 (min..max), for the animator.</summary>
        public float AimAngle01
        {
            get
            {
                return Mathf.InverseLerp(throwMinAngle, throwMaxAngle,
                                         aimAngle);
            }
        }
        public float AimFacing { get { return aimFacing; } }
        /// <summary>FIFA-style hold charge 0..1 while aiming.</summary>
        public float ThrowCharge01 { get { return aiming ? charge01 : 0f; } }

        BoxType? carriedType;
        GameObject carriedVisual;
        SorterAnimator animator;
        PlayerStatus status;
        PlayerController controller;
        PlayerInputReader input;
        float pushTimer;
        float pickupHintTimer = 0.35f;
        bool hasLiftedLanded; // "CATCH: LIFT" hint retires after first lift

        // Carry-throw aim state.
        bool aiming;
        bool aimViaCatch;        // aim started with Catch (vs Throw key)
        float aimAngle = 45f;
        float aimFacing = 1f;
        TrajectoryPreview trajectory;
        float charge01;
        GameObject powerMeter; Transform powerFill; Material powerMat;

        void Awake()
        {
            animator = GetComponent<SorterAnimator>();
            status = GetComponent<PlayerStatus>();
            if (status == null) status = gameObject.AddComponent<PlayerStatus>();
            controller = GetComponent<PlayerController>();
            input = GetComponent<PlayerInputReader>();
            if (leftZone == null) { GameObject z = GameObject.Find("LeftZone"); if (z) leftZone = z.transform; }
            if (rightZone == null) { GameObject z = GameObject.Find("RightZone"); if (z) rightZone = z.transform; }
        }

        void Update()
        {
            if (GameManager.Instance != null
                && (GameManager.Instance.IsPaused || GameManager.Instance.IsGameOver))
                return;
            pushTimer = Mathf.Max(0f, pushTimer - Time.deltaTime);
            if (input == null) input = PlayerInputReader.Instance;
            UpdateThrowAim();
            CheckLandedPickup();
            CheckDeliver();
            CheckPush();
        }

        // ---------- catch / carry ----------

        /// <summary>Called by Block when a catchable box lands on the hat,
        /// and by CheckLandedPickup when a landed stack-top is lifted
        /// (lifted only changes the popup wording).</summary>
        public bool TryCatch(BoxType type, bool lifted = false)
        {
            if (IsCarrying) return false;
            carriedType = type;
            carriedVisual = BoxVisualBuilder.Build(type, transform, 0.80f);
            carriedVisual.name = "BF_CarriedBox";
            carriedVisual.transform.localPosition = new Vector3(0f, 1.75f, 0f);
            // Carry sprite frames already hold a box; hide the overhead
            // primitive so it does not double up.
            foreach (Renderer r in carriedVisual.GetComponentsInChildren<Renderer>())
                r.enabled = false;
            if (animator != null) animator.SetCarrying(true);
            AudioManager.SfxAt(SfxId.CatchPop, transform.position, 0.95f);
            CameraShake.AddTrauma(0.05f);
            ComboTracker combo = ComboTracker.Ensure();
            combo.CountCatch();
            combo.RegisterAction(transform.position + Vector3.up * 1.3f);
            BlockFallEffects.PickupSparkle(transform.position + Vector3.up * 1.3f);
            BlockFallEffects.FloatingText(transform.position + Vector3.up * 1.9f,
                lifted ? "LIFTED!" : "CAUGHT!",
                new Color(0.45f, 1f, 0.55f), 0.9f);
            if (status != null) status.ApplyCatchEffect(type); // hazards bite while carried
            return true;
        }

        /// <summary>
        /// Enemy hook (magnet crane / boss): take the carried box away
        /// without delivering it. Returns false when hands are empty.
        /// The caller owns whatever happens to the stolen box next.
        /// </summary>
        public bool TryStealCarried(out BoxType stolen)
        {
            stolen = carriedType.HasValue ? carriedType.Value : BoxType.Medium;
            if (!IsCarrying) return false;
            ClearCarried();
            if (animator != null) animator.SetCarrying(false);
            return true;
        }

        void ClearCarried()
        {
            carriedType = null;
            if (carriedVisual != null) Destroy(carriedVisual);
            carriedVisual = null;
        }

        // ---------- deliver ----------

        void CheckDeliver()
        {
            if (!IsCarrying || aiming) return; // aiming at a pad: throw wins
            bool atLeft = leftZone != null && Mathf.Abs(transform.position.x - leftZone.position.x) < zoneHalfWidth;
            bool atRight = rightZone != null && Mathf.Abs(transform.position.x - rightZone.position.x) < zoneHalfWidth;
            if (!atLeft && !atRight) return;

            CompanionSide side = atLeft ? CompanionSide.Left : CompanionSide.Right;
            Vector3 zonePos = (atLeft ? leftZone : rightZone).position + Vector3.up * 1.2f;
            AwardDelivery(side, carriedType.Value, zonePos);
            if (animator != null) animator.PlayDeliver();
            ClearCarried();
        }

        /// <summary>
        /// The one delivery-reward path, shared by walk-in delivery,
        /// P1/P2 thrown boxes landing on a companion, and P2 delivering
        /// by hand: correct zone pays Score (useful, combo-multiplied)
        /// or Gears (hazard, flat), wrong zone pays a token +2, an
        /// offline companion halves the reward. Raises
        /// CompanionEvents.OnDelivered so the companion reacts/heals.
        /// </summary>
        public static void AwardDelivery(CompanionSide side, BoxType type,
                                         Vector3 zonePos)
        {
            BoxTypeData data = BoxTypes.Get(type);
            GameManager gm = GameManager.Ensure();
            bool correctZone = data.isHazard
                ? side == CompanionSide.Right
                : side == CompanionSide.Left;

            // Companion state via the event hub registry (no hard reference;
            // defaults to online if companions were never set up). An offline
            // companion still accepts the box, but at half reward, with a hint.
            bool companionOnline = CompanionEvents.IsCompanionOnline(side);
            string botName = side == CompanionSide.Left ? "RUSTY" : "BOLTS";
            string offlineHint = " (" + botName + " OFFLINE!)";

            ComboTracker combo = ComboTracker.Ensure();
            if (correctZone)
            {
                combo.CountDelivery();
                // Chime pitch climbs with the combo multiplier.
                int mult = combo.RegisterAction(zonePos);
                float chimePitch = 1f + (mult - 1) * 0.12f;
                if (data.isHazard)
                {
                    // Gears are economy: combo builds, gears don't multiply.
                    // Offline Bolts still recycles, at half gears.
                    int gears = companionOnline ? data.gearValue : data.gearValue / 2;
                    if (gears > 0) gm.AddGears(gears);
                    AudioManager.SfxAt(SfxId.DeliverGears, zonePos, 1f, chimePitch);
                    BlockFallEffects.FloatingText(zonePos,
                        "+" + gears + " GEARS" + (companionOnline ? "" : offlineHint),
                        companionOnline ? new Color(0.45f, 0.85f, 1f) : new Color(1f, 0.6f, 0.35f),
                        1.1f);
                }
                else
                {
                    // Offline Rusty halves the base; combo multiplies after.
                    int pts = Mathf.Max(data.scoreValue, 5);
                    if (!companionOnline) pts /= 2;
                    pts *= mult;
                    if (pts > 0) gm.AddScore(pts, zonePos);
                    AudioManager.SfxAt(SfxId.DeliverScore, zonePos, 1f, chimePitch);
                    BlockFallEffects.FloatingText(zonePos,
                        "+" + pts + (companionOnline ? "" : offlineHint),
                        companionOnline ? new Color(0.45f, 1f, 0.55f) : new Color(1f, 0.6f, 0.35f),
                        1.1f);
                }
                // An offline companion can't celebrate; the delivery chime
                // above still plays so the reward is audible.
                if (companionOnline)
                    AudioManager.SfxAt(SfxId.CompanionHappy, zonePos, 0.55f, chimePitch);
            }
            else
            {
                // Wrong robot still takes it, small reward, gentle hint.
                // No combo build (and no reset): a mistake, not a punishment.
                // Offline wrong robot: no reward at all.
                int pts = companionOnline ? 2 : 0;
                if (pts > 0) gm.AddScore(pts, zonePos);
                AudioManager.SfxAt(SfxId.CompanionSad, zonePos, 0.8f);
                BlockFallEffects.FloatingText(zonePos,
                    companionOnline ? "+2 (wrong bot!)" : "+0" + offlineHint,
                    new Color(1f, 0.8f, 0.4f), 0.9f);
            }

            BlockFallEffects.DeliverSparkle(zonePos);
            // The companion on this side reacts (excited hop / head shake /
            // hazard damage to Rusty) through the hub.
            CompanionEvents.RaiseDelivered(side, data, correctZone, companionOnline);
        }

        // ---------- landed pickup ----------

        /// <summary>
        /// Catch press while grounded (or hanging from a stack climb)
        /// and hands-free lifts the nearest landed stack-top in reach
        /// into carry (then deliver/throw as existing). From a climb
        /// hang it is always the climbed column's topmost landed
        /// block, and only once he has climbed within reach of it —
        /// midway up, the top is out of reach and Catch does nothing.
        /// Otherwise grounded-only so a Catch press meant to snatch a
        /// falling box mid-hop never grabs the stack instead; stunned
        /// hands cannot lift. Facing breaks ties between two stacks.
        /// </summary>
        void CheckLandedPickup()
        {
            bool climbHang = controller != null && controller.IsClimbing
                && !controller.IsMantling;
            if (IsCarrying || controller == null
                || (!controller.IsGrounded && !climbHang)
                || (status != null && status.IsStunned))
                return;
            Block candidate = FindLandedPickupCandidate();
            if (candidate == null)
            {
                pickupHintTimer = Mathf.Min(pickupHintTimer, 0.35f);
                return;
            }
            if (!hasLiftedLanded)
            {
                pickupHintTimer -= Time.deltaTime;
                if (pickupHintTimer <= 0f)
                {
                    pickupHintTimer = 4f;
                    BlockFallEffects.FloatingText(
                        candidate.transform.position + Vector3.up * 1.0f,
                        "CATCH: LIFT", new Color(1f, 0.9f, 0.45f), 0.65f);
                }
            }
            if (input == null || !input.CatchPressed) return;

            BoxType type = candidate.boxType;
            Vector3 pos = candidate.transform.position;
            // Hands are free (checked above), so TryCatch cannot fail
            // after the block leaves the grid.
            if (!candidate.ConsumeForPickup()) return;
            hasLiftedLanded = true;
            TryCatch(type, true); // hazard catch effects apply as usual
            BlockFallEffects.LandingDust(pos + Vector3.down * 0.4f);
            PlayerInputReader.RumbleNow(0.14f, 0.10f, 0.07f);
        }

        Block FindLandedPickupCandidate()
        {
            GridManager grid = GridManager.Instance;
            if (grid == null) return null;
            // Climb hang: the climbed column's topmost landed block,
            // if the climb has brought it within the usual reach.
            if (controller != null && controller.IsClimbing
                && !controller.IsMantling)
            {
                Block top = grid.GetTopLandedBlock(controller.ClimbColumn);
                if (top == null) return null;
                Vector3 delta = top.transform.position - transform.position;
                return Mathf.Abs(delta.x) <= pickupRangeX
                    && Mathf.Abs(delta.y) <= pickupRangeY ? top : null;
            }
            Block best = null;
            float bestScore = float.MaxValue;
            for (int col = 0; col < grid.columns; col++)
            {
                int row = grid.GetColumnHeight(col) - 1; // stack-top only
                if (row < 0) continue;
                Block block = grid.GetBlock(col, row);
                if (block == null || !block.isLanded) continue;
                Vector3 delta = block.transform.position - transform.position;
                if (Mathf.Abs(delta.x) > pickupRangeX
                    || Mathf.Abs(delta.y) > pickupRangeY) continue;
                float score = Mathf.Abs(delta.x) + 0.35f * Mathf.Abs(delta.y);
                if (Mathf.Abs(delta.x) > 0.3f
                    && Mathf.Sign(delta.x) == controller.Facing)
                    score -= 0.25f; // prefer the stack he is facing
                if (score < bestScore)
                {
                    bestScore = score;
                    best = block;
                }
            }
            return best;
        }

        // ---------- carry-throw ----------

        void UpdateThrowAim()
        {
            if (!IsCarrying || input == null)
            {
                if (aiming) StopAiming();
                return;
            }

            if (!aiming)
            {
                // Aim starts on a fresh press while already carrying, so
                // holding Catch to snatch a box never turns into an
                // accidental throw the moment it lands in his hands.
                if (input.ThrowPressed) StartAiming(false);
                else if (input.CatchPressed) StartAiming(true);
                return;
            }

            // FIFA charge: longer hold = farther throw, capped full.
            charge01 = Mathf.Clamp01(charge01
                + Time.deltaTime / Mathf.Max(0.1f, throwChargeTime));
            UpdatePowerMeter();
            // Steer: move input flips the aim side, aim-Y raises/lowers.
            if (Mathf.Abs(input.MoveX) > 0.35f)
                aimFacing = Mathf.Sign(input.MoveX);
            aimAngle = Mathf.Clamp(
                aimAngle + input.MoveY * throwAimRate * Time.deltaTime,
                throwMinAngle, throwMaxAngle);
            // The carried box leans toward the aim side while aiming.
            if (carriedVisual != null)
                carriedVisual.transform.localPosition =
                    new Vector3(aimFacing * 0.35f, 1.85f, 0f);
            if (trajectory != null)
                ThrownBox.DrawTrajectory(trajectory, ThrowOrigin(),
                                         AimVelocity());

            bool released = aimViaCatch ? input.CatchReleased
                                        : input.ThrowReleased;
            // Also throw if the held button somehow reads unheld without
            // a release edge (device switch), so aim can never stick.
            bool stillHeld = aimViaCatch ? input.CatchHeld : input.ThrowHeld;
            if (released || !stillHeld) ThrowCarried();
        }

        void StartAiming(bool viaCatch)
        {
            aiming = true;
            charge01 = 0f;
            aimViaCatch = viaCatch;
            aimFacing = controller != null ? controller.Facing : 1f;
            aimAngle = 45f;
            if (trajectory == null)
                trajectory = ThrownBox.MakeTrajectory(
                    "BF_ThrowTrajectory", new Color(1f, 0.85f, 0.3f, 0.9f));
            if (animator != null) animator.SetAiming(true);
        }

        void StopAiming()
        {
            aiming = false;
            charge01 = 0f;
            if (powerMeter != null) powerMeter.SetActive(false);
            if (trajectory != null) trajectory.Hide();
            if (carriedVisual != null)
                carriedVisual.transform.localPosition =
                    new Vector3(0f, 1.75f, 0f);
            if (animator != null) animator.SetAiming(false);
        }

        Vector3 ThrowOrigin()
        {
            return transform.position
                 + new Vector3(aimFacing * 0.55f, 1.85f, 0f);
        }

        Vector3 AimVelocity()
        {
            float speed = Mathf.Lerp(throwMinSpeed, throwMaxSpeed,
                Mathf.Sqrt(charge01)); // early hold still useful
            return ThrownBox.AimVelocity(aimFacing, aimAngle, speed);
        }


        // World-space power bar above the hat while charging:
        // dark track + fill green -> amber -> red at full.
        void UpdatePowerMeter()
        {
            if (powerMeter == null)
            {
                powerMeter = new GameObject("BF_ThrowPower");
                var track = GameObject.CreatePrimitive(PrimitiveType.Cube);
                track.name = "Track"; track.transform.SetParent(powerMeter.transform, false);
                track.transform.localScale = new Vector3(1.5f, 0.16f, 0.05f);
                Destroy(track.GetComponent<Collider>());
                track.GetComponent<Renderer>().sharedMaterial =
                    BlockFallMaterials.MakeTransparentUnique(new Color(0.05f,0.06f,0.09f,0.85f));
                track.GetComponent<Renderer>().sortingOrder = 120;
                var fill = GameObject.CreatePrimitive(PrimitiveType.Cube);
                fill.name = "Fill"; fill.transform.SetParent(powerMeter.transform, false);
                Destroy(fill.GetComponent<Collider>());
                powerMat = BlockFallMaterials.MakeTransparentUnique(Color.green);
                fill.GetComponent<Renderer>().sharedMaterial = powerMat;
                fill.GetComponent<Renderer>().sortingOrder = 121;
                powerFill = fill.transform;
            }
            powerMeter.SetActive(true);
            powerMeter.transform.position = transform.position
                + new Vector3(0f, 2.55f, -0.6f);
            float w = Mathf.Max(0.02f, 1.42f * charge01);
            powerFill.localScale = new Vector3(w, 0.11f, 0.06f);
            powerFill.localPosition = new Vector3(-0.71f + w * 0.5f, 0f, -0.01f);
            Color c = charge01 < 0.5f
                ? Color.Lerp(new Color(0.18f,0.77f,0.71f), new Color(1f,0.62f,0.11f), charge01*2f)
                : Color.Lerp(new Color(1f,0.62f,0.11f), new Color(0.91f,0.11f,0.21f), (charge01-0.5f)*2f);
            powerMat.color = c;
            if (powerMat.HasProperty("_BaseColor")) powerMat.SetColor("_BaseColor", c);
        }

        void ThrowCarried()
        {
            BoxType type = carriedType.Value;
            Vector3 origin = ThrowOrigin();
            Vector3 velocity = AimVelocity();
            StopAiming();
            ClearCarried();
            // Friendly projectile: a companion it reaches delivers it
            // (CompanionBase + ThrownBox marker), the floor breaks it.
            ThrownBox.Spawn(type, origin, velocity, false,
                            CompanionSide.Left);
            if (animator != null) animator.PlayDeliver(); // toss gesture
            AudioManager.SfxAt(SfxId.NearMiss, origin, 0.5f, 0.9f);
            PlayerInputReader.RumbleNow(0.10f, 0.16f, 0.06f);
        }

        void OnDisable()
        {
            if (aiming) StopAiming();
            if (trajectory != null) trajectory.Hide();
        }

        // ---------- push ----------

        void CheckPush()
        {
            if (pushTimer > 0f || GridManager.Instance == null || controller == null) return;
            if (!controller.IsGrounded) return;
            // Up + toward is a climb grip, not a shove.
            if (controller.IsClimbing || controller.ClimbIntent) return;
            float input = controller.HorizontalInput;
            if (Mathf.Abs(input) < 0.5f) return;
            int dir = input > 0f ? 1 : -1;

            GridManager grid = GridManager.Instance;
            // Which column is the player pushing into?
            float frontX = transform.position.x + dir * 0.95f;
            int col = grid.NearestColumn(frontX);
            if (col < 0) return;
            if (Mathf.Abs(grid.GetColumnX(col) - frontX) > grid.columnWidth * 0.75f) return;

            // Top block of that column, roughly at player body height.
            int row = grid.GetColumnHeight(col) - 1;
            if (row < 0) return;
            Block block = grid.GetBlock(col, row);
            if (block == null || !block.isLanded) return;
            float blockY = grid.GetStackY(row);
            if (Mathf.Abs(blockY - transform.position.y) > 1.15f) return;

            int targetCol = col + dir;
            if (targetCol < 0 || targetCol >= grid.columns) return;
            int targetRow = grid.GetColumnHeight(targetCol);
            if (targetRow > row) return;              // wall of boxes: cannot shove up
            if (targetRow >= grid.maxRows) return;

            if (grid.MoveBlock(block, targetCol))
            {
                pushTimer = pushCooldown;
                AudioManager.SfxAt(SfxId.PushScrape, block.transform.position, 0.8f);
                PlayerInputReader.RumbleNow(0.18f, 0.10f, 0.10f);
                BlockFallEffects.LandingDust(block.transform.position + Vector3.down * 0.3f);
            }
        }
    }
}
