using BlockFall.Gameplay;
using UnityEngine;

namespace BlockFall.Character
{

    /// <summary>
    /// Standard Unity 2.5D animation for The Sorter.
    /// When an Animator with a controller (BlockFall/Build Sorter
    /// Animator Controller) + .fbx model is assigned, this drives the
    /// standard parameters Speed (0..1, SmoothDamp 0.08s from
    /// Rigidbody.linearVelocity.x), IsGrounded, VelocityY, IsCarrying
    /// (bool + Layer 1 upper-body carry weight 0..1) and the triggers
    /// Headbutt/Hurt/Dash/Deliver. With no Animator assigned it falls
    /// back to the clean 2-bone procedural rig (Hip->Knee->Shin->
    /// side-facing boot, backward knee bend) built by
    /// SorterVisualBuilder, so it walks like a human out of the box.
    ///
    /// Attach to the Player next to SorterVisualBuilder.
    /// Public triggers for gameplay code:
    ///   PlayHeadbutt()  - anticipation dip, hat thrust up, recover (+ hat flash)
    ///   PlayHurt()      - red flash, knockback tilt, hat wobble
    ///   SetCarrying(b)  - arms-up catch/carry pose
    ///   PlayDeliver()   - toss gesture toward a companion
    ///   PlayDash()      - stretched lean + cyan flash (i-frame read)
    ///   PlayDoubleJump()- full backflip (also used for wall-jump)
    ///   PlayGroundPound() / PlayPoundImpact() - tuck, then crater squash
    ///   SetAiming(b)    - carry-throw aim: lean back, arms cocked
    /// Wall-slide, stack-climb and pound-fall poses are polled from
    /// PlayerController.
    /// Idle breathe + blink, run cycle, jump stretch, fall pose, land squash and
    /// crouch squash happen automatically.
    /// </summary>
    [RequireComponent(typeof(SorterVisualBuilder))]
    public class SorterAnimator : MonoBehaviour
    {
        [Header("Ground check (match PlayerController)")]
        public float groundCheckDistance = 0.9f;

        [Header("Feel")]
        public float runLeanDegrees = 10f;
        public float limbSwingDegrees = 34f; // hip swing amplitude: hip = sin(phase) * 34
        public float blinkInterval = 3.2f;

        [Header("Animator (optional; procedural fallback when unassigned)")]
        [Tooltip("Leave empty to auto-find an Animator on this object or its children. Procedural rig runs only while no Animator controller is assigned.")]
        public Animator animator;

        SorterVisualBuilder visual;
        Rigidbody rb;
        PlayerController controller;
        PlayerInteractor interactor;

        float runPhase;
        float facing = 1f;              // +1 right, -1 left
        bool wasGrounded = true;
        float prevVelocityY;
        float landSquash;               // 1 -> 0 after landing
        float blinkTimer;
        float blinkAmount;              // 0 open, 1 closed
        bool carrying;
        bool aiming;
        float climbPhase;   // alternating reach cycle while climbing
        float runDistance;  // metres travelled: run frames keyed to ground speed, feet never slide
        float stridePhase;  // 0..1 distance-driven cycle (strideLength 1.55m)
        float dampedRun;    // SmoothDamp swing amount: no snap to idle
        float dampedRunVel;
        const float StrideLength = 1.55f;
        float measuredSpeedX;
        float lastSquashX = 1f, lastSquashY = 1f; // fed to billboard
        float measuredSpeedVel;
        bool walkCycleActive; // hysteresis: no idle/walk flicker at threshold

        // Animator parameter hashes (standard 2.5D pipeline).
        static readonly int SpeedHash = Animator.StringToHash("Speed");
        static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");
        static readonly int VelocityYHash = Animator.StringToHash("VelocityY");
        static readonly int IsCarryingHash = Animator.StringToHash("IsCarrying");
        static readonly int HeadbuttHash = Animator.StringToHash("Headbutt");
        static readonly int HurtHash = Animator.StringToHash("Hurt");
        static readonly int DashHash = Animator.StringToHash("Dash");
        static readonly int DeliverHash = Animator.StringToHash("Deliver");
        float animatorSpeed;      // damped 0..1 for the Speed parameter
        float animatorSpeedVel;
        float carryLayerWeight;   // damped 0..1 Layer 1 (upper-body carry)
        float carryLayerVel;
        bool HasAnimator => animator != null && animator.runtimeAnimatorController != null;

