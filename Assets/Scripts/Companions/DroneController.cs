using UnityEngine;
using BlockFall.Boxes;

namespace BlockFall.Companions
{
    /// <summary>
    /// Flies the ceiling drone as pure spawn telegraph. BlockSpawner owns
    /// all logic and timing; this only listens:
    ///   OnBoxSpawnWarning -> dart to that column carrying a box visual of
    ///                        the incoming type, warning dome blinking
    ///                        faster and redder as release approaches
    ///   OnBoxReleased     -> drop the visual (the real block spawns in
    ///                        the same spot), recoil up, claws open
    /// Between drops it patrols the ceiling rail area, hovering and
    /// bobbing, eye tracking its target. Hover height 9.0 keeps the hull
    /// inside the 9.6-tall camera design rect; the carried box visual
    /// hangs at y ~= 8.28, matching BlockSpawner.spawnY 8.2, so the real
    /// block appears exactly where the visual vanished.
    /// </summary>
    [RequireComponent(typeof(DroneVisualBuilder))]
    public class DroneController : MonoBehaviour
    {
        [Header("Flight")]
        public float hoverY = 9.0f;
        public float patrolHalfWidth = 3.1f;  // idle sweep across the drop zone
        public float patrolSpeed = 0.32f;     // sine rate, rad/s
        public float maxSpeed = 11f;          // must cross the field in the lead time
        public float smoothTime = 0.32f;

        [Header("Feel")]
        public float tiltPerVelocity = 2.4f;  // degrees of bank per unit/s
        public float rotorSpeedPatrol = 780f; // degrees/s
        public float rotorSpeedDeliver = 1150f;

        enum State { Patrol, ToColumn, ReleasePause, Returning }
        State state = State.Patrol;

        DroneVisualBuilder visual;
        Vector3 velocity;
        float targetX;
        float warnCountdown;
        float warnLead = 1f;
        float releasePauseTimer;
        float clawOpen;            // 0 closed .. 1 open (lerped)
        float clawTarget = 1f;
        float recoil;              // upward pop after release, decays
        GameObject carriedVisual;
        MaterialPropertyBlock mpb;
        Color warningBaseColor = new Color(1f, 0.62f, 0.10f);

        void Awake()
        {
            visual = GetComponent<DroneVisualBuilder>();
            mpb = new MaterialPropertyBlock();
            targetX = transform.position.x;
        }

        void OnEnable()
        {
            CompanionEvents.OnBoxSpawnWarning += HandleSpawnWarning;
            CompanionEvents.OnBoxReleased += HandleBoxReleased;
        }

        void OnDisable()
        {
            CompanionEvents.OnBoxSpawnWarning -= HandleSpawnWarning;
            CompanionEvents.OnBoxReleased -= HandleBoxReleased;
        }

        void HandleSpawnWarning(int column, float worldX, BoxType type, float leadSeconds)
        {
            state = State.ToColumn;
            targetX = worldX;
            warnLead = Mathf.Max(0.05f, leadSeconds);
            warnCountdown = warnLead;
            clawTarget = 0f;
            ShowCarriedBox(type);
        }

        void HandleBoxReleased(int column, float worldX, BoxType type)
        {
            HideCarriedBox();
            clawTarget = 1f;
            recoil = 1f;
            state = State.ReleasePause;
            releasePauseTimer = 0.38f;
            targetX = worldX;
        }

        void ShowCarriedBox(BoxType type)
        {
            HideCarriedBox();
            if (visual.Parts == null || visual.Parts.CarryAnchor == null) return;
            carriedVisual = BoxVisualBuilder.Build(type, visual.Parts.CarryAnchor, 0.95f);
            carriedVisual.name = "BF_DroneCarriedBox";
            carriedVisual.transform.localPosition = Vector3.zero;
        }

        void HideCarriedBox()
        {
            if (carriedVisual != null) Destroy(carriedVisual);
            carriedVisual = null;
        }

