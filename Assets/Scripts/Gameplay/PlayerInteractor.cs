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
    /// Catch / carry / deliver / push for The Sorter.
    /// Block.cs decides headbutt vs catch vs damage on contact and calls
    /// TryCatch here. Delivery: walk into a side zone (LeftZone = Rusty,
    /// Score for useful boxes; RightZone = Bolts, Gears for hazards;
    /// wrong zone still accepts for a small reward).
    /// Push: walk into a landed top block to shove it one column sideways.
    /// </summary>
    public class PlayerInteractor : MonoBehaviour
    {
        [Header("Zones (auto-found by name if empty)")]
        public Transform leftZone;
        public Transform rightZone;
        public float zoneHalfWidth = 1.15f;  // zones ~2.2 wide at x=+/-6.3   // deliver when this close to zone centre

        [Header("Push")]
        public float pushCooldown = 0.35f;

        public bool IsCarrying { get { return carriedType.HasValue; } }
        public BoxType? CarriedType { get { return carriedType; } }

        BoxType? carriedType;
        GameObject carriedVisual;
        SorterAnimator animator;
        PlayerStatus status;
        PlayerController controller;
        float pushTimer;

        void Awake()
        {
            animator = GetComponent<SorterAnimator>();
            status = GetComponent<PlayerStatus>();
            if (status == null) status = gameObject.AddComponent<PlayerStatus>();
            controller = GetComponent<PlayerController>();
            if (leftZone == null) { GameObject z = GameObject.Find("LeftZone"); if (z) leftZone = z.transform; }
            if (rightZone == null) { GameObject z = GameObject.Find("RightZone"); if (z) rightZone = z.transform; }
        }

        void Update()
        {
            if (GameManager.Instance != null
                && (GameManager.Instance.IsPaused || GameManager.Instance.IsGameOver))
                return;
            pushTimer = Mathf.Max(0f, pushTimer - Time.deltaTime);
            CheckDeliver();
            CheckPush();
        }

        // ---------- catch / carry ----------

        /// <summary>Called by Block when a catchable box lands on the hat.</summary>
        public bool TryCatch(BoxType type)
        {
            if (IsCarrying) return false;
            carriedType = type;
            carriedVisual = BoxVisualBuilder.Build(type, transform, 1.0f);
            carriedVisual.name = "BF_CarriedBox";
            carriedVisual.transform.localPosition = new Vector3(0f, 1.75f, 0f);
            if (animator != null) animator.SetCarrying(true);
            AudioManager.SfxAt(SfxId.CatchPop, transform.position, 0.95f);
            CameraShake.AddTrauma(0.05f);
            ComboTracker combo = ComboTracker.Ensure();
            combo.CountCatch();
            combo.RegisterAction(transform.position + Vector3.up * 1.3f);
            BlockFallEffects.PickupSparkle(transform.position + Vector3.up * 1.3f);
            BlockFallEffects.FloatingText(transform.position + Vector3.up * 1.9f,
                "CAUGHT!", new Color(0.45f, 1f, 0.55f), 0.9f);
            if (status != null) status.ApplyCatchEffect(type); // hazards bite while carried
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
            if (!IsCarrying) return;
            bool atLeft = leftZone != null && Mathf.Abs(transform.position.x - leftZone.position.x) < zoneHalfWidth;
            bool atRight = rightZone != null && Mathf.Abs(transform.position.x - rightZone.position.x) < zoneHalfWidth;
            if (!atLeft && !atRight) return;

            BoxTypeData data = BoxTypes.Get(carriedType.Value);
            GameManager gm = GameManager.Ensure();
            Vector3 zonePos = (atLeft ? leftZone : rightZone).position + Vector3.up * 1.2f;
            bool correctZone = data.isHazard ? atRight : atLeft;

            // Companion state via the event hub registry (no hard reference;
            // defaults to online if companions were never set up). An offline
            // companion still accepts the box, but at half reward, with a hint.
            CompanionSide side = atLeft ? CompanionSide.Left : CompanionSide.Right;
            bool companionOnline = CompanionEvents.IsCompanionOnline(side);
            string botName = atLeft ? "RUSTY" : "BOLTS";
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
            if (animator != null) animator.PlayDeliver();
            // The companion on this side reacts (excited hop / head shake /
            // hazard damage to Rusty) through the hub.
            CompanionEvents.RaiseDelivered(side, data, correctZone, companionOnline);
            ClearCarried();
        }

        // ---------- push ----------

        void CheckPush()
        {
            if (pushTimer > 0f || GridManager.Instance == null || controller == null) return;
            if (!controller.IsGrounded) return;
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