        // One-shot timers: <0 = inactive, else seconds elapsed.
        float headbuttT = -1f;
        float hurtT = -1f;
        float deliverT = -1f;
        float dashT = -1f;
        float doubleJumpT = -1f;
        float poundImpactT = -1f;
        const float HeadbuttDuration = 0.38f;
        const float HurtDuration = 0.45f;
        const float DeliverDuration = 0.40f;
        const float DashDuration = 0.24f;
        const float DoubleJumpDuration = 0.42f;
        const float PoundImpactDuration = 0.38f;

        // Flash state via MaterialPropertyBlock so shared materials are untouched.
        MaterialPropertyBlock mpb;
        Color[] baseColors;
        float flashAmount;              // 0..1 red flash
        float hatFlashAmount;           // 0..1 white/yellow hat flash
        float dashFlashAmount;          // 0..1 cyan dash/i-frame flash

        void Awake()
        {
            visual = GetComponent<SorterVisualBuilder>();
            if (animator == null) animator = GetComponentInChildren<Animator>(true);
            rb = GetComponent<Rigidbody>();
            controller = GetComponent<PlayerController>();
            interactor = GetComponent<PlayerInteractor>();
            mpb = new MaterialPropertyBlock();
        }

        void Start()
        {
            // Builder runs in its own Awake; cache base colours after it built.
            if (visual.AllRenderers != null)
            {
                baseColors = new Color[visual.AllRenderers.Length];
                for (int i = 0; i < baseColors.Length; i++)
                    baseColors[i] = visual.AllRenderers[i].sharedMaterial != null
                        ? visual.AllRenderers[i].sharedMaterial.color
                        : Color.white;
            }
            blinkTimer = blinkInterval;
        }

        // ---------- public triggers ----------

        public void PlayHeadbutt()
        {
            if (HasAnimator) animator.SetTrigger(HeadbuttHash);
            headbuttT = 0f;
            hatFlashAmount = 1f;
        }

        public void PlayHurt()
        {
            if (HasAnimator) animator.SetTrigger(HurtHash);
            hurtT = 0f;
            flashAmount = 1f;
        }

        public void SetCarrying(bool isCarrying)
        {
            carrying = isCarrying;
        }

        public void PlayDeliver()
        {
            if (HasAnimator) animator.SetTrigger(DeliverHash);
            deliverT = 0f;
            carrying = false;
        }

        public void PlayDash()
        {
            if (HasAnimator) animator.SetTrigger(DashHash);
            dashT = 0f;
            dashFlashAmount = 1f;
        }

        public void PlayJump() { /* frame pose from velocity; no stretch */ }
        public void PlayDoubleJump()
        {
            doubleJumpT = 0f;
        }

        public void PlayGroundPound()
        {
            // The fall pose is polled from the controller; this just
            // pops the hat so the hover reads as a deliberate wind-up.
            hatFlashAmount = Mathf.Max(hatFlashAmount, 0.6f);
        }

        public void PlayPoundImpact()
        {
            poundImpactT = 0f;
            landSquash = 1f;
        }

        public void SetAiming(bool isAiming)
        {
            aiming = isAiming;
        }

        // ---------- per-frame pose ----------