        void Update()
        {
            if (visual.Parts == null) return;
            DroneVisualParts p = visual.Parts;
            float dt = Time.deltaTime;
            float time = Time.time;

            // ---- state / target ----
            if (state == State.Patrol || state == State.Returning)
            {
                targetX = Mathf.Sin(time * patrolSpeed) * patrolHalfWidth;
                if (state == State.Returning
                    && Mathf.Abs(transform.position.x - targetX) < 0.6f)
                    state = State.Patrol;
            }
            else if (state == State.ToColumn)
            {
                warnCountdown = Mathf.Max(0f, warnCountdown - dt);
            }
            else if (state == State.ReleasePause)
            {
                releasePauseTimer -= dt;
                if (releasePauseTimer <= 0f) state = State.Returning;
            }

            // ---- movement: smooth-damped hover with bob ----
            float bob = Mathf.Sin(time * 2.6f) * 0.07f
                      + (state == State.ToColumn ? Mathf.Sin(time * 9f) * 0.02f : 0f);
            recoil = Mathf.Max(0f, recoil - dt * 2.6f);
            Vector3 target = new Vector3(targetX,
                                         hoverY + bob + recoil * 0.22f,
                                         transform.position.z);
            transform.position = Vector3.SmoothDamp(
                transform.position, target, ref velocity, smoothTime, maxSpeed, dt);

            // ---- body tilt into motion + gentle yaw toward travel ----
            float bank = Mathf.Clamp(-velocity.x * tiltPerVelocity, -24f, 24f);
            float yaw = Mathf.Clamp(velocity.x * 1.6f, -18f, 18f);
            p.Body.localRotation = Quaternion.Euler(
                Mathf.Sin(time * 3.1f) * 2f, yaw, bank);

            // ---- rotors (counter-rotating) ----
            float rotorSpeed = state == State.ToColumn ? rotorSpeedDeliver : rotorSpeedPatrol;
            p.RotorL.Rotate(0f, rotorSpeed * dt, 0f);
            p.RotorR.Rotate(0f, -rotorSpeed * dt, 0f);

            // ---- claws + carried box sway ----
            clawOpen = Mathf.MoveTowards(clawOpen, clawTarget, dt * 5f);
            float clawAngle = Mathf.Lerp(6f, 30f, clawOpen);
            p.ClawL.localRotation = Quaternion.Euler(0f, 0f, -clawAngle);
            p.ClawR.localRotation = Quaternion.Euler(0f, 0f, clawAngle);
            if (carriedVisual != null)
            {
                float sway = Mathf.Clamp(-velocity.x * 1.8f, -16f, 16f)
                           + Mathf.Sin(time * 5f) * 2.5f;
                p.CarryAnchor.localRotation = Quaternion.Euler(0f, 0f, sway);
            }

            // ---- eye tracks where it is heading / what it carries ----
            Vector3 pupilOffset = new Vector3(
                Mathf.Clamp((targetX - transform.position.x) * 0.05f, -0.05f, 0.05f),
                state == State.ToColumn ? -0.035f : Mathf.Sin(time * 0.8f) * 0.02f,
                0f);
            p.Pupil.localPosition = Vector3.Lerp(
                p.Pupil.localPosition,
                new Vector3(0f, 0.04f, -0.36f) + pupilOffset, dt * 8f);

            UpdateWarningLight(p, time);
        }

        void UpdateWarningLight(DroneVisualParts p, float time)
        {
            if (p.WarningLightRenderer == null) return;
            Color c;
            float scalePulse = 1f;
            if (state == State.ToColumn)
            {
                // Blink faster + shift amber -> red as release nears,
                // synced to the same countdown the telegraph disc uses.
                float urgency = 1f - Mathf.Clamp01(warnCountdown / warnLead);
                float freq = Mathf.Lerp(2.5f, 11f, urgency);
                float blink = Mathf.Sin(time * freq * Mathf.PI * 2f) > 0f ? 1f : 0.15f;
                Color hot = Color.Lerp(warningBaseColor, new Color(1f, 0.15f, 0.1f), urgency);
                c = hot * (blink * 1.5f);
                scalePulse = 1f + urgency * 0.35f * blink;
            }
            else if (state == State.ReleasePause)
            {
                c = Color.white * 1.4f; // release flash
                scalePulse = 1.3f;
            }
            else
            {
                float pulse = 0.55f + Mathf.Sin(time * 2.2f) * 0.25f;
                c = warningBaseColor * pulse;
            }
            c.a = 1f;
            mpb.Clear();
            mpb.SetColor("_BaseColor", c);
            mpb.SetColor("_Color", c);
            p.WarningLightRenderer.SetPropertyBlock(mpb);
            p.WarningLightRenderer.transform.localScale =
                new Vector3(0.19f, 0.15f, 0.19f) * scalePulse;
        }
    }
}
