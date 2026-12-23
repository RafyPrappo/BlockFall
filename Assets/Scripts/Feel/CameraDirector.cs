using UnityEngine;
using BlockFall.Environment;
using BlockFall.Gameplay;

namespace BlockFall.Feel
{
    /// <summary>
    /// AAA camera direction for a 3D game on a limited movement plane:
    /// the arena framing stays locked (CameraFitter's design rect is the
    /// home pose), and the camera only *shifts* — a subtle follow lean
    /// toward the Sorter for parallax, plus short slow-mo "bullet cam"
    /// moments on big interactions (headbutt launch, heavy drop, boss
    /// intro/defeat) that zoom toward the action and ease back home.
    /// No free camera, no orbit: limited freedom by design.
    ///
    /// Arbitration with the existing rig:
    ///  - Runs in LateUpdate at execution order -50, BEFORE CameraShake
    ///    (order 0). The director writes the absolute home+follow+zoom
    ///    pose; CameraShake then adopts it as its base and adds trauma
    ///    offset/roll on top, exactly as it already does for
    ///    CameraFitter resizes. Shake is never overwritten or fought.
    ///  - Slow-mo goes through HitStop.SlowMo, so pause/game-over still
    ///    own timeScale 0 and hit-stop still wins during its freeze.
    ///  - Home pose/ortho size are recomputed from CameraFitter's
    ///    design rect every frame (same formula), so window resizes and
    ///    aspect changes stay correct mid-zoom. Without a fitter, the
    ///    pose captured on first use is home.
    ///  - Moments have priorities (boss > heavy drop > headbutt) and
    ///    per-kind cooldowns, so bullet cam stays occasional instead of
    ///    firing on every headbutt. A lower-priority moment never cuts
    ///    a bigger one short; the envelope always returns to normal.
    ///  - Timers run on unscaled time and freeze while paused/game-over,
    ///    matching HitStop/CameraShake behaviour.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class CameraDirector : MonoBehaviour
    {
        public static CameraDirector Instance { get; private set; }

        public enum MomentKind { HeadbuttLaunch = 1, HeavyDrop = 2, Boss = 3 }

        [Header("Subtle follow (parallax lean)")]
        public bool followEnabled = true;
        [Tooltip("Camera x lean per unit of player x (clamped).")]
        public float followXFactor = 0.055f;
        public float followXMax = 0.45f;
        [Tooltip("Camera y lift per unit of player height above ground.")]
        public float followYFactor = 0.045f;
        public float followYMax = 0.35f;
        [Tooltip("Follow smoothing rate (unscaled, per second).")]
        public float followSharpness = 2.2f;

        [Header("Bullet-cam moments")]
        public bool bulletCamEnabled = true;
        [Tooltip("Global zoom strength multiplier (accessibility / tuning). 0 = follow only.")]
        [Range(0f, 1.5f)] public float bulletCamScale = 1f;
        public float headbuttCooldown = 8f;
        public float heavyDropCooldown = 5f;

        // Active moment state.
        MomentKind activeKind;
        float momentLeft;        // unscaled seconds remaining
        float momentDuration;
        float momentZoom = 1f;   // ortho size multiplier at full envelope
        float momentRoll;        // degrees of Dutch tilt at full envelope
        Transform momentTarget;  // optional moving focus (launched box, boss core)
        Vector3 momentPoint;     // focus point when no target / target lost
        float headbuttReadyAt;   // unscaled time
        float heavyDropReadyAt;

        Camera targetCamera;
        CameraFitter fitter;
        Transform player;
        Vector2 followOffset;    // smoothed follow lean
        Vector3 capturedHome;    // fallback home when no CameraFitter
        float capturedOrtho;
        bool hasCapturedHome;

        public bool IsMomentActive { get { return momentLeft > 0f; } }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            // Leave the camera home; CameraShake restores its own base
            // on top of whatever pose it last adopted.
            if (targetCamera != null)
            {
                Vector3 home;
                float ortho;
                HomePose(out home, out ortho);
                targetCamera.transform.position = home;
                targetCamera.transform.rotation = Quaternion.identity;
                targetCamera.orthographicSize = ortho;
            }
        }

