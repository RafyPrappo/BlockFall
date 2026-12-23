using BlockFall.Audio;
using BlockFall.Boxes;
using BlockFall.Effects;
using BlockFall.Equipment;
using BlockFall.Feel;
using BlockFall.Gameplay;
using BlockFall.Input;
using UnityEngine;

namespace BlockFall.Character
{

    /// <summary>
    /// The Sorter's movement: walk/run/crouch, jump (coyote + buffer),
    /// plus the expansion abilities —
    ///   Dash          L / Left Alt / LB. Short burst with i-frames
    ///                 (capsule disabled for the dash + a beat, so falling
    ///                 boxes can neither hurt nor be caught mid-dash) and
    ///                 a cooldown exposed as DashCooldown01 for the HUD.
    ///   Double jump   unlockable: Inspector doubleJumpUnlocked, or
    ///                 MovementUnlocks (PlayerPrefs bf_unlock_doublejump /
    ///                 session flag) for the upgrades stream. Default off.
    ///   Wall-slide /  press toward a stacked-block column (or solid wall)
    ///   wall-jump     while airborne to slide slowly; jump to kick away.
    ///   Ground-pound  crouch/down pressed mid-air: brief hover, then a
    ///                 slam. Landing breaks a light (headbutt-breakable)
    ///                 landed stack top underfoot, with shake + dust AoE.
    /// Carry-throw aiming lives in PlayerInteractor; while aiming this
    /// controller slows the Sorter and suppresses jump/crouch verbs so
    /// W/S can steer the aim instead.
    ///
    /// Depth lanes were assessed and deliberately NOT implemented: the
    /// grid, catch/headbutt trigger checks, push and delivery zones all
    /// assume the z=0 plane (rb is FreezePositionZ and x-clamped below),
    /// so a lane shift would either dodge every box (trivialising the
    /// drop zone) or keep catching on lane 0 while looking elsewhere
    /// (unreadable). Revisit only with a grid/catch redesign.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class PlayerController : MonoBehaviour
    {
        // Dash cooldown multipliers, one key per writer so the two
        // sources stack instead of overwriting each other: permanent
        // upgrades (Oiled Boots, UpgradeApplier) and equipped gear
        // (Dash Boots, EquipmentState). Effective cooldown is
        // dashCooldown * upgrades * equipment, product clamped
        // 0.3..1 (see EffectiveDashCooldown).
        public const string DashMultUpgradesKey = "bf_dash_mult_upgrades";
        public const string DashMultEquipmentKey = "bf_dash_mult_equipment";
        /// <summary>Retired shared key both writers used to fight over;
        /// writers delete it, the controller ignores it.</summary>
        public const string LegacyDashMultKey = "bf_dash_cooldown_mult";

        [Header("Speeds")]
        public float walkSpeed = 5f;
        public float runSpeed = 9f;
        public float crouchSpeed = 2.5f;

        [Header("Jump")]
        public float jumpForce = 7.6f; // ~2.9u jump: clears 2 blocks (2.4u)
        public float groundCheckDistance = 0.9f;
        [Tooltip("Grace period to still jump after leaving a ledge.")]
        public float coyoteTime = 0.10f;
        [Tooltip("A jump pressed this early before landing still fires.")]
        public float jumpBufferTime = 0.12f;
        [Tooltip("Unlockable double jump. The upgrades stream can also " +
                 "set MovementUnlocks.DoubleJumpUnlocked (persistent) or " +
                 "DoubleJumpSessionUnlocked (this run only).")]
        public bool doubleJumpUnlocked = false;
        public float doubleJumpForceScale = 0.92f;

        [Header("Dash")]
        public float dashSpeed = 16f;
        public float dashDuration = 0.18f;
        public float dashCooldown = 1.2f;
        [Tooltip("Extra i-frame time after the dash ends.")]
        public float dashInvulnerableTail = 0.06f;

        [Header("Wall slide / jump")]
        public float wallCheckDistance = 0.85f;
        public float wallSlideMaxFallSpeed = 2.2f;
        public float wallJumpAwaySpeed = 6.5f;
        public float wallJumpForceScale = 0.95f;
        [Tooltip("After a wall-jump, input toward the wall is ignored " +
                 "this long so the kick-away is not cancelled.")]
        public float wallJumpLockout = 0.18f;

        [Header("Ground pound")]
        public float poundHoverTime = 0.12f;
        public float poundSlamSpeed = 24f;
        public float poundRecoverTime = 0.28f;
        public float poundBounceSpeed = 4.5f;

        [Header("Crouch")]
        public float crouchHeightMultiplier = 0.5f;

        private Rigidbody rb;
        private CapsuleCollider capsule;
        private float originalHeight;
        private Vector3 originalCenter;

        private float horizontalInput;
        private bool isGrounded;
        private bool isCrouching;
        private bool isRunning;
        private float facing = 1f;
        private PlayerStatus status;
        private PlayerInputReader input;
        private PlayerInteractor interactor;
        private SorterAnimator animator;
        private float coyoteTimer;
        private float jumpBufferTimer;
        private bool wasGrounded = true;
        private float prevVelocityY;

        // Ability state.
        private bool doubleJumpUsed;
        private float dashTimer;          // >0 while dashing
        private float dashCooldownTimer;  // >0 while recharging
        private float invulnerableTimer;  // >0 = i-frames (capsule off)
        private float dashDirection = 1f;
        private int wallDirection;        // -1 wall left, +1 wall right, 0 none
        private bool isWallSliding;
        private float wallJumpLockoutTimer;
        private float wallJumpKickDir;   // direction of the kick-away
        private float wallDustTimer;
        private bool isPounding;
        private float poundHoverTimer;
        private float poundRecoverTimer;

        public bool IsGrounded { get { return isGrounded; } }
        public float HorizontalInput { get { return horizontalInput; } }
        public bool IsCrouching { get { return isCrouching; } }
        public bool IsRunning { get { return isRunning; } }
        public float Facing { get { return facing; } }
        public PlayerInputReader InputReader { get { return input; } }

        public bool HasDoubleJump
        {
            get { return doubleJumpUnlocked || MovementUnlocks.HasDoubleJump; }
        }
        public bool DoubleJumpReady
        {
            get { return HasDoubleJump && !doubleJumpUsed && !isGrounded; }
        }
        public bool IsDashing { get { return dashTimer > 0f; } }

        /// <summary>
        /// Dash cooldown after the upgrade and equipment multipliers
        /// (each clamped 0.3..1, product clamped 0.3..1). Read from
        /// PlayerPrefs at dash time so a shop purchase or equip change
        /// applies to the very next dash.
        /// </summary>
        public float EffectiveDashCooldown
        {
            get
            {
                float mult = CombineDashCooldownMult(
                    PlayerPrefs.GetFloat(DashMultUpgradesKey, 1f),
                    PlayerPrefs.GetFloat(DashMultEquipmentKey, 1f));
                return dashCooldown * mult;
            }
        }

        /// <summary>
        /// Pure dash-multiplier combine (EditMode-testable): each
        /// source clamped 0.3..1, product clamped 0.3..1, so Oiled
        /// Boots (0.55 at max) + Dash Boots (0.70) stack to 0.385 and
        /// a corrupt pref can never zero or lengthen the cooldown.
        /// </summary>
        public static float CombineDashCooldownMult(float upgrades,
                                                    float equipment)
        {
            float up = Mathf.Clamp(upgrades, 0.3f, 1f);
            float eq = Mathf.Clamp(equipment, 0.3f, 1f);
            return Mathf.Clamp(up * eq, 0.3f, 1f);
        }

        /// <summary>1 = dash ready, 0 = just used. Drives the HUD pip.</summary>
        public float DashCooldown01
        {
            get
            {
                float effective = EffectiveDashCooldown;
                if (effective <= 0f) return 1f;
                return 1f - Mathf.Clamp01(dashCooldownTimer / effective);
            }
        }
        /// <summary>Dash i-frames. Enforced here by disabling the capsule
        /// (Block's trigger checks need it), and exposed so other damage
        /// paths (burn ticks, future hazards) can honour it too.</summary>
        public bool IsInvulnerable { get { return invulnerableTimer > 0f; } }
        public bool IsWallSliding { get { return isWallSliding; } }
        public int WallDirection { get { return wallDirection; } }
        public bool IsGroundPounding { get { return isPounding; } }
        public bool IsPoundRecovering { get { return poundRecoverTimer > 0f; } }

        private void Awake()
        {
            rb = GetComponent<Rigidbody>();
            status = GetComponent<PlayerStatus>();
            interactor = GetComponent<PlayerInteractor>();
            animator = GetComponent<SorterAnimator>();
            // Input System reader: setup puts it on the Player; auto-add so
            // movement works even if setup was never run.
            input = GetComponent<PlayerInputReader>();
            if (input == null) input = PlayerInputReader.Instance;
            if (input == null) input = gameObject.AddComponent<PlayerInputReader>();
            capsule = GetComponent<CapsuleCollider>();
            if (capsule != null)
            {
                originalHeight = capsule.height;
                originalCenter = capsule.center;
            }
        }

        private bool Blocked
        {
            get
            {
                return GameManager.Instance != null
                    && (GameManager.Instance.IsPaused
                        || GameManager.Instance.IsGameOver);
            }
        }

        private bool Stunned { get { return status != null && status.IsStunned; } }
        private bool Aiming { get { return interactor != null && interactor.IsAiming; } }

        private void Update()
        {
            if (input == null) input = PlayerInputReader.Ensure();
            if (interactor == null) interactor = GetComponent<PlayerInteractor>();
            if (animator == null) animator = GetComponent<SorterAnimator>();
            horizontalInput = input.MoveX;
            isRunning = input.RunHeld;
            // While aiming a throw, S/Down steers the aim: no crouch.
            isCrouching = input.CrouchHeld && !Aiming && !isPounding;
            if (Mathf.Abs(horizontalInput) > 0.2f && wallJumpLockoutTimer <= 0f)
                facing = Mathf.Sign(horizontalInput);

            float dt = Time.deltaTime;
            dashCooldownTimer = Mathf.Max(0f, dashCooldownTimer - dt);
            wallJumpLockoutTimer = Mathf.Max(0f, wallJumpLockoutTimer - dt);
            poundRecoverTimer = Mathf.Max(0f, poundRecoverTimer - dt);
            if (invulnerableTimer > 0f)
            {
                invulnerableTimer -= dt;
                if (invulnerableTimer <= 0f && capsule != null)
                    capsule.enabled = true;
            }

            // Coyote time: refreshed while grounded and not rising (the
            // ground ray still hits for a few frames after a jump starts,
            // and that must not grant a double jump).
            if (isGrounded && rb.linearVelocity.y <= 0.5f)
                coyoteTimer = coyoteTime;
            else
                coyoteTimer = Mathf.Max(0f, coyoteTimer - dt);

            // Jump buffer: remember a press briefly so pressing just before
            // landing still jumps. Headbutt is the same physical verb (jump
            // into a box), so it buffers a jump too. Can't jump while
            // crouched, stunned, aiming, pounding, paused or game over.
            if (!Blocked && (input.JumpPressed || input.HeadbuttPressed)
                && !isCrouching && !Aiming && !isPounding && !Stunned)
                jumpBufferTimer = jumpBufferTime;
            else
                jumpBufferTimer = Mathf.Max(0f, jumpBufferTimer - dt);

            // Dash press: not while stunned/aiming/pounding/recovering.
            if (!Blocked && input.DashPressed && dashCooldownTimer <= 0f
                && dashTimer <= 0f && !Stunned && !Aiming && !isPounding
                && poundRecoverTimer <= 0f)
                StartDash();

            // Ground-pound press: crouch/down tapped mid-air.
            if (!Blocked && input.CrouchPressed && !isGrounded
                && !Stunned && !Aiming && !isPounding && dashTimer <= 0f
                && rb.linearVelocity.y < 3f)
                StartGroundPound();

            UpdateCrouchCollider();
        }

        private void StartDash()
        {
            dashDirection = Mathf.Abs(horizontalInput) > 0.2f
                ? Mathf.Sign(horizontalInput) : facing;
            facing = dashDirection;
            dashTimer = dashDuration;
            dashCooldownTimer = EffectiveDashCooldown;
            invulnerableTimer = dashDuration + dashInvulnerableTail;
            isWallSliding = false;
            // I-frames: Block decides catch/headbutt/damage in
            // OnTriggerEnter against this capsule, so disabling it for
            // the dash makes the Sorter pass through falling boxes.
            // Gravity is suspended while dashing (FixedUpdate), so losing
            // ground collision for 0.18s cannot drop him through the floor.
            if (capsule != null) capsule.enabled = false;
            Vector3 vel = rb.linearVelocity;
            vel.x = dashDirection * dashSpeed;
            vel.y = 0f;
            rb.linearVelocity = vel;
            if (animator != null) animator.PlayDash();
            AudioManager.SfxAt(SfxId.NearMiss, transform.position, 0.55f, 1.35f);
            BlockFallEffects.LandingDust(transform.position + Vector3.down * 0.6f);
            PlayerInputReader.RumbleNow(0.15f, 0.30f, 0.08f);
        }

        private void StartGroundPound()
        {
            isPounding = true;
            poundHoverTimer = poundHoverTime;
            isWallSliding = false;
            Vector3 vel = rb.linearVelocity;
            vel.x = 0f;
            vel.y = 0f;
            rb.linearVelocity = vel;
            if (animator != null) animator.PlayGroundPound();
            AudioManager.SfxAt(SfxId.Jump, transform.position, 0.5f, 0.7f);
        }

        private void UpdateCrouchCollider()
        {
            if (capsule == null) return;
            float targetHeight = isCrouching
                ? originalHeight * crouchHeightMultiplier
                : originalHeight;

            // When trying to stand up, check there's headroom first
            if (!isCrouching && capsule.height < originalHeight)
            {
                float checkDistance = originalHeight - capsule.height;
                if (Physics.Raycast(transform.position, Vector3.up, checkDistance + 0.2f))
                    return; // blocked overhead, stay small
            }

            capsule.height = targetHeight;
            // Shift center down so feet stay planted
            capsule.center = originalCenter + Vector3.down * (originalHeight - targetHeight) / 2f;
        }

        /// <summary>Nearest wall/stack face on one side, or false.
        /// Accepts landed/falling Blocks (trigger colliders) and solid
        /// non-trigger geometry; ignores zone triggers and the Sorter
        /// himself. Two probe heights so a one-block stack still counts
        /// at ankle level and a tall stack at chest level.</summary>
        private bool ProbeWall(int dir)
        {
            Vector3[] origins =
            {
                transform.position + Vector3.up * 0.35f,
                transform.position + Vector3.down * 0.35f,
            };
            for (int i = 0; i < origins.Length; i++)
            {
                RaycastHit[] hits = Physics.RaycastAll(
                    origins[i], Vector3.right * dir, wallCheckDistance);
                for (int h = 0; h < hits.Length; h++)
                {
                    Collider c = hits[h].collider;
                    if (c == null || c == capsule) continue;
                    if (c.GetComponentInParent<Block>() != null) return true;
                    if (!c.isTrigger) return true; // solid wall/ground edge
                }
            }
            return false;
        }

        /// <summary>Filtered ground probe for the pound impact: distance
        /// to the nearest Block top or solid floor below, -1 if none.
        /// (The plain grounded ray also hits zone triggers, which must
        /// not count as poundable ground.)</summary>
        private float ProbeGroundDistance()
        {
            RaycastHit[] hits = Physics.RaycastAll(
                transform.position, Vector3.down, groundCheckDistance + 0.25f);
            float best = -1f;
            for (int h = 0; h < hits.Length; h++)
            {
                Collider c = hits[h].collider;
                if (c == null || c == capsule) continue;
                if (c.GetComponentInParent<Block>() == null && c.isTrigger)
                    continue;
                if (best < 0f || hits[h].distance < best) best = hits[h].distance;
            }
            return best;
        }

        private void FixedUpdate()
        {
            isGrounded = Physics.Raycast(
                transform.position,
                Vector3.down,
                groundCheckDistance
            );
            if (isGrounded) doubleJumpUsed = false;

            // Ground-pound impact: slamming and the floor/stack top is
            // right underfoot. Checked before the landing feel so the
            // pound owns its impact feedback.
            if (isPounding && poundHoverTimer <= 0f
                && rb.linearVelocity.y < -6f)
            {
                float groundDist = ProbeGroundDistance();
                if (groundDist >= 0f && groundDist <= groundCheckDistance)
                {
                    PoundImpact();
                    wasGrounded = isGrounded;
                    prevVelocityY = rb.linearVelocity.y;
                    ClampToPlayfield();
                    return;
                }
            }

            // Landing feel: thud + (for hard falls) shake/rumble, scaled
            // by impact speed. prevVelocityY is last step's fall speed.
            if (isGrounded && !wasGrounded && prevVelocityY < -2.5f
                && !isPounding)
            {
                float impact01 = Mathf.Clamp01((-prevVelocityY - 2.5f) / 7f);
                AudioManager.SfxAt(SfxId.Land, transform.position,
                                   0.45f + 0.55f * impact01,
                                   1.05f - 0.25f * impact01);
                if (impact01 > 0.45f)
                {
                    CameraShake.AddTrauma(0.25f * impact01);
                    PlayerInputReader.RumbleNow(0.35f * impact01,
                                                0.20f * impact01, 0.14f);
                }
            }
            wasGrounded = isGrounded;

            Vector3 vel = rb.linearVelocity;

            // --- dash overrides everything horizontal, gravity paused ---
            if (dashTimer > 0f)
            {
                dashTimer -= Time.fixedDeltaTime;
                vel.x = dashDirection * dashSpeed;
                vel.y = 0f;
                prevVelocityY = vel.y;
                rb.linearVelocity = vel;
                ClampToPlayfield();
                return;
            }

            // --- ground pound: hover, then slam straight down ---
            if (isPounding)
            {
                if (poundHoverTimer > 0f)
                {
                    poundHoverTimer -= Time.fixedDeltaTime;
                    vel.x = 0f;
                    vel.y = 0f;
                }
                else
                {
                    vel.x = 0f;
                    vel.y = -poundSlamSpeed;
                }
                prevVelocityY = vel.y;
                rb.linearVelocity = vel;
                ClampToPlayfield();
                return;
            }

            float speed = isCrouching ? crouchSpeed
                        : isRunning   ? runSpeed
                        : walkSpeed;
            if (Aiming) speed *= 0.35f;               // plant feet to throw
            if (poundRecoverTimer > 0f) speed = 0f;   // stuck in the crater
            if (status != null) speed *= status.SpeedMultiplier;

            float moveX = horizontalInput;
            vel.x = moveX * speed;
            if (wallJumpLockoutTimer > 0f)
            {
                // Sustain the kick-away (vel.x is overwritten from input
                // every step) and ignore input back toward the wall
                // until the lockout ends.
                float kick = wallJumpKickDir * wallJumpAwaySpeed
                    * Mathf.Clamp01(wallJumpLockoutTimer / wallJumpLockout);
                if (Mathf.Sign(moveX) != wallJumpKickDir
                    || Mathf.Abs(kick) > Mathf.Abs(vel.x))
                    vel.x = kick;
            }

            // --- wall slide: airborne, pressing into a stack/wall ---
            wallDirection = 0;
            isWallSliding = false;
            if (!isGrounded && !Stunned && Mathf.Abs(horizontalInput) > 0.2f)
            {
                int dir = horizontalInput > 0f ? 1 : -1;
                if (ProbeWall(dir))
                {
                    wallDirection = dir;
                    if (vel.y < 1f)
                    {
                        isWallSliding = true;
                        vel.y = Mathf.Max(vel.y, -wallSlideMaxFallSpeed);
                        vel.x = 0f; // pressed against the stack
                        facing = dir;
                        wallDustTimer -= Time.fixedDeltaTime;
                        if (wallDustTimer <= 0f)
                        {
                            wallDustTimer = 0.16f;
                            BlockFallEffects.LandingDust(
                                transform.position
                                + new Vector3(dir * 0.55f, -0.3f, 0f));
                        }
                    }
                }
            }

            // --- jumps: ground/coyote, wall, then double (in that order) ---
            // Aiming suppresses jumps here too (not only when buffering):
            // W/Up steers the throw arc and must never also jump, even
            // if the press landed a frame before aiming started.
            if (Aiming) jumpBufferTimer = 0f;
            bool canJump = isGrounded || coyoteTimer > 0f;
            if (jumpBufferTimer > 0f && !isCrouching && !Stunned && !Aiming)
            {
                if (canJump)
                {
                    vel.y = jumpForce;
                    jumpBufferTimer = 0f;
                    coyoteTimer = 0f;
                    AudioManager.SfxAt(SfxId.Jump, transform.position, 0.8f);
                }
                else if (isWallSliding)
                {
                    vel.x = -wallDirection * wallJumpAwaySpeed;
                    vel.y = jumpForce * wallJumpForceScale;
                    facing = -wallDirection;
                    wallJumpKickDir = -wallDirection;
                    wallJumpLockoutTimer = wallJumpLockout;
                    isWallSliding = false;
                    jumpBufferTimer = 0f;
                    // Wall-jump refreshes the double jump: climbing a
                    // tall stack stays possible once unlocked.
                    doubleJumpUsed = false;
                    if (animator != null) animator.PlayDoubleJump();
                    AudioManager.SfxAt(SfxId.Jump, transform.position, 0.85f, 1.1f);
                    BlockFallEffects.LandingDust(
                        transform.position
                        + new Vector3(wallDirection * 0.55f, -0.4f, 0f));
                    PlayerInputReader.RumbleNow(0.12f, 0.20f, 0.07f);
                }
                else if (HasDoubleJump && !doubleJumpUsed)
                {
                    vel.y = jumpForce * doubleJumpForceScale;
                    doubleJumpUsed = true;
                    jumpBufferTimer = 0f;
                    if (animator != null) animator.PlayDoubleJump();
                    AudioManager.SfxAt(SfxId.Jump, transform.position, 0.8f, 1.3f);
                    BlockFallEffects.PickupSparkle(
                        transform.position + Vector3.down * 0.7f);
                    PlayerInputReader.RumbleNow(0.10f, 0.18f, 0.06f);
                }
            }

            prevVelocityY = vel.y;
            rb.linearVelocity = vel;
            ClampToPlayfield();
        }

        private void PoundImpact()
        {
            isPounding = false;
            Vector3 feet = transform.position + Vector3.down * 0.8f;
            bool broke = false;

            // Break a light landed stack top directly underfoot. "Light"
            // = the types a headbutt breaks (Light/Ice), so the pound
            // follows the same material rule the player already knows.
            GridManager grid = GridManager.Instance;
            if (grid != null)
            {
                int col = grid.NearestColumn(transform.position.x);
                if (col >= 0
                    && Mathf.Abs(grid.GetColumnX(col) - transform.position.x)
                       < grid.columnWidth * 0.75f)
                {
                    int row = grid.GetColumnHeight(col) - 1;
                    Block top = row >= 0 ? grid.GetBlock(col, row) : null;
                    if (top != null && top.isLanded
                        && BoxTypes.Get(top.boxType).headbutt
                           == HeadbuttResult.Break)
                    {
                        top.BreakBlock(true); // score/combo/collapse inside
                        broke = true;
                    }
                }
            }

            // AoE feedback either way: shake, dust ring, thud, rumble.
            CameraShake.AddTrauma(broke ? 0.42f : 0.34f);
            HitStop.Freeze(0.05f, 0.08f);
            AudioManager.SfxAt(SfxId.BoxLandHeavy, feet, 1f, 0.8f);
            BlockFallEffects.LandingDust(feet);
            BlockFallEffects.LandingDust(feet + Vector3.left * 0.9f);
            BlockFallEffects.LandingDust(feet + Vector3.right * 0.9f);
            PlayerInputReader.RumbleNow(0.55f, 0.35f, 0.16f);
            if (animator != null) animator.PlayPoundImpact();

            Vector3 vel = rb.linearVelocity;
            vel.x = 0f;
            if (broke)
            {
                // Bounce off the shattered top, ready to act again.
                vel.y = poundBounceSpeed;
                doubleJumpUsed = false;
            }
            else
            {
                vel.y = 0f;
                poundRecoverTimer = poundRecoverTime;
            }
            rb.linearVelocity = vel;
        }

        private void ClampToPlayfield()
        {
            // Stay inside the playfield (base zones end at +/-7.4;
            // wider sectors widen this via PlayfieldWidthConfig).
            Vector3 pos = rb.position;
            float clampX = PlayfieldWidthConfig.PlayerClampX;
            pos.x = Mathf.Clamp(pos.x, -clampX, clampX);
            pos.z = 0f;
            rb.position = pos;
        }

        private void OnDisable()
        {
            // Never leave the capsule disabled by a dash i-frame if the
            // object is disabled/reloaded mid-dash.
            if (capsule != null) capsule.enabled = true;
            invulnerableTimer = 0f;
            dashTimer = 0f;
            isPounding = false;
            isWallSliding = false;
        }
    }
}
