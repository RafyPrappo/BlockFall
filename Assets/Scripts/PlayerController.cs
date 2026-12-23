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
    ///   Stack climb   hold Up (W/Up/stick up) + toward a landed stack
    ///                 to grip its side; Up/Down climb the face, holding
    ///                 toward at the top mantles onto the stack top,
    ///                 pressing away lets go, Space/A (or J/Y) jumps off.
    ///                 Catch from the top hang (or stood on top) lifts
    ///                 the topmost landed block (PlayerInteractor).
    ///                 Gripping past landed Fire/Ice/Radiation/Magnetic
    ///                 boxes midway uses PlayerStatus's landed-elemental
    ///                 telegraph/cooldown ticks; gripping Heavy Iron in
    ///                 the climbed column ticks damage + a grip-breaking
    ///                 stun on the same telegraph/cooldown.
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

        [Header("Jump (worker, not superman)")]
        [Tooltip("Held jump apex walking/standing, world units (~1 block).")]
        public float jumpHeight = 1.05f;
        [Tooltip("Held jump apex at a run: momentum helps a little.")]
        public float jumpHeightRun = 1.22f;
        [Tooltip("Held jump apex carrying a box: load keeps him low.")]
        public float jumpHeightCarry = 0.72f;
        [Tooltip("One honest gravity for rise and fall (u/s^2).")]
        public float jumpGravity = 25f;
        [Tooltip("Slightly heavier fall so he comes back down promptly.")]
        public float fallGravityMultiplier = 1.25f;
        [Tooltip("Released rise: tap = short hop.")]
        public float jumpReleaseGravityMultiplier = 1.9f;
        public float maxFallSpeed = 14f;
        /// <summary>Apex for current state: carry < walk < run.</summary>
        public float CurrentJumpHeight
        {
            get
            {
                if (interactor != null && interactor.IsCarrying)
                    return jumpHeightCarry;
                if (isRunning && Mathf.Abs(horizontalInput) > 0.2f)
                    return jumpHeightRun;
                return jumpHeight;
            }
        }
        /// <summary>Takeoff velocity v = sqrt(2 g h).</summary>
        public float JumpVelocity
        {
            get { return Mathf.Sqrt(2f * jumpGravity * CurrentJumpHeight); }
        }
        public float RiseGravity { get { return jumpGravity; } }
        public float groundCheckDistance = 0.9f;
        [Tooltip("Grace period to still jump after leaving a ledge.")]
        public float coyoteTime = 0.10f;
        [Tooltip("A jump pressed this early before landing still fires.")]
        public float jumpBufferTime = 0.12f;
        [Tooltip("Unlockable double jump. The upgrades stream can also " +
                 "set MovementUnlocks.DoubleJumpUnlocked (persistent) or " +
                 "DoubleJumpSessionUnlocked (this run only).")]
        public bool doubleJumpUnlocked = false; // retired: worker has no double jump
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

        [Header("Stack climb")]
        [Tooltip("Vertical climb speed up/down a stack face (before status slow/disrupt).")]
        public float climbSpeed = 2.6f;
        [Tooltip("How far from the stack face (player centre to face) a grip can start.")]
        public float climbReach = 1.05f;
        [Tooltip("Player-centre distance from the stack face while gripping " +
                 "(grip x = column centre - dir * (columnWidth/2 + this)).")]
        public float climbGripClearance = 0.42f;
        public float mantleDuration = 0.24f;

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
        private float landRecoverTimer; // knees absorb: brief slow after hard landing
        // Stack-climb state.
        private bool isClimbing;
        private bool isMantling;
        private int climbColumn = -1;
        private int climbDir;           // direction from player into the stack
        private bool climbIntent;       // Up + toward a climbable stack (push yields)
        private float mantleTimer;
        private Vector3 mantleFrom;
        private float climbDustTimer;
        private float climbHintTimer = 0.35f;
        private bool hasClimbed;        // climb hint retires after first grip

        public bool IsGrounded { get { return isGrounded; } }
        public float HorizontalInput { get { return horizontalInput; } }
        public bool IsCrouching { get { return isCrouching; } }
        public bool IsRunning { get { return isRunning; } }
        public float Facing { get { return facing; } }
        public PlayerInputReader InputReader { get { return input; } }

        public bool HasDoubleJump
        {
            get { return false; } // no double jump, unlocks ignored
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
        /// <summary>Gripping a stack side (including the mantle onto
        /// its top). Gravity is off; Up/Down move along the face.</summary>
        public bool IsClimbing { get { return isClimbing; } }
        public bool IsMantling { get { return isMantling; } }
        /// <summary>Column being climbed, -1 when not climbing. Catch
        /// lifts this column's topmost landed block from the hang.</summary>
        public int ClimbColumn { get { return isClimbing ? climbColumn : -1; } }
        public int ClimbDirection { get { return isClimbing ? climbDir : 0; } }
        /// <summary>Holding Up + toward a climbable stack: push must
        /// yield so the grip, not a shove, answers the input.</summary>
        public bool ClimbIntent { get { return climbIntent; } }

        /// <summary>Pure climb geometry (EditMode-testable): centre
        /// height of the top hang, where Catch reaches the topmost
        /// block and holding toward mantles on.</summary>
        public static float ClimbHangCenterY(float topSurfaceY)
        {
            return topSurfaceY + 0.55f;
        }

        /// <summary>Pure climb geometry: centre height standing on a
        /// surface (stack top after a mantle, support at climb bottom).</summary>
        public static float ClimbStandCenterY(float surfaceY, float halfHeight)
        {
            return surfaceY + halfHeight;
        }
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
            // While climbing, S/Down is climb-down: also no crouch.
            isCrouching = input.CrouchHeld && !Aiming && !isPounding
                && !isClimbing;
            if (isClimbing) facing = climbDir;
            else if (Mathf.Abs(horizontalInput) > 0.2f && wallJumpLockoutTimer <= 0f)
                facing = Mathf.Sign(horizontalInput);

            // Climb intent + hint: Up held while pressing toward a
            // landed stack. Computed here so the jump buffer below can
            // tell W/Up-the-climb-axis from Space/A-the-jump-button.
            int hintColumn = -1, hintDir = 0;
            bool climbCandidate = !isClimbing && CanClimbNow
                && TryFindClimbCandidate(out hintColumn, out hintDir);
            climbIntent = isClimbing
                || (climbCandidate && input.MoveY > 0.35f);
            UpdateClimbHint(climbCandidate, hintColumn, hintDir);

            // A stun (e.g. gripping Heavy Iron midway) breaks the grip.
            if (isClimbing && !isMantling && Stunned)
                DetachClimb(0f, 0f);

            float dt = Time.deltaTime;
            dashCooldownTimer = Mathf.Max(0f, dashCooldownTimer - dt);
            wallJumpLockoutTimer = Mathf.Max(0f, wallJumpLockoutTimer - dt);
            poundRecoverTimer = Mathf.Max(0f, poundRecoverTimer - dt);
            landRecoverTimer = Mathf.Max(0f, landRecoverTimer - dt);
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
            // Climb exception: W/Up is the climb axis, so while climbing
            // (or gripping this frame) only Space/A or J/Y buffer — that
            // press jumps OFF the stack instead of starting a climb.
            bool jumpPress = input.HeadbuttPressed || input.JumpButtonPressed
                || (input.JumpPressed && !climbIntent);
            if (!Blocked && jumpPress
                && !isCrouching && !Aiming && !isPounding && !Stunned)
                jumpBufferTimer = jumpBufferTime;
            else
                jumpBufferTimer = Mathf.Max(0f, jumpBufferTimer - dt);

            // Dash press: not while stunned/aiming/pounding/recovering.
            if (!Blocked && input.DashPressed && dashCooldownTimer <= 0f
                && dashTimer <= 0f && !Stunned && !Aiming && !isPounding
                && poundRecoverTimer <= 0f)
                StartDash();

            // Ground-pound press: crouch/down tapped mid-air. While
            // climbing, Down is climb-down, never a pound.
            if (!Blocked && input.CrouchPressed && !isGrounded
                && !Stunned && !Aiming && !isPounding && dashTimer <= 0f
                && !isClimbing && rb.linearVelocity.y < 3f)
                StartGroundPound();

            UpdateCrouchCollider();
        }

        private void StartDash()
        {
            // Dashing off a climb always leaves away from the stack:
            // dashing into the face would phase through the column.
            dashDirection = isClimbing ? -climbDir
                : Mathf.Abs(horizontalInput) > 0.2f
                ? Mathf.Sign(horizontalInput) : facing;
            if (isClimbing) EndClimb();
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
            if (isClimbing) EndClimb();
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


        // ---------- stack climb ----------

        private float CapsuleHalfHeight
        {
            get { return originalHeight > 0f ? originalHeight * 0.5f : 1f; }
        }

        private bool CanClimbNow
        {
            get
            {
                return !Blocked && !Stunned && !Aiming && dashTimer <= 0f
                    && !isPounding && poundRecoverTimer <= 0f;
            }
        }

        private static float TopSurfaceY(GridManager grid, int column)
        {
            return grid.groundY
                + grid.GetLandedHeight(column) * grid.blockHeight;
        }

        /// <summary>Support surface under a world x: the landed stack
        /// top of the column covering x, else the floor. The climb
        /// grip x sits over the neighbouring column, so descending
        /// beside a tall stack lands on a shorter neighbour, not
        /// through it.</summary>
        private float SupportSurfaceY(float worldX)
        {
            GridManager grid = GridManager.Instance;
            if (grid == null) return 0.15f;
            int col = grid.NearestColumn(worldX);
            if (col >= 0
                && Mathf.Abs(grid.GetColumnX(col) - worldX)
                   <= grid.columnWidth * 0.5f)
                return TopSurfaceY(grid, col);
            return grid.groundY;
        }

        /// <summary>The landed stack the Sorter is pressing toward, if
        /// its face is in grip reach and its top is above his feet.
        /// Only landed rows count: a falling/held box above the stack
        /// does not extend the face.</summary>
        private bool TryFindClimbCandidate(out int column, out int dir)
        {
            column = -1;
            dir = 0;
            GridManager grid = GridManager.Instance;
            if (grid == null || Mathf.Abs(horizontalInput) <= 0.35f)
                return false;
            dir = horizontalInput > 0f ? 1 : -1;
            column = grid.NearestColumn(transform.position.x
                                        + dir * grid.columnWidth * 0.8f);
            if (column < 0) return false;
            float columnX = grid.GetColumnX(column);
            if ((columnX - transform.position.x) * dir <= 0.25f) return false;
            if (grid.GetLandedHeight(column) < 1) return false;
            // Face of the stack (block visual is columnWidth minus a gap).
            float faceHalf = grid.columnWidth * 0.5f - 0.035f;
            float faceDist = ((columnX - dir * faceHalf)
                              - transform.position.x) * dir;
            if (faceDist < -0.15f || faceDist > climbReach) return false;
            float topSurface = TopSurfaceY(grid, column);
            float feetY = transform.position.y - CapsuleHalfHeight;
            if (feetY >= topSurface - 0.25f) return false; // already on top
            if (transform.position.y > ClimbHangCenterY(topSurface) + 0.1f)
                return false; // above the hang: mantle/jump territory
            return true;
        }

        private void UpdateClimbHint(bool candidate, int column, int dir)
        {
            if (hasClimbed || Blocked) return;
            GridManager grid = GridManager.Instance;
            // Only teach it where jumping cannot clear the stack.
            if (!candidate || grid == null
                || grid.GetLandedHeight(column) < 3)
            {
                climbHintTimer = Mathf.Min(climbHintTimer, 0.35f);
                return;
            }
            climbHintTimer -= Time.deltaTime;
            if (climbHintTimer > 0f) return;
            climbHintTimer = 4f;
            BlockFallEffects.FloatingText(
                new Vector3(grid.GetColumnX(column) - dir * 0.9f,
                            transform.position.y + 1.5f, 0f),
                "UP + TOWARD: CLIMB", new Color(1f, 0.9f, 0.45f), 0.7f);
        }

        private void StartClimb(int column, int dir)
        {
            isClimbing = true;
            isMantling = false;
            climbColumn = column;
            climbDir = dir;
            facing = dir;
            hasClimbed = true;
            isWallSliding = false;
            jumpBufferTimer = 0f;
            coyoteTimer = 0f;
            climbDustTimer = 0f;
            rb.useGravity = false;
            Vector3 vel = rb.linearVelocity;
            vel.x = 0f;
            vel.y = Mathf.Max(vel.y, 0f); // grip kills the fall
            rb.linearVelocity = vel;
            AudioManager.SfxAt(SfxId.PushScrape, transform.position,
                               0.45f, 1.25f);
            BlockFallEffects.LandingDust(
                transform.position + new Vector3(dir * 0.55f, -0.3f, 0f));
            PlayerInputReader.RumbleNow(0.10f, 0.14f, 0.06f);
        }

        private void EndClimb()
        {
            isClimbing = false;
            isMantling = false;
            climbColumn = -1;
            climbDir = 0;
            if (rb != null) rb.useGravity = true;
        }

        /// <summary>Let go of the stack with a small push/fall.</summary>
        private void DetachClimb(float velocityX, float velocityY)
        {
            EndClimb();
            if (rb == null) return;
            Vector3 vel = rb.linearVelocity;
            vel.x = velocityX;
            vel.y = velocityY;
            rb.linearVelocity = vel;
        }

        private void StartMantle()
        {
            isMantling = true;
            mantleTimer = 0f;
            mantleFrom = rb.position;
            rb.linearVelocity = Vector3.zero;
            BlockFallEffects.LandingDust(
                transform.position + new Vector3(climbDir * 0.4f, -0.5f, 0f));
        }

        /// <summary>One physics step gripping the stack side. Gravity
        /// is off; Up/Down (MoveY) drive along the face, status
        /// slow/disrupt scale the climb, and PlayerStatus's landed
        /// elemental proximity ticks keep running the whole way up —
        /// gripping past a Fire/Ice/Radiation/Magnetic (or Heavy Iron)
        /// block midway telegraphs, then bites on its cooldown.</summary>
        private void TickClimb()
        {
            GridManager grid = GridManager.Instance;
            if (grid == null || climbColumn < 0
                || grid.GetLandedHeight(climbColumn) < 1)
            {
                DetachClimb(0f, 0f); // stack gone from under the grip
                return;
            }
            if (isMantling) { TickMantle(grid); return; }
            facing = climbDir;

            // Press away: let go with a push off the face.
            if (horizontalInput * climbDir < -0.5f)
            {
                DetachClimb(-climbDir * 3.2f, 1.2f);
                return;
            }
            // Space/A or J/Y buffered: jump off, like a wall-jump.
            if (jumpBufferTimer > 0f && !Stunned)
            {
                int dir = climbDir;
                EndClimb();
                Vector3 jumpVel = rb.linearVelocity;
                jumpVel.x = -dir * wallJumpAwaySpeed;
                jumpVel.y = JumpVelocity * wallJumpForceScale;
                rb.linearVelocity = jumpVel;
                facing = -dir;
                wallJumpKickDir = -dir;
                wallJumpLockoutTimer = wallJumpLockout;
                doubleJumpUsed = false;
                jumpBufferTimer = 0f;
                if (animator != null) animator.PlayJump();
                AudioManager.SfxAt(SfxId.Jump, transform.position, 0.85f, 1.1f);
                BlockFallEffects.LandingDust(
                    transform.position + new Vector3(dir * 0.55f, -0.4f, 0f));
                PlayerInputReader.RumbleNow(0.12f, 0.20f, 0.07f);
                prevVelocityY = jumpVel.y;
                ClampToPlayfield();
                return;
            }

            float topSurface = TopSurfaceY(grid, climbColumn);
            float hangY = ClimbHangCenterY(topSurface);
            float gripX = grid.GetColumnX(climbColumn)
                          - climbDir * (grid.columnWidth * 0.5f
                                        + climbGripClearance);
            bool pressingToward = horizontalInput * climbDir > 0.35f;

            // At the top hang, holding toward mantles onto the top —
            // whether he climbed into it or hung there and pressed in.
            if (rb.position.y >= hangY - 0.05f && pressingToward
                && input.MoveY > -0.35f)
            {
                StartMantle();
                TickMantle(grid);
                return;
            }

            float axis = Aiming ? 0f : Mathf.Clamp(input.MoveY, -1f, 1f);
            if (Mathf.Abs(axis) <= 0.25f) axis = 0f;
            float speedMult = status != null ? status.SpeedMultiplier : 1f;

            Vector3 vel = rb.linearVelocity;
            vel.x = Mathf.Clamp((gripX - rb.position.x) * 12f, -6f, 6f);
            vel.y = axis * climbSpeed * speedMult;

            if (rb.position.y >= hangY)
            {
                // Top hang: no climbing past it. If the top block was
                // lifted/broken away, settle down to the new hang.
                if (rb.position.y > hangY + 0.03f)
                    vel.y = Mathf.Min(vel.y, -2f);
                else
                    vel.y = Mathf.Min(vel.y, 0f);
            }
            float bottomY = ClimbStandCenterY(
                SupportSurfaceY(gripX), CapsuleHalfHeight);
            if (axis < 0f && rb.position.y <= bottomY + 0.03f)
            {
                // Climbed down to the floor / neighbour stack: stand.
                Vector3 pos = rb.position;
                pos.y = bottomY;
                rb.position = pos;
                DetachClimb(0f, 0f);
                prevVelocityY = 0f;
                ClampToPlayfield();
                return;
            }
            if (rb.position.y < bottomY)
                vel.y = Mathf.Max(vel.y, 2f); // support rose under him

            if (Mathf.Abs(axis) > 0f)
            {
                climbDustTimer -= Time.fixedDeltaTime;
                if (climbDustTimer <= 0f)
                {
                    climbDustTimer = 0.28f;
                    BlockFallEffects.LandingDust(transform.position
                        + new Vector3(climbDir * 0.55f, -0.45f, 0f));
                }
            }

            prevVelocityY = vel.y;
            rb.linearVelocity = vel;
            ClampToPlayfield();
        }

        private void TickMantle(GridManager grid)
        {
            if (grid.GetLandedHeight(climbColumn) < 1)
            {
                DetachClimb(0f, 0f);
                return;
            }
            mantleTimer += Time.fixedDeltaTime;
            float t = Mathf.Clamp01(
                mantleTimer / Mathf.Max(0.05f, mantleDuration));
            float e = t * t * (3f - 2f * t); // smoothstep
            // Target recomputed each step: the top may drop a row if
            // the topmost block is lifted/broken mid-mantle.
            Vector3 target = new Vector3(
                grid.GetColumnX(climbColumn),
                ClimbStandCenterY(TopSurfaceY(grid, climbColumn),
                                  CapsuleHalfHeight),
                0f);
            Vector3 pos = Vector3.Lerp(mantleFrom, target, e);
            pos.y += Mathf.Sin(e * Mathf.PI) * 0.18f; // scramble arc
            rb.MovePosition(pos);
            rb.linearVelocity = Vector3.zero;
            prevVelocityY = 0f;
            if (t >= 1f)
            {
                EndClimb();
                rb.linearVelocity = Vector3.zero;
                doubleJumpUsed = false;
                AudioManager.SfxAt(SfxId.Land, transform.position, 0.5f, 1.1f);
                BlockFallEffects.LandingDust(
                    transform.position + Vector3.down * 0.8f);
            }
            ClampToPlayfield();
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
            ) && !isClimbing; // gripping a face is never "grounded"

            // Stack-top support: blocks are triggers, so physics
            // alone would drop the Sorter through a stack he mantled
            // or jumped onto. Feet within a step of a landed stack
            // top (and not rising) count as grounded on it; the snap
            // itself is applied after jump handling below so a jump
            // press still leaves the top.
            bool onStackTop = false;
            float stackStandY = 0f;
            GridManager grid = GridManager.Instance;
            if (!isClimbing && grid != null
                && rb.linearVelocity.y <= 0.5f)
            {
                int supportColumn = grid.NearestColumn(rb.position.x);
                if (supportColumn >= 0
                    && Mathf.Abs(grid.GetColumnX(supportColumn)
                                 - rb.position.x)
                       <= grid.columnWidth * 0.5f
                    && grid.GetLandedHeight(supportColumn) > 0)
                {
                    float supportY = TopSurfaceY(grid, supportColumn);
                    float feetY = rb.position.y - CapsuleHalfHeight;
                    if (feetY >= supportY - 0.35f
                        && feetY <= supportY + 0.45f)
                    {
                        onStackTop = true;
                        stackStandY = ClimbStandCenterY(
                            supportY, CapsuleHalfHeight);
                        isGrounded = true;
                    }
                }
            }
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
                && !isPounding && !isClimbing)
            {
                float impact01 = Mathf.Clamp01((-prevVelocityY - 2.5f) / 7f);
                // Landing absorb: knees take it, feet plant, brief
                // speed cut instead of bouncing straight back to run.
                landRecoverTimer = 0.10f + 0.14f * impact01;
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

            // Variable gravity (Gemini jump spec): held rise uses
            // RiseGravity so apex = jumpHeight at jumpApexTime;
            // released rise and falling are heavier. Unity's own
            // gravity still applies, so add only the difference.
            // Skipped while dash/pound/climb/wall-slide own velocity.
            if (!isGrounded && dashTimer <= 0f && !isPounding
                && !isClimbing && !isWallSliding)
            {
                float g = RiseGravity;
                if (rb.linearVelocity.y < 0f)
                    g *= fallGravityMultiplier;
                else if (input == null || !input.JumpHeld)
                    g *= jumpReleaseGravityMultiplier;
                float extra = g + Physics.gravity.y; // gravity.y is negative
                if (Mathf.Abs(extra) > 0.01f)
                    rb.AddForce(Vector3.down * extra,
                                ForceMode.Acceleration);
            }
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

            // --- step-up: one box is a step, not a jump/climb ---
            // Grounded, pressing toward a stack whose top is within
            // one block of his feet: lift smoothly onto it.
            if (isGrounded && !isClimbing && dashTimer <= 0f
                && Mathf.Abs(horizontalInput) > 0.35f && grid != null)
            {
                int sdir = horizontalInput > 0f ? 1 : -1;
                int scol = grid.NearestColumn(rb.position.x
                    + sdir * grid.columnWidth * 0.8f);
                if (scol >= 0 && grid.GetLandedHeight(scol) > 0
                    && (grid.GetColumnX(scol) - rb.position.x) * sdir > 0.25f)
                {
                    float topY = TopSurfaceY(grid, scol);
                    float feetY = rb.position.y - CapsuleHalfHeight;
                    float rise = topY - feetY;
                    if (rise > 0.20f && rise <= grid.blockHeight + 0.12f)
                    {
                        Vector3 pos = rb.position;
                        pos.y = Mathf.MoveTowards(pos.y,
                            ClimbStandCenterY(topY, CapsuleHalfHeight),
                            6.5f * Time.fixedDeltaTime);
                        rb.position = pos;
                        vel.y = 0f;
                    }
                }
            }

            // --- stack climb: grip entry, then the climb owns motion ---
            if (!isClimbing && climbIntent && CanClimbNow)
            {
                int column, dir;
                if (TryFindClimbCandidate(out column, out dir))
                    StartClimb(column, dir);
            }
            if (isClimbing)
            {
                wasGrounded = false;
                TickClimb();
                return;
            }

            float speed = isCrouching ? crouchSpeed
                        : isRunning   ? runSpeed
                        : walkSpeed;
            if (Aiming) speed *= 0.35f;               // plant feet to throw
            if (poundRecoverTimer > 0f) speed = 0f;   // stuck in the crater
            if (landRecoverTimer > 0f && isGrounded) speed *= 0.35f; // absorb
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
                    vel.y = JumpVelocity;
                    jumpBufferTimer = 0f;
                    coyoteTimer = 0f;
                    AudioManager.SfxAt(SfxId.Jump, transform.position, 0.8f);
                }
                else if (isWallSliding)
                {
                    vel.x = -wallDirection * wallJumpAwaySpeed;
                    vel.y = JumpVelocity * wallJumpForceScale;
                    facing = -wallDirection;
                    wallJumpKickDir = -wallDirection;
                    wallJumpLockoutTimer = wallJumpLockout;
                    isWallSliding = false;
                    jumpBufferTimer = 0f;
                    // Wall-jump refreshes the double jump: climbing a
                    // tall stack stays possible once unlocked.
                    doubleJumpUsed = false;
                    if (animator != null) animator.PlayJump();
                    AudioManager.SfxAt(SfxId.Jump, transform.position, 0.85f, 1.1f);
                    BlockFallEffects.LandingDust(
                        transform.position
                        + new Vector3(wallDirection * 0.55f, -0.4f, 0f));
                    PlayerInputReader.RumbleNow(0.12f, 0.20f, 0.07f);
                }
            }

            // Stack-top snap (see support check above): stand on the
            // landed top instead of sinking through its trigger.
            if (onStackTop && vel.y <= 0.5f)
            {
                vel.y = 0f;
                Vector3 pos = rb.position;
                pos.y = stackStandY;
                rb.position = pos;
            }

            if (vel.y < -maxFallSpeed) vel.y = -maxFallSpeed;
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
            // Stay inside the playfield (base zones end at +/-7.825;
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
            EndClimb(); // restores gravity
        }
    }
}