        // LateUpdate: torso+legs posed together after physics, waist never shears.
        void LateUpdate()
        {
            if (visual.VisualRoot == null) return;
            float dt = Time.deltaTime;
            float time = Time.time;

            Vector3 vel = rb != null ? rb.linearVelocity : Vector3.zero;
            // Grounded/crouch come from PlayerController (which reads the
            // Input System reader) - no duplicated legacy input or raycast
            // here. Raycast fallback only if the controller is missing.
            bool grounded = controller != null
                ? controller.IsGrounded
                : Physics.Raycast(transform.position, Vector3.down, groundCheckDistance);
            bool crouching = controller != null && controller.IsCrouching;

            if (Mathf.Abs(vel.x) > 0.4f) facing = Mathf.Sign(vel.x);
            // Climbing: face the stack even though vel.x is ~0.
            if (controller != null && controller.IsClimbing)
                facing = controller.ClimbDirection;
            // Aiming a throw: face the aim side even standing still.
            if (aiming && interactor != null) facing = interactor.AimFacing;

            // Landing detection -> squash.
            if (grounded && !wasGrounded && prevVelocityY < -2f) landSquash = 1f;
            wasGrounded = grounded;
            prevVelocityY = vel.y;
            landSquash = Mathf.Max(0f, landSquash - dt * 5f);

            // Advance one-shot timers.
            headbuttT = Advance(headbuttT, HeadbuttDuration, dt);
            hurtT = Advance(hurtT, HurtDuration, dt);
            deliverT = Advance(deliverT, DeliverDuration, dt);
            dashT = Advance(dashT, DashDuration, dt);
            doubleJumpT = Advance(doubleJumpT, DoubleJumpDuration, dt);
            poundImpactT = Advance(poundImpactT, PoundImpactDuration, dt);
            flashAmount = Mathf.Max(0f, flashAmount - dt * 3.5f);
            hatFlashAmount = Mathf.Max(0f, hatFlashAmount - dt * 4f);
            dashFlashAmount = Mathf.Max(0f, dashFlashAmount - dt * 4.5f);

            // Ability states polled from the controller.
            bool dashing = controller != null && controller.IsDashing;
            bool wallSliding = controller != null && controller.IsWallSliding;
            bool climbing = controller != null && controller.IsClimbing;
            bool mantling = controller != null && controller.IsMantling;
            if (climbing)
                climbPhase += dt * (2.5f + Mathf.Abs(vel.y) * 3.5f);
            bool pounding = controller != null && controller.IsGroundPounding;
            bool poundRecovering = controller != null
                && controller.IsPoundRecovering;

            // Blink.
            blinkTimer -= dt;
            if (blinkTimer <= 0f) { blinkTimer = blinkInterval * Random.Range(0.7f, 1.3f); blinkAmount = 1f; }
            blinkAmount = Mathf.Max(0f, blinkAmount - dt * 8f);

            // Gemini Phase 1: velocity+input speed, smoothed. No
            // displacement sampling (FixedUpdate/LateUpdate rate
            // mismatch made dx 0 on render frames, spike on physics).
            float rawVelX = Mathf.Abs(vel.x);
            float inputSpeed = controller != null
                ? Mathf.Abs(controller.HorizontalInput) * (controller.IsRunning ? controller.runSpeed : controller.walkSpeed)
                : 0f;
            // Actual velocity drives feet (input alone made legs cycle
            // while blocked); input only nudges the first step.
            float targetSpeedX = grounded
                ? Mathf.Max(rawVelX, Mathf.Min(inputSpeed, rawVelX + 0.6f))
                : rawVelX;
            measuredSpeedX = Mathf.SmoothDamp(measuredSpeedX, targetSpeedX,
                ref measuredSpeedVel, 0.06f);
            float baseWalk = controller != null ? Mathf.Max(0.1f, controller.walkSpeed) : 5f;
            float runAmount = grounded ? Mathf.Clamp01(measuredSpeedX / baseWalk) : 0f;
            float speedX = measuredSpeedX;

            dampedRun = Mathf.SmoothDamp(
                dampedRun,
                (grounded && measuredSpeedX > 0.15f) ? runAmount : 0f,
                ref dampedRunVel, 0.08f);

            if (!walkCycleActive && grounded && dampedRun > 0.18f) walkCycleActive = true;
            if (walkCycleActive && (!grounded || dampedRun < 0.08f)) walkCycleActive = false;
            if (grounded && walkCycleActive)
                // Cap dt: a hitch must not skip half a stride in one frame.
                stridePhase = (stridePhase + (measuredSpeedX / StrideLength)
                    * Mathf.Min(dt, 1f / 30f)) % 1f;
            else if (grounded)
            {
                // Ease to nearest contact pose instead of snapping to 0
                // (the old reset was the visible walk glitch).
                float contact = stridePhase < 0.25f || stridePhase > 0.75f ? 0f : 0.5f;
                float delta = Mathf.DeltaAngle(stridePhase * 360f, contact * 360f) / 360f;
                stridePhase = (stridePhase + delta * Mathf.Min(1f, dt * 10f) + 1f) % 1f;
            }

            runPhase = stridePhase * 2f * Mathf.PI;

            // Real model assigned: Animator owns the pose; procedural
            // rig below is fallback-only. Flashes still apply.
            if (HasAnimator)
            {
                DriveAnimator(vel, grounded, dt);
                ApplyFlashes();
                return;
            }

            // ---- compose pose ----
            float bodySquashY = 1f;
            float bodyStretchX = 1f;
            float bodyBobY = 0f;
            float leanZ = 0f;
            float armSwing = 0f;
            float legSwing = 0f;
            float kneeLz = 0f;   // knee bend (negative Z = shin trails back)
            float kneeRz = 0f;
            float elbowLz = 0f;  // elbow flex (positive Z = forearm forward)
            float elbowRz = 0f;
            float headTiltZ = 0f;
            float headOffsetY = 0f;
            float armPoseZ = 8f; // relaxed arms slightly out

            if (grounded && dampedRun > 0.02f)
            {
                // 2-bone gait: hip = sin(phase)*34 (limbSwingDegrees),
                // knee = -max(0,-cos(phase))*52, right leg half a cycle
                // out of phase. Pelvis bob 2x stride, lean -8deg
                // unloaded / -4deg carrying.
                float sinPhase = Mathf.Sin(runPhase);
                float cosPhase = Mathf.Cos(runPhase);
                legSwing = sinPhase * limbSwingDegrees * dampedRun;
                kneeLz = -Mathf.Max(0f, -cosPhase) * 52f * dampedRun;
                kneeRz = -Mathf.Max(0f, cosPhase) * 52f * dampedRun;
                // Arms swing opposite the same-side leg (contralateral);
                // elbows carry a base flex and fold further as that
                // arm comes forward. Carrying keeps elbows straight so
                // the box pose below is untouched.
                armSwing = sinPhase * limbSwingDegrees * 0.8f * dampedRun;
                bool handsFree = !carrying
                    && !(interactor != null && interactor.IsCarrying);
                if (handsFree)
                {
                    elbowLz = (16f + 24f * Mathf.Max(0f, -sinPhase)) * dampedRun;
                    elbowRz = (16f + 24f * Mathf.Max(0f, sinPhase)) * dampedRun;
                }
                bodyBobY = Mathf.Abs(sinPhase) * 0.08f * dampedRun;
                bool isCarrying = carrying || (interactor != null && interactor.IsCarrying);
                leanZ = -(isCarrying ? 4f : 8f) * dampedRun;
                headTiltZ = Mathf.Sin(runPhase * 2f) * 3f * dampedRun;
            }
            else if (grounded)
            {
                // Idle: breathe + tiny sway.
                float breathe = Mathf.Sin(time * 2.2f);
                bodySquashY = 1f + breathe * 0.015f;
                bodyBobY = breathe * 0.012f;
                armPoseZ = 8f + breathe * 2f;
                headTiltZ = Mathf.Sin(time * 0.9f) * 2.5f;
            }

            if (!grounded)
            {
                if (vel.y > 1f)
                {
                    // Rising: worker hop, no stretch, arms swing up
                    // only partway, legs trail naturally.
                    bodySquashY = 1f;
                    bodyStretchX = 1f;
                    armPoseZ = 105f;
                    legSwing = 18f;
                    kneeLz = -26f;
                    kneeRz = -40f;
                }
                else
                {
                    // Falling: arms windmill out, legs split, knees
                    // soft for the landing, slight crouch anticipation.
                    bodySquashY = 0.97f;
                    armPoseZ = 95f + Mathf.Sin(time * 14f) * 18f;
                    legSwing = 30f;
                    kneeLz = -20f;
                    kneeRz = -32f;
                    headOffsetY = -0.03f;
                }
            }

            if (crouching && grounded)
            {
                bodySquashY = 0.68f;
                bodyStretchX = 1.12f;
                headOffsetY = -0.06f;
                armPoseZ = 28f;
                kneeLz = -42f;
                kneeRz = -42f;
            }

            // Wall-slide: pressed to the stack, gripping hand up, feet
            // braced, slight lean away from the wall, head looking up.
            if (wallSliding)
            {
                bodySquashY = 0.94f;
                bodyStretchX = 1.05f;
                leanZ = 14f;               // away from facing/wall side
                armPoseZ = 158f;
                legSwing = 34f;
                kneeLz = -30f;
                kneeRz = -18f;
                headOffsetY = 0.03f;
                headTiltZ = -8f;
            }

            // Stack climb: lean into the face, head up watching the
            // next grip; the arm/leg cycle is applied below. Mantle:
            // deeper lean + tuck as he scrambles over the top edge.
            if (climbing)
            {
                bodySquashY = mantling ? 0.90f : 0.98f;
                bodyStretchX = mantling ? 1.08f : 1.02f;
                leanZ = mantling ? -16f : -8f; // into the stack/facing
                headOffsetY = 0.03f;
                headTiltZ = -6f;
            }

            // Ground-pound fall: streamlined tuck, arms pinned up,
            // legs together, hat straining. Recover: crater crouch.
            if (pounding)
            {
                bodySquashY = 1.14f;
                bodyStretchX = 0.90f;
                leanZ = 0f;
                armPoseZ = 172f;
                legSwing = 4f;
                kneeLz = -58f;
                kneeRz = -58f;
                headOffsetY = -0.05f;
            }
            else if (poundRecovering && grounded)
            {
                bodySquashY = 0.62f;
                bodyStretchX = 1.18f;
                armPoseZ = 36f;
                kneeLz = -46f;
                kneeRz = -46f;
                headOffsetY = -0.08f;
            }

            // Land squash (elastic-ish decay).
            if (landSquash > 0f)
            {
                float s = Mathf.Sin(landSquash * Mathf.PI) * landSquash;
                bodySquashY *= 1f - 0.09f * s; // knees absorb, not cartoon squash
                bodyStretchX *= 1f + 0.04f * s;
            }

            // Carry pose overrides arm swing: both arms up holding the box.
            float armLz, armRz;
            if (aiming && carrying)
            {
                // Cocked back for the throw, lean grows with aim height.
                float cock = Mathf.Sin(time * 9f) * 3f;
                armLz = 138f + cock;
                armRz = -138f - cock;
                leanZ += 10f;
                headTiltZ -= 10f;          // eyes on the arc
                headOffsetY += 0.02f;
                bodySquashY *= 0.96f;
            }
            else if (carrying)
            {
                float wobble = Mathf.Sin(time * 6f) * 4f;
                armLz = 168f + wobble;
                armRz = -168f - wobble;
                headOffsetY += 0.02f;
            }
            else if (climbing)
            {
                // Alternating overhead reach: one hand grips high
                // while the other pulls, swapping each half-cycle.
                float reach = Mathf.Sin(climbPhase) * 38f;
                armLz = 150f + reach;
                armRz = -(150f - reach);
            }
            else
            {
                // Opposite the same-side leg: left arm forward when the
                // right leg is, and vice versa.
                armLz = armPoseZ - armSwing;
                armRz = -armPoseZ + armSwing;
            }

            float legLz = legSwing;
            float legRz = -legSwing;
            if (!grounded) { legLz = legSwing; legRz = -legSwing * 0.6f; }
            if (climbing)
            {
                // Feet braced on the face, stepping opposite the arms,
                // knees bent into the face.
                float step = Mathf.Cos(climbPhase) * 28f;
                legLz = mantling ? 44f : 26f + step;
                legRz = mantling ? -20f : -(26f - step);
                kneeLz = mantling ? -52f : -34f - Mathf.Max(0f, step) * 0.5f;
                kneeRz = mantling ? -30f : -34f - Mathf.Max(0f, -step) * 0.5f;
            }

            // ---- one-shots (additive on top) ----
            float hatWobbleZ = 0f;
            float hatOffsetY = 0f;

            if (headbuttT >= 0f)
            {
                float t = headbuttT / HeadbuttDuration;
                if (t < 0.30f)
                {
                    // Anticipation dip.
                    float k = t / 0.30f;
                    bodySquashY *= 1f - 0.18f * k;
                    headOffsetY -= 0.10f * k;
                }
                else if (t < 0.55f)
                {
                    // Thrust: whole body stretches up, head/hat punch upward.
                    float k = (t - 0.30f) / 0.25f;
                    float ease = 1f - (1f - k) * (1f - k);
                    bodySquashY *= 0.82f + 0.38f * ease;   // dip -> stretch past 1
                    headOffsetY += -0.10f + 0.30f * ease;
                    armLz = Mathf.Lerp(armLz, 40f, ease);
                    armRz = Mathf.Lerp(armRz, -40f, ease);
                }
                else
                {
                    // Recover with a little overshoot settle.
                    float k = (t - 0.55f) / 0.45f;
                    float settle = Mathf.Sin(k * Mathf.PI) * (1f - k);
                    bodySquashY *= 1.20f - 0.20f * k - 0.05f * settle;
                    headOffsetY += 0.20f * (1f - k);
                    hatWobbleZ = Mathf.Sin(k * Mathf.PI * 3f) * 6f * (1f - k);
                }
            }

            if (hurtT >= 0f)
            {
                float t = hurtT / HurtDuration;
                float k = 1f - t;
                leanZ += 16f * k;                       // knockback tilt (away from facing)
                headTiltZ += -12f * k;
                hatWobbleZ += Mathf.Sin(t * Mathf.PI * 5f) * 14f * k;
                hatOffsetY += Mathf.Sin(t * Mathf.PI) * 0.08f; // hat pops up, settles back
                armLz = Mathf.Lerp(armLz, 120f, k);
                armRz = Mathf.Lerp(armRz, -120f, k);
            }

            if (deliverT >= 0f)
            {
                float t = deliverT / DeliverDuration;
                // Arms sweep from carry-up to toss-forward, body leans into it.
                float sweep = Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI);
                armLz = Mathf.Lerp(168f, 70f, t);
                armRz = Mathf.Lerp(-168f, -70f, t);
                leanZ -= 12f * sweep;
                bodyBobY += 0.05f * sweep;
            }

