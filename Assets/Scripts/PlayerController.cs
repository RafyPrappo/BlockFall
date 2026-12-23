using BlockFall.Audio;
using BlockFall.Feel;
using BlockFall.Gameplay;
using BlockFall.Input;
using UnityEngine;

namespace BlockFall.Character
{

    [RequireComponent(typeof(Rigidbody))]
    public class PlayerController : MonoBehaviour
    {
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
        private PlayerStatus status;
        private PlayerInputReader input;
        private float coyoteTimer;
        private float jumpBufferTimer;
        private bool wasGrounded = true;
        private float prevVelocityY;

        public bool IsGrounded { get { return isGrounded; } }
        public float HorizontalInput { get { return horizontalInput; } }
        public bool IsCrouching { get { return isCrouching; } }
        public bool IsRunning { get { return isRunning; } }
        public PlayerInputReader InputReader { get { return input; } }

        private void Awake()
        {
            rb = GetComponent<Rigidbody>();
            status = GetComponent<PlayerStatus>();
            // Input System reader: setup puts it on the Player; auto-add so
            // movement works even if setup was never run.
            input = GetComponent<PlayerInputReader>();
            if (input == null) input = PlayerInputReader.Instance;
            if (input == null) input = gameObject.AddComponent<PlayerInputReader>();
            capsule = GetComponent<CapsuleCollider>();
            originalHeight = capsule.height;
            originalCenter = capsule.center;
        }

        private void Update()
        {
            if (input == null) input = PlayerInputReader.Ensure();
            horizontalInput = input.MoveX;
            isRunning = input.RunHeld;
            isCrouching = input.CrouchHeld;

            // Coyote time: refreshed while grounded and not rising (the
            // ground ray still hits for a few frames after a jump starts,
            // and that must not grant a double jump).
            if (isGrounded && rb.linearVelocity.y <= 0.5f)
                coyoteTimer = coyoteTime;
            else
                coyoteTimer = Mathf.Max(0f, coyoteTimer - Time.deltaTime);

            // Jump buffer: remember a press briefly so pressing just before
            // landing still jumps. Headbutt is the same physical verb (jump
            // into a box), so it buffers a jump too. Can't jump while
            // crouched, stunned, paused or game over.
            bool blocked = GameManager.Instance != null
                && (GameManager.Instance.IsPaused || GameManager.Instance.IsGameOver);
            if (!blocked && (input.JumpPressed || input.HeadbuttPressed)
                && !isCrouching
                && (status == null || !status.IsStunned))
                jumpBufferTimer = jumpBufferTime;
            else
                jumpBufferTimer = Mathf.Max(0f, jumpBufferTimer - Time.deltaTime);

            UpdateCrouchCollider();
        }

        private void UpdateCrouchCollider()
        {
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

        private void FixedUpdate()
        {
            isGrounded = Physics.Raycast(
                transform.position,
                Vector3.down,
                groundCheckDistance
            );

            // Landing feel: thud + (for hard falls) shake/rumble, scaled
            // by impact speed. prevVelocityY is last step's fall speed.
            if (isGrounded && !wasGrounded && prevVelocityY < -2.5f)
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

            float speed = isCrouching ? crouchSpeed
                        : isRunning   ? runSpeed
                        : walkSpeed;
            if (status != null) speed *= status.SpeedMultiplier;

            Vector3 vel = rb.linearVelocity;
            vel.x = horizontalInput * speed;

            bool canJump = isGrounded || coyoteTimer > 0f;
            if (jumpBufferTimer > 0f && canJump && !isCrouching
                && (status == null || !status.IsStunned))
            {
                vel.y = jumpForce;
                jumpBufferTimer = 0f;
                coyoteTimer = 0f;
                AudioManager.SfxAt(SfxId.Jump, transform.position, 0.8f);
            }

            prevVelocityY = vel.y;
            rb.linearVelocity = vel;

            // Stay inside the 16-wide playfield (zones end at +/-7.4).
            Vector3 pos = rb.position;
            pos.x = Mathf.Clamp(pos.x, -7.4f, 7.4f);
            pos.z = 0f;
            rb.position = pos;
        }
    }
}
