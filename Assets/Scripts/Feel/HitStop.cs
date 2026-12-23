using UnityEngine;
using BlockFall.Gameplay;

namespace BlockFall.Feel
{
    /// <summary>
    /// Time-scale feel: hit-stop (brief near-freeze on impact) and
    /// slow-mo (stage-up celebration), arbitrated in one place so they
    /// never fight GameManager's pause/game-over (timeScale 0).
    ///
    /// Rules:
    ///  - Timers run on unscaled time but freeze while paused/game-over,
    ///    so a dip resumes after unpause instead of expiring behind the
    ///    pause panel, and expiry never unpauses the game.
    ///  - Hit-stop wins over slow-mo while both are active; slow-mo
    ///    continues underneath and re-applies when hit-stop ends.
    ///  - A new request only replaces the current one if it is at least
    ///    as strong (lower scale) or longer — weak hits don't cut a
    ///    big freeze short.
    ///  - Cancel() on restart/menu/game-over hands timeScale back.
    ///
    /// Tuning used by gameplay: headbutt 45ms @0.05, block break 70ms
    /// @0.05, hurt 60ms @0.08, stage-up slow-mo 0.9s @0.35.
    /// Physics fixedDeltaTime is left alone: during a dip fewer physics
    /// steps run, which is the intended frozen feel.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class HitStop : MonoBehaviour
    {
        public static HitStop Instance { get; private set; }

        float hitStopLeft;   // unscaled seconds remaining
        float hitStopScale = 1f;
        float slowMoLeft;
        float slowMoScale = 1f;
        bool applied;        // we currently own Time.timeScale

        public bool IsActive { get { return hitStopLeft > 0f || slowMoLeft > 0f; } }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            // Scene is going away: never leave a dipped timescale behind,
            // unless pause/game-over legitimately owns 0 right now.
            GameManager gm = GameManager.Instance;
            if (applied && (gm == null || (!gm.IsPaused && !gm.IsGameOver)))
                Time.timeScale = 1f;
            applied = false;
        }

        public static HitStop Ensure()
        {
            if (Instance != null) return Instance;
            HitStop found = FindFirstObjectByType<HitStop>();
            if (found != null) return found;
            GameObject go = new GameObject("BF_HitStop");
            return go.AddComponent<HitStop>();
        }

        /// <summary>Brief impact freeze. seconds is real (unscaled) time.</summary>
        public static void Freeze(float seconds, float scale = 0.05f)
        {
            HitStop hs = Ensure();
            if (hs.hitStopLeft > 0f && scale > hs.hitStopScale
                && seconds < hs.hitStopLeft)
                return; // weaker and shorter: keep the current freeze
            hs.hitStopLeft = Mathf.Max(hs.hitStopLeft, seconds);
            hs.hitStopScale = Mathf.Clamp(scale, 0.01f, 1f);
        }

        /// <summary>Longer gentle dip (stage-up).</summary>
        public static void SlowMo(float seconds, float scale = 0.35f)
        {
            HitStop hs = Ensure();
            hs.slowMoLeft = Mathf.Max(hs.slowMoLeft, seconds);
            hs.slowMoScale = Mathf.Clamp(scale, 0.05f, 1f);
        }

        /// <summary>Drop all dips and restore normal time (unless paused).</summary>
        public static void Cancel()
        {
            if (Instance == null) return;
            Instance.hitStopLeft = 0f;
            Instance.slowMoLeft = 0f;
            GameManager gm = GameManager.Instance;
            if (Instance.applied && gm != null && !gm.IsPaused && !gm.IsGameOver)
                Time.timeScale = 1f;
            Instance.applied = false;
        }

        void Update()
        {
            GameManager gm = GameManager.Instance;
            if (gm != null && (gm.IsPaused || gm.IsGameOver))
                return; // GameManager owns timeScale 0; timers stay frozen

            float dt = Time.unscaledDeltaTime;
            if (hitStopLeft > 0f) hitStopLeft -= dt;
            if (slowMoLeft > 0f) slowMoLeft -= dt;

            float desired = hitStopLeft > 0f ? hitStopScale
                          : slowMoLeft > 0f ? slowMoScale
                          : 1f;
            if (!Mathf.Approximately(Time.timeScale, desired))
                Time.timeScale = desired;
            applied = desired < 1f;
        }
    }
}