            // Dash: horizontal stretch, hard lean, arms swept back.
            float rootSpinZ = 0f;
            if (dashT >= 0f || dashing)
            {
                float k = dashT >= 0f
                    ? Mathf.Sin(Mathf.Clamp01(dashT / DashDuration) * Mathf.PI)
                    : 1f;
                bodyStretchX *= 1f + 0.30f * k;
                bodySquashY *= 1f - 0.16f * k;
                leanZ -= 26f * k;
                armLz = Mathf.Lerp(armLz, -42f, k);
                armRz = Mathf.Lerp(armRz, 42f, k);
                legLz = Mathf.Lerp(legLz, 38f, k);
                legRz = Mathf.Lerp(legRz, -14f, k);
                kneeLz = Mathf.Lerp(kneeLz, -18f, k);
                kneeRz = Mathf.Lerp(kneeRz, -64f, k); // trailing leg folds
                hatWobbleZ += -10f * k;
            }

            // Double jump / wall-jump: full backflip of the whole visual,
            // arms tucked, easing out at the top.
            if (doubleJumpT >= 0f)
            {
                float t = doubleJumpT / DoubleJumpDuration;
                float eased = t * t * (3f - 2f * t); // smoothstep
                rootSpinZ = -360f * eased;
                float tuck = Mathf.Sin(t * Mathf.PI);
                bodySquashY *= 1f - 0.05f * tuck;
                armLz = Mathf.Lerp(armLz, 150f, tuck);
                armRz = Mathf.Lerp(armRz, -150f, tuck);
                legLz = Mathf.Lerp(legLz, 42f, tuck);
                legRz = Mathf.Lerp(legRz, -42f, tuck);
                kneeLz = Mathf.Lerp(kneeLz, -66f, tuck);
                kneeRz = Mathf.Lerp(kneeRz, -66f, tuck);
                elbowLz = Mathf.Lerp(elbowLz, 48f, tuck);
                elbowRz = Mathf.Lerp(elbowRz, 48f, tuck);
            }

