using BlockFall.Audio;
using BlockFall.Effects;
using BlockFall.Gameplay;
using UnityEngine;

namespace BlockFall.Upgrades
{
    /// <summary>
    /// The Hard Hat Shield's intercept volume: an invisible trigger
    /// just above the Sorter's hat, created and positioned by
    /// UpgradeApplier. PlayerHealth has no damage event to hook, and
    /// refunding HP after TakeDamage would be too late (combo already
    /// reset, lethal hits already game-over), so the shield instead
    /// breaks a damaging box BEFORE it reaches the player capsule —
    /// but only a box that would actually hurt: catchable boxes the
    /// player is about to catch, and boxes the player is rising to
    /// headbutt, pass through untouched and cost no charge.
    ///
    /// Status ticks (burn, radiation bite) and headbutt self-damage
    /// are not blocked; the shield is for falling boxes. If a future
    /// PlayerHealth gains a pre-damage event, this guard can retire.
    /// </summary>
    public class ShieldGuard : MonoBehaviour
    {
        UpgradeApplier applier;

        public void Init(UpgradeApplier owner)
        {
            applier = owner;
        }

        void OnTriggerEnter(Collider other)
        {
            if (applier == null || applier.ShieldCharges <= 0) return;

            GameManager gm = GameManager.Instance;
            if (gm != null && (gm.IsPaused || gm.IsGameOver)) return;

            Block block = other.GetComponent<Block>();
            if (block == null || block.isLanded) return;
            if (block.Data.fallingDamage <= 0) return;

            // Only boxes arriving from above: a pushed/sliding box at
            // head height must not eat a charge (or get broken).
            if (block.transform.position.y < transform.position.y + 0.2f) return;

            // Rising into it = headbutt, the player's choice; a box
            // about to be caught is a reward, not a hit.
            if (applier.PlayerVelocityY > 1.2f) return;
            if (applier.WouldBeCaught(block)) return;

            if (!applier.ConsumeShieldCharge()) return;
            Vector3 at = block.transform.position;
            block.BreakBlock(false); // no score: the hat did the work
            BlockFallEffects.HeadbuttBurst(at);
            BlockFallEffects.PickupSparkle(transform.position);
            BlockFallEffects.FloatingText(transform.position + Vector3.up * 0.6f,
                "SHIELD!", new Color(0.45f, 0.85f, 1f), 1.1f);
            AudioManager.SfxAt(SfxId.HeadbuttBonk, at, 0.9f, 1.45f);
        }
    }
}
