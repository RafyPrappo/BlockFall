using BlockFall.Audio;
using BlockFall.Boxes;
using BlockFall.Character;
using BlockFall.Effects;
using BlockFall.Feel;
using BlockFall.Gameplay;
using BlockFall.Input;
using UnityEngine;

namespace BlockFall.Equipment
{
    /// <summary>
    /// Shared checks for the two hat-height trigger guards below. Both sit
    /// above the player capsule as trigger colliders; the falling Block's
    /// own OnTriggerEnter ignores them (they are not tagged "Player"), so
    /// the guard gets first say before the box reaches the capsule.
    /// </summary>
    static class GuardCommon
    {
        /// <summary>True for a box still falling through the playfield
        /// (not landed, not launched away, not sliding sideways).</summary>
        public static bool IsFallingBlock(Collider other, out Block block)
        {
            block = other.GetComponent<Block>();
            if (block == null || block.isLanded) return false;
            Collider col = block.GetComponent<Collider>();
            // Launch() disables the collider; sliding blocks keep theirs
            // but travel at stack height, below the guards.
            return col != null && col.enabled;
        }

        /// <summary>True while the player is rising into a headbutt; the
        /// guards must never steal a headbutt (mirrors Block's check).</summary>
        public static bool IsHeadbutting(Rigidbody playerRb)
        {
            return playerRb != null && playerRb.linearVelocity.y > 1.2f;
        }

        /// <summary>True if Block's normal catch would succeed right now:
        /// catchable type, hands free, grounded (or active-catch held).</summary>
        public static bool WouldCatch(Block block, PlayerController controller,
            PlayerInteractor interactor, Rigidbody playerRb)
        {
            if (block.boxType == BoxType.HeavyIron) return false;
            if (interactor == null || interactor.IsCarrying) return false;
            float velY = playerRb != null ? playerRb.linearVelocity.y : 0f;
            if (controller != null && controller.IsGrounded) return velY < 1f;
            PlayerInputReader reader = PlayerInputReader.Instance;
            return reader != null && reader.CatchHeld && velY < 2.5f;
        }
    }

    /// <summary>
    /// Reinforced Hard Hat shield: a trigger plate above the hat. When a
    /// falling box that would have damaged the player enters it, one
    /// shield charge is spent and the box breaks instead. Boxes the
    /// player is about to catch are left alone, as are headbutts and
    /// harmless Useful boxes. Charges are owned by EquipmentEffects
    /// (refilled per run / on equip).
    /// </summary>
    public class HardHatShieldGuard : MonoBehaviour
    {
        Rigidbody playerRb;
        PlayerController controller;
        PlayerInteractor interactor;

        public void Init(Transform player)
        {
            playerRb = player.GetComponent<Rigidbody>();
            controller = player.GetComponent<PlayerController>();
            interactor = player.GetComponent<PlayerInteractor>();
        }

        void OnTriggerEnter(Collider other)
        {
            Block block;
            if (!GuardCommon.IsFallingBlock(other, out block)) return;
            if (GuardCommon.IsHeadbutting(playerRb)) return;
            if (block.Data.fallingDamage <= 0) return; // Useful: never shield
            if (GuardCommon.WouldCatch(block, controller, interactor, playerRb)) return;
            // Only intercept from above, like Block's contact decision.
            if (block.transform.position.y < transform.position.y - 0.4f) return;

            EquipmentEffects effects = EquipmentEffects.Instance;
            if (effects == null || !effects.TrySpendShieldCharge()) return;

            Vector3 pos = block.transform.position;
            // BreakBlock(false) is the safe removal: unregisters from the
            // grid and collapses the column, no score awarded.
            block.BreakBlock(false);
            AudioManager.SfxAt(SfxId.HeadbuttBonk, pos, 0.9f, 1.35f);
            CameraShake.AddTrauma(0.18f);
            BlockFallEffects.FloatingText(pos + Vector3.up * 0.7f,
                "SHIELD!", new Color(1f, 0.85f, 0.35f), 1f);
            PlayerInputReader.RumbleNow(0.35f, 0.25f, 0.12f);
        }
    }

    /// <summary>
    /// Magnet Gloves catch field: a trigger wider than the hat by the
    /// catch-radius bonus on each side. A catchable falling box entering
    /// it is snatched exactly as Block's own catch would (TryCatch, so
    /// hazard status effects and combo counting still apply), just from
    /// further away. Headbutts, full hands and Heavy Iron are untouched.
    /// </summary>
    public class MagnetCatchGuard : MonoBehaviour
    {
        Rigidbody playerRb;
        PlayerController controller;
        PlayerInteractor interactor;
        Transform player;

        public void Init(Transform playerTransform)
        {
            player = playerTransform;
            playerRb = player.GetComponent<Rigidbody>();
            controller = player.GetComponent<PlayerController>();
            interactor = player.GetComponent<PlayerInteractor>();
        }

        void OnTriggerEnter(Collider other)
        {
            Block block;
            if (!GuardCommon.IsFallingBlock(other, out block)) return;
            if (GuardCommon.IsHeadbutting(playerRb)) return;
            if (!GuardCommon.WouldCatch(block, controller, interactor, playerRb)) return;
            // Must be arriving from above hat height, not brushing past
            // at stack level beside the player.
            if (player != null && block.transform.position.y < player.position.y + 0.55f)
                return;

            BoxType type = block.boxType;
            if (!interactor.TryCatch(type)) return;
            // Safe grid removal (see HardHatShieldGuard). The burst reads
            // as the magnetic snap; TryCatch already played the sparkle.
            block.BreakBlock(false);
        }
    }
}