            // Pound impact: deep crater squash, arms thrown wide.
            if (poundImpactT >= 0f)
            {
                float t = poundImpactT / PoundImpactDuration;
                float k = Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI) * (1f - t * 0.5f);
                bodySquashY *= 1f - 0.34f * k;
                bodyStretchX *= 1f + 0.24f * k;
                armLz = Mathf.Lerp(armLz, 96f, k);
                armRz = Mathf.Lerp(armRz, -96f, k);
                hatOffsetY += 0.10f * k;
                hatWobbleZ += Mathf.Sin(t * Mathf.PI * 4f) * 10f * (1f - t);
            }

            // ---- apply ----
            Transform root = visual.VisualRoot;
            root.localRotation = Quaternion.Euler(0f, 0f, rootSpinZ);
            if (visual.UsingModel)
            {
                root.localScale = Vector3.one * visual.visualScale; // never negative-scale Humanoid
                root.localRotation = Quaternion.Euler(0f, facing >= 0f ? 0f : 180f, 0f); // model Y+90 inside => faces +X / -X
            }
            else
                root.localScale = new Vector3(facing * visual.visualScale, visual.visualScale, visual.visualScale);

            lastSquashX = bodyStretchX;
            lastSquashY = bodySquashY;
            Transform body = visual.Body;
            body.localScale = new Vector3(bodyStretchX, bodySquashY, 1f);
            body.localPosition = new Vector3(0f, -1f + bodyBobY, 0f);
            body.localRotation = Quaternion.Euler(0f, 0f, leanZ);