        public static CameraDirector Ensure()
        {
            if (Instance != null) return Instance;
            CameraDirector found = FindAnyObjectByType<CameraDirector>();
            if (found != null) return found;
            GameObject go = new GameObject("BF_CameraDirector");
            return go.AddComponent<CameraDirector>();
        }

        // ---------- public moment triggers (wired from gameplay) ----------

        /// <summary>Headbutt launch: brief zoom tracking the launched box.
        /// Cooldown-gated so it stays a highlight, not every bonk.</summary>
        public static void HeadbuttLaunch(Transform launchedBox)
        {
            CameraDirector d = Ensure();
            if (!d.bulletCamEnabled || Time.unscaledTime < d.headbuttReadyAt)
                return;
            if (d.StartMoment(MomentKind.HeadbuttLaunch, launchedBox,
                              launchedBox != null ? launchedBox.position
                                                  : Vector3.zero,
                              duration: 0.85f, zoom: 0.78f, roll: 0f,
                              slowMoScale: 0.45f))
                d.headbuttReadyAt = Time.unscaledTime + d.headbuttCooldown;
        }

        /// <summary>Heavy box slamming down after a real fall.</summary>
        public static void HeavyDrop(Vector3 at)
        {
            CameraDirector d = Ensure();
            if (!d.bulletCamEnabled || Time.unscaledTime < d.heavyDropReadyAt)
                return;
            if (d.StartMoment(MomentKind.HeavyDrop, null, at,
                              duration: 0.95f, zoom: 0.80f, roll: 0f,
                              slowMoScale: 0.40f))
                d.heavyDropReadyAt = Time.unscaledTime + d.heavyDropCooldown;
        }

        /// <summary>Boss intro/defeat: longest, deepest zoom with a slight
        /// Dutch tilt, focused on the boss core. No cooldown — bosses are
        /// rare and outrank everything else.</summary>
        public static void BossMoment(Transform core, bool defeat)
        {
            CameraDirector d = Ensure();
            if (!d.bulletCamEnabled) return;
            d.StartMoment(MomentKind.Boss, core,
                          core != null ? core.position : Vector3.zero,
                          duration: defeat ? 1.7f : 1.4f,
                          zoom: defeat ? 0.62f : 0.68f,
                          roll: defeat ? -1.6f : 1.2f,
                          slowMoScale: defeat ? 0.30f : 0.50f);
        }

        /// <summary>Generic moment for future interactions. Returns false
        /// when a higher-priority moment is already running.</summary>
        public bool StartMoment(MomentKind kind, Transform target,
            Vector3 point, float duration, float zoom, float roll,
            float slowMoScale)
        {
            if (momentLeft > 0f && (int)kind < (int)activeKind) return false;
            GameManager gm = GameManager.Instance;
            if (gm != null && (gm.IsPaused || gm.IsGameOver)) return false;

            activeKind = kind;
            momentTarget = target;
            momentPoint = point;
            momentDuration = Mathf.Max(0.1f, duration);
            momentLeft = momentDuration;
            // bulletCamScale 0 collapses zoom/roll to nothing (follow only).
            momentZoom = Mathf.Lerp(1f, zoom, bulletCamScale);
            momentRoll = roll * bulletCamScale;
            if (slowMoScale < 1f && bulletCamScale > 0f)
                HitStop.SlowMo(momentDuration * 0.85f, slowMoScale);
            return true;
        }

        /// <summary>Drop any active moment and ease straight home
        /// (restart/menu). Follow lean is kept.</summary>
        public static void CancelMoment()
        {
            if (Instance == null) return;
            Instance.momentLeft = 0f;
            Instance.momentTarget = null;
        }

        // ---------- per-frame pose ----------

