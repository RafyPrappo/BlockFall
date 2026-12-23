using BlockFall.Boxes;
using BlockFall.Character;
using BlockFall.Effects;
using UnityEngine;

namespace BlockFall.Gameplay
{

    /// <summary>
    /// Timed status effects from hazard boxes: burn (damage over time),
    /// slow (Ice/Radiation), stun (Heavy Iron), disrupt (Magnetic: controls
    /// briefly inverted-ish via speed jitter). Attach to Player.
    /// PlayerController reads SpeedMultiplier / IsStunned each physics step.
    /// </summary>
    public class PlayerStatus : MonoBehaviour
    {
        float burnTimer;    // seconds of burn remaining
        float burnTick;     // countdown to next burn damage tick
        float slowTimer;
        float stunTimer;
        float disruptTimer;

        PlayerHealth health;
        SorterAnimator animator;
        bool slowFromIce;   // slow source, so Ice Cleats clear only ice slow

        // Equipment immunities, set by EquipmentEffects from the equipped
        // gear (Thermal/Radiation Suit, Ice Cleats, Insulated Gloves).
        // Checked in ApplyCatchEffect; equipping mid-effect is handled by
        // EquipmentEffects polling the granular Clear* methods below.
        public bool burnImmune;
        public bool radiationImmune;
        public bool iceSlowImmune;
        public bool disruptImmune;

        public bool IsStunned { get { return stunTimer > 0f; } }
        public bool IsSlowed { get { return slowTimer > 0f; } }
        public bool SlowFromIce { get { return slowTimer > 0f && slowFromIce; } }
        public bool IsBurning { get { return burnTimer > 0f; } }
        public bool IsDisrupted { get { return disruptTimer > 0f; } }

        public float SpeedMultiplier
        {
            get
            {
                if (IsStunned) return 0f;
                float m = 1f;
                if (IsSlowed) m *= 0.45f;
                if (IsDisrupted) m *= 0.75f + Mathf.Sin(Time.time * 18f) * 0.25f;
                return m;
            }
        }

        void Awake()
        {
            health = GetComponent<PlayerHealth>();
            animator = GetComponent<SorterAnimator>();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            slowTimer = Mathf.Max(0f, slowTimer - dt);
            if (slowTimer <= 0f) slowFromIce = false;
            stunTimer = Mathf.Max(0f, stunTimer - dt);
            disruptTimer = Mathf.Max(0f, disruptTimer - dt);

            if (burnTimer > 0f)
            {
                burnTimer -= dt;
                burnTick -= dt;
                if (burnTick <= 0f)
                {
                    burnTick = 1f;
                    if (health != null) health.TakeDamage(1, false); // burn tick: soft
                    BlockFallEffects.HurtBurst(transform.position + Vector3.up * 0.8f);
                    BlockFallEffects.FloatingText(transform.position + Vector3.up * 1.4f,
                        "BURN -1", new Color(1f, 0.5f, 0.2f), 0.8f);
                }
            }
        }

        /// <summary>Apply the catch/hit effect of a box type.</summary>
        public void ApplyCatchEffect(BoxType type)
        {
            switch (BoxTypes.Get(type).catchEffect)
            {
                case CatchEffect.BurnOverTime:
                    if (burnImmune) break; // Thermal Suit
                    burnTimer = Mathf.Max(burnTimer, 3f);
                    if (burnTick <= 0f) burnTick = 1f;
                    break;
                case CatchEffect.Slow:
                    if (iceSlowImmune) break; // Ice Cleats
                    slowTimer = Mathf.Max(slowTimer, 3f);
                    slowFromIce = true;
                    break;
                case CatchEffect.DamageAndSlow:
                    if (radiationImmune) break; // Radiation Suit: no bite, no slow
                    slowTimer = Mathf.Max(slowTimer, 3f);
                    slowFromIce = false;
                    if (health != null) health.TakeDamage(1, false); // status bite: soft
                    break;
                case CatchEffect.Stun:
                    stunTimer = Mathf.Max(stunTimer, 1.2f);
                    if (animator != null) animator.PlayHurt();
                    break;
                case CatchEffect.Disrupt:
                    if (disruptImmune) break; // Insulated Gloves
                    disruptTimer = Mathf.Max(disruptTimer, 2.5f);
                    break;
            }
        }

        // Granular clears (equipment equipping mid-effect, sector cleanses).
        public void ClearBurn() { burnTimer = 0f; burnTick = 0f; }
        public void ClearSlow() { slowTimer = 0f; slowFromIce = false; }
        public void ClearStun() { stunTimer = 0f; }
        public void ClearDisrupt() { disruptTimer = 0f; }

        public void ClearAll()
        {
            ClearBurn();
            ClearSlow();
            ClearStun();
            ClearDisrupt();
        }
    }
}