            if (visual.UsingModel) { if (grounded) runDistance += speedX * dt; ApplyFlashes(); return; }
            visual.HeadGroup.localRotation = Quaternion.Euler(0f, 0f, headTiltZ);
            visual.HeadGroup.localPosition = new Vector3(0f, 1.24f + headOffsetY, 0f);

            visual.Hat.localRotation = Quaternion.Euler(0f, 0f, hatWobbleZ);
            visual.Hat.localPosition = new Vector3(0f, 0.46f + hatOffsetY, 0f);

            visual.ArmL.localRotation = Quaternion.Euler(0f, 0f, armLz);
            visual.ArmR.localRotation = Quaternion.Euler(0f, 0f, armRz);
            if (visual.ElbowL != null)
                visual.ElbowL.localRotation = Quaternion.Euler(0f, 0f, elbowLz);
            if (visual.ElbowR != null)
                visual.ElbowR.localRotation = Quaternion.Euler(0f, 0f, elbowRz);
            visual.LegL.localRotation = Quaternion.Euler(0f, 0f, legLz);
            visual.LegR.localRotation = Quaternion.Euler(0f, 0f, legRz);
            if (visual.KneeL != null)
                visual.KneeL.localRotation = Quaternion.Euler(0f, 0f, kneeLz);
            if (visual.KneeR != null)
                visual.KneeR.localRotation = Quaternion.Euler(0f, 0f, kneeRz);