        void LateUpdate()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
                if (targetCamera == null) return;
                fitter = targetCamera.GetComponent<CameraFitter>();
                capturedHome = targetCamera.transform.position;
                capturedOrtho = targetCamera.orthographicSize;
                hasCapturedHome = true;
            }
            if (player == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) player = p.transform;
            }

            GameManager gm = GameManager.Instance;
            bool frozen = gm != null && (gm.IsPaused || gm.IsGameOver);
            float dt = frozen ? 0f : Time.unscaledDeltaTime;

            // Subtle follow lean toward the Sorter (parallax only; the
            // arena edges never leave frame by more than the clamp).
            Vector2 wantFollow = Vector2.zero;
            if (followEnabled && player != null)
            {
                wantFollow.x = Mathf.Clamp(player.position.x * followXFactor,
                                           -followXMax, followXMax);
                wantFollow.y = Mathf.Clamp(
                    Mathf.Max(0f, player.position.y - 1f) * followYFactor,
                    0f, followYMax);
            }
            float followT = 1f - Mathf.Exp(-followSharpness * dt);
            followOffset = Vector2.Lerp(followOffset, wantFollow, followT);

            Vector3 home;
            float homeOrtho;
            HomePose(out home, out homeOrtho);

            // Bullet-cam envelope: ease in fast, hold, ease back home.
            float envelope = 0f;
            Vector3 focus = home;
            float roll = 0f;
            if (momentLeft > 0f)
            {
                momentLeft -= dt;
                float t = 1f - Mathf.Clamp01(momentLeft / momentDuration);
                envelope = Envelope(t);
                if (momentTarget != null) momentPoint = momentTarget.position;
                focus = momentPoint;
                roll = momentRoll * envelope;
                if (momentLeft <= 0f) momentTarget = null;
            }

            float ortho = homeOrtho * Mathf.Lerp(1f, momentZoom, envelope);

            // Centre: home + follow, pulled toward the focus by the
            // envelope, then clamped so the zoomed view stays over the
            // arena (never reveals past the design rect by much).
            Vector3 centre = home + new Vector3(followOffset.x,
                                                followOffset.y, 0f);
            if (envelope > 0f)
            {
                Vector3 focusCentre = new Vector3(focus.x, focus.y, home.z);
                centre = Vector3.Lerp(centre, focusCentre, envelope * 0.72f);
                centre = ClampCentre(centre, ortho, home, homeOrtho);
            }
            centre.z = home.z;

            targetCamera.transform.position = centre;
            targetCamera.transform.rotation =
                Quaternion.Euler(0f, 0f, roll);
            targetCamera.orthographicSize = ortho;
        }

        /// <summary>Smoothstep in (first 18%), hold, smoothstep out
        /// (last 38%): the return to normal is slower than the punch-in.</summary>
        static float Envelope(float t)
        {
            if (t < 0.18f) return Smooth(t / 0.18f);
            if (t > 0.62f) return 1f - Smooth((t - 0.62f) / 0.38f);
            return 1f;
        }

        static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        Vector3 ClampCentre(Vector3 centre, float ortho,
                            Vector3 home, float homeOrtho)
        {
            float aspect = targetCamera.aspect > 0.01f
                ? targetCamera.aspect : 16f / 9f;
            // Allow the zoomed view to slide within the home rect, plus
            // a small overshoot so edge action can still be centred.
            float slackX = Mathf.Max(0f, (homeOrtho - ortho) * aspect) + 0.6f;
            float slackY = Mathf.Max(0f, homeOrtho - ortho) + 0.4f;
            centre.x = Mathf.Clamp(centre.x, home.x - slackX, home.x + slackX);
            centre.y = Mathf.Clamp(centre.y, home.y - slackY, home.y + slackY);
            return centre;
        }

        void HomePose(out Vector3 home, out float ortho)
        {
            if (fitter != null)
            {
                // Same formula as CameraFitter.Apply, recomputed so a
                // resize mid-moment cannot strand the zoom.
                float aspect = Screen.height > 0
                    ? (float)Screen.width / Screen.height : 16f / 9f;
                ortho = Mathf.Max(fitter.designHeight / 2f,
                                  fitter.designWidth / (2f * aspect));
                home = new Vector3(fitter.focusPoint.x,
                                   fitter.focusPoint.y, -10f);
            }
            else if (hasCapturedHome)
            {
                home = capturedHome;
                ortho = capturedOrtho;
            }
            else
            {
                home = new Vector3(0f, 4.8125f, -10f);
                ortho = 5.0625f;
            }
        }
    }
}
