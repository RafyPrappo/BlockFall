using UnityEngine;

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

    [Header("Crouch")]
    public float crouchHeightMultiplier = 0.5f;

    private Rigidbody rb;
    private CapsuleCollider capsule;
    private float originalHeight;
    private Vector3 originalCenter;

    private float horizontalInput;
    private bool jumpQueued;
    private bool isGrounded;
    private bool isCrouching;
    private bool isRunning;
    private PlayerStatus status;

    public bool IsGrounded { get { return isGrounded; } }
    public float HorizontalInput { get { return horizontalInput; } }
    public bool IsCrouching { get { return isCrouching; } }

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        status = GetComponent<PlayerStatus>();
        capsule = GetComponent<CapsuleCollider>();
        originalHeight = capsule.height;
        originalCenter = capsule.center;
    }

    private void Update()
    {
        horizontalInput = Input.GetAxisRaw("Horizontal");

        // Run: Shift on keyboard, X or B on gamepad (Fire2 = B)
        isRunning = Input.GetKey(KeyCode.LeftShift)
                 || Input.GetKey(KeyCode.RightShift)
                 || Input.GetKey(KeyCode.JoystickButton2) // X (Xbox layout)
                 || Input.GetAxis("Fire2") > 0.5f;

        // Crouch: Ctrl / S on keyboard, down on left stick for gamepad
        isCrouching = Input.GetKey(KeyCode.LeftControl)
                   || Input.GetKey(KeyCode.S)
                   || Input.GetAxisRaw("Vertical") < -0.5f;

        // Can't jump while crouched, stunned, paused or game over.
        // Jump: Space on keyboard, A on gamepad.
        bool blocked = GameManager.Instance != null
            && (GameManager.Instance.IsPaused || GameManager.Instance.IsGameOver);
        if (!blocked
            && (Input.GetButtonDown("Jump")
                || Input.GetKeyDown(KeyCode.JoystickButton0)) // A (Xbox layout)
            && !isCrouching
            && (status == null || !status.IsStunned))
            jumpQueued = true;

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

        float speed = isCrouching ? crouchSpeed
                    : isRunning   ? runSpeed
                    : walkSpeed;
        if (status != null) speed *= status.SpeedMultiplier;

        Vector3 vel = rb.linearVelocity;
        vel.x = horizontalInput * speed;

        if (jumpQueued && isGrounded)
            vel.y = jumpForce;

        jumpQueued = false;
        rb.linearVelocity = vel;

        // Stay inside the 16-wide playfield (zones end at +/-7.4).
        Vector3 pos = rb.position;
        pos.x = Mathf.Clamp(pos.x, -7.4f, 7.4f);
        pos.z = 0f;
        rb.position = pos;
    }
}