            float eyeScaleY = 1f - blinkAmount * 0.9f;
            visual.EyeL.localScale = new Vector3(1f, eyeScaleY, 1f);
            visual.EyeR.localScale = new Vector3(1f, eyeScaleY, 1f);

            if (grounded) runDistance += speedX * dt;
            DriveBillboard(vel, grounded, time);
            ApplyFlashes();
        }

        // Side-profile sprite frames (default until FBX): idle 0-3,
        // run 4-11, jump/fall 13/15, headbutt 17-20, carry 21,
        // carry-walk 25-32. Distance-keyed via stridePhase.
        void DriveBillboard(Vector3 vel, bool grounded, float time)
        {
            SpriteBillboard bb = visual.Billboard;
            if (bb == null) return;
            int frame;
            if (headbuttT >= 0f)
                frame = 17 + Mathf.Min(3, (int)(headbuttT / HeadbuttDuration * 4f));
            else if (!grounded)
                // Jump arc by vertical velocity (apex 0.30s, takeoff
                // ~13.7 u/s): launch / rise / apex hang / fall / dive.
                frame = vel.y > 8f ? 12
                      : vel.y > 2.5f ? 13
                      : vel.y > -2.5f ? 14
                      : vel.y > -9f ? 15 : 16;
            else if (carrying || (interactor != null && interactor.IsCarrying))
                frame = walkCycleActive
                    ? 25 + Mathf.FloorToInt(stridePhase * 8f) % 8 : 21;
            else if (walkCycleActive)
                frame = 4 + Mathf.FloorToInt(stridePhase * 8f) % 8;
            else
                frame = (int)(time * 2f) % 4;
            float bobY = (grounded && walkCycleActive)
                ? Mathf.Abs(Mathf.Sin(runPhase)) * 0.06f * dampedRun : 0f;
            bb.SetBob(bobY);
            bb.SetSquash(lastSquashX, lastSquashY);
            bb.SetFrame(frame, facing);
            Color tint = Color.white;
            if (flashAmount > 0f)
                tint = Color.Lerp(tint, new Color(1f, 0.35f, 0.3f), flashAmount * 0.7f);
            if (dashFlashAmount > 0f)
                tint = Color.Lerp(tint, new Color(0.55f, 0.9f, 1f), dashFlashAmount * 0.5f);
            bb.SetTint(tint);
        }

        static float Advance(float t, float duration, float dt)
        {
            if (t < 0f) return -1f;
            t += dt;
            return t >= duration ? -1f : t;
        }

        void DriveAnimator(Vector3 vel, bool grounded, float dt)
        {
            float maxSpeed = controller != null
                ? Mathf.Max(0.1f, controller.runSpeed) : 9f;
            float target = Mathf.Clamp01(Mathf.Abs(vel.x) / maxSpeed);
            animatorSpeed = Mathf.SmoothDamp(
                animatorSpeed, target, ref animatorSpeedVel, 0.08f);
            animator.SetFloat(SpeedHash, animatorSpeed);
            animator.SetBool(IsGroundedHash, grounded);
            animator.SetFloat(VelocityYHash, vel.y);
            bool isCarrying = carrying
                || (interactor != null && interactor.IsCarrying);
            animator.SetBool(IsCarryingHash, isCarrying);
            // Layer 1 = upper-body carry (Avatar Mask): legs keep
            // running on the base layer, arms never desync.
            if (animator.layerCount > 1)
            {
                carryLayerWeight = Mathf.SmoothDamp(
                    carryLayerWeight, isCarrying ? 1f : 0f,
                    ref carryLayerVel, 0.08f);
                animator.SetLayerWeight(1, carryLayerWeight);
            }
        }

        void ApplyFlashes()
        {
            if (visual.AllRenderers == null || baseColors == null) return;
            for (int i = 0; i < visual.AllRenderers.Length; i++)
            {
                Renderer r = visual.AllRenderers[i];
                if (r == null) continue;
                Color c = baseColors[i];
                if (dashFlashAmount > 0f) c = Color.Lerp(c, new Color(0.45f, 0.9f, 1f), dashFlashAmount * 0.55f);
                if (flashAmount > 0f) c = Color.Lerp(c, new Color(1f, 0.25f, 0.2f), flashAmount * 0.75f);
                if (hatFlashAmount > 0f && r == visual.HatRenderer)
                    c = Color.Lerp(c, Color.white, hatFlashAmount * 0.8f);
                mpb.Clear();
                mpb.SetColor("_BaseColor", c);
                mpb.SetColor("_Color", c);
                r.SetPropertyBlock(mpb);
            }
        }
    }
}
