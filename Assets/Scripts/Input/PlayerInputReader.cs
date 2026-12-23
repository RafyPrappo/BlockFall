using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using BlockFall.Effects;
using BlockFall.Gameplay;
using BlockFall.UI;

namespace BlockFall.Input
{
    /// <summary>
    /// Single source of gameplay input, migrated to the Input System
    /// package (1.20, already in Packages/manifest.json). The
    /// InputActionAsset is built in code below — no .inputactions file to
    /// keep in sync, and bindings are reviewable in one place:
    ///
    ///   Move     A/D, Left/Right arrows, left stick X, D-pad L/R
    ///   Run      Shift, gamepad X or B, left trigger   (X/B = old mapping)
    ///   Jump     Space, W, Up arrow, gamepad A
    ///   Crouch   S, Down arrow, Ctrl, C, D-pad down, left stick down
    ///   Headbutt J, gamepad Y   (a headbutt IS a jump into a box, so
    ///            PlayerController also treats this as a jump press)
    ///   Catch    E, K, right shoulder, right trigger (held = active
    ///            catch: Block lets a held Catch snatch a box mid-hop,
    ///            not only while grounded)
    ///   Pause    Esc, P, gamepad Start
    ///
    /// Runs at execution order -100 so its per-frame edge flags
    /// (JumpPressed etc.) are set before PlayerController/GameManager
    /// read them in their own Update.
    ///
    /// Legacy fallback: if the project is switched to
    /// Active Input Handling = Old (ENABLE_INPUT_SYSTEM undefined), this
    /// file compiles against UnityEngine.Input with the pre-migration
    /// mapping instead, and rumble/disconnect-pause become no-ops.
    /// Current project setting is Both (activeInputHandler: 2), so the
    /// Input System path is live and legacy is not read at all — no
    /// double edges. Note MainMenuUI (Cancel) and SorterDebugTester
    /// still read legacy Input directly; they are why Both must stay
    /// until those two are migrated.
    ///
    /// Rumble respects BlockFallSettings.Vibration. If the gamepad the
    /// player was actually using disconnects mid-run, the game pauses
    /// (resume is manual — reconnecting never unpauses by itself).
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class PlayerInputReader : MonoBehaviour
    {
        public static PlayerInputReader Instance { get; private set; }

        [Header("Analog")]
        [Range(0f, 0.5f)] public float stickDeadzone = 0.15f;

        // ---- state read by gameplay (updated every Update) ----
        public float MoveX { get; private set; }        // -1..1, deadzoned
        public bool RunHeld { get; private set; }
        public bool CrouchHeld { get; private set; }
        public bool CatchHeld { get; private set; }
        public bool JumpPressed { get; private set; }   // edge, this frame
        public bool HeadbuttPressed { get; private set; }
        public bool CatchPressed { get; private set; }
        public bool PausePressed { get; private set; }
        public bool LastDeviceWasGamepad { get; private set; }
        public bool GamepadConnected
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                return Gamepad.current != null;
#else
                return false;
#endif
            }
        }

#if ENABLE_INPUT_SYSTEM
        InputActionAsset asset;
        InputAction moveAction, runAction, jumpAction, crouchAction,
                    headbuttAction, catchAction, pauseAction;

        /// <summary>Exposed for a future rebinding screen.</summary>
        public InputActionAsset Actions { get { return asset; } }
#endif

        float rumbleUntil;      // unscaled time
        float rumbleLow, rumbleHigh;
        bool rumbling;

        // ---------- lifecycle ----------

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
#if ENABLE_INPUT_SYSTEM
            BuildActions();
            UnityEngine.InputSystem.InputSystem.onDeviceChange += OnDeviceChange;
#endif
        }

        void OnEnable()
        {
#if ENABLE_INPUT_SYSTEM
            if (asset != null) asset.Enable();
#endif
        }

        void OnDisable()
        {
#if ENABLE_INPUT_SYSTEM
            if (asset != null) asset.Disable();
#endif
            StopRumble();
        }

        void OnDestroy()
        {
            StopRumble();
            if (Instance == this) Instance = null;
#if ENABLE_INPUT_SYSTEM
            UnityEngine.InputSystem.InputSystem.onDeviceChange -= OnDeviceChange;
            if (asset != null) Destroy(asset);
#endif
        }

        /// <summary>Find the scene reader (setup puts it on the Player)
        /// or create a standalone one so pause/input never dead-end.</summary>
        public static PlayerInputReader Ensure()
        {
            if (Instance != null) return Instance;
            PlayerInputReader found = FindFirstObjectByType<PlayerInputReader>();
            if (found != null) return found;
            GameObject go = new GameObject("BF_InputReader");
            return go.AddComponent<PlayerInputReader>();
        }

        // ---------- action construction (Input System path) ----------

#if ENABLE_INPUT_SYSTEM
        void BuildActions()
        {
            asset = ScriptableObject.CreateInstance<InputActionAsset>();
            asset.name = "BF_GameplayActions";
            InputActionMap map = asset.AddActionMap("Gameplay");

            moveAction = map.AddAction("Move", InputActionType.Value);
            moveAction.AddCompositeBinding("1DAxis")
                .With("Negative", "<Keyboard>/a")
                .With("Positive", "<Keyboard>/d");
            moveAction.AddCompositeBinding("1DAxis")
                .With("Negative", "<Keyboard>/leftArrow")
                .With("Positive", "<Keyboard>/rightArrow");
            moveAction.AddCompositeBinding("1DAxis")
                .With("Negative", "<Gamepad>/dpad/left")
                .With("Positive", "<Gamepad>/dpad/right");
            moveAction.AddBinding("<Gamepad>/leftStick/x");

            runAction = Button(map, "Run",
                "<Keyboard>/leftShift", "<Keyboard>/rightShift",
                "<Gamepad>/buttonWest", "<Gamepad>/buttonEast",
                "<Gamepad>/leftTrigger");

            jumpAction = Button(map, "Jump",
                "<Keyboard>/space", "<Keyboard>/w", "<Keyboard>/upArrow",
                "<Gamepad>/buttonSouth");

            crouchAction = Button(map, "Crouch",
                "<Keyboard>/s", "<Keyboard>/downArrow",
                "<Keyboard>/leftCtrl", "<Keyboard>/c",
                "<Gamepad>/dpad/down", "<Gamepad>/leftStick/down");

            headbuttAction = Button(map, "Headbutt",
                "<Keyboard>/j", "<Gamepad>/buttonNorth");

            catchAction = Button(map, "Catch",
                "<Keyboard>/e", "<Keyboard>/k",
                "<Gamepad>/rightShoulder", "<Gamepad>/rightTrigger");

            pauseAction = Button(map, "Pause",
                "<Keyboard>/escape", "<Keyboard>/p", "<Gamepad>/start");

            // Track which device family the player is actually using:
            // drives disconnect-pause (and any future prompt icons).
            InputAction[] all = { moveAction, runAction, jumpAction, crouchAction,
                                  headbuttAction, catchAction, pauseAction };
            foreach (InputAction action in all)
                action.performed += ctx =>
                {
                    if (ctx.control != null && ctx.control.device is Gamepad)
                        LastDeviceWasGamepad = true;
                    else if (ctx.control != null && ctx.control.device is Keyboard)
                        LastDeviceWasGamepad = false;
                };
        }

        static InputAction Button(InputActionMap map, string name,
                                  params string[] bindings)
        {
            InputAction action = map.AddAction(name, InputActionType.Button);
            foreach (string binding in bindings) action.AddBinding(binding);
            return action;
        }

        void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (!(device is Gamepad)) return;
            if (change != InputDeviceChange.Disconnected
                && change != InputDeviceChange.Removed) return;
            StopRumble();
            if (!LastDeviceWasGamepad) return; // keyboard player: don't interrupt
            GameManager gm = GameManager.Instance;
            if (gm != null && !gm.IsPaused && !gm.IsGameOver)
            {
                gm.SetPaused(true);
                BlockFallEffects.FloatingText(
                    new Vector3(0f, 6.2f, 0f), "CONTROLLER DISCONNECTED",
                    new Color(1f, 0.8f, 0.4f), 1.1f);
            }
        }
#endif

        // ---------- per-frame state ----------

        void Update()
        {
#if ENABLE_INPUT_SYSTEM
            float raw = moveAction != null ? moveAction.ReadValue<float>() : 0f;
            MoveX = ApplyDeadzone(raw);
            RunHeld = runAction != null && runAction.IsPressed();
            CrouchHeld = crouchAction != null && crouchAction.IsPressed();
            CatchHeld = catchAction != null && catchAction.IsPressed();
            JumpPressed = jumpAction != null && jumpAction.WasPressedThisFrame();
            HeadbuttPressed = headbuttAction != null && headbuttAction.WasPressedThisFrame();
            CatchPressed = catchAction != null && catchAction.WasPressedThisFrame();
            PausePressed = pauseAction != null && pauseAction.WasPressedThisFrame();
#else
            // Legacy fallback (Active Input Handling = Old): the exact
            // pre-migration mapping, plus J/E for headbutt/catch.
            MoveX = global::UnityEngine.Input.GetAxisRaw("Horizontal");
            RunHeld = global::UnityEngine.Input.GetKey(KeyCode.LeftShift)
                   || global::UnityEngine.Input.GetKey(KeyCode.RightShift)
                   || global::UnityEngine.Input.GetKey(KeyCode.JoystickButton2)
                   || global::UnityEngine.Input.GetAxis("Fire2") > 0.5f;
            CrouchHeld = global::UnityEngine.Input.GetKey(KeyCode.LeftControl)
                      || global::UnityEngine.Input.GetKey(KeyCode.S)
                      || global::UnityEngine.Input.GetAxisRaw("Vertical") < -0.5f;
            CatchHeld = global::UnityEngine.Input.GetKey(KeyCode.E)
                     || global::UnityEngine.Input.GetKey(KeyCode.K)
                     || global::UnityEngine.Input.GetKey(KeyCode.JoystickButton5);
            JumpPressed = global::UnityEngine.Input.GetButtonDown("Jump")
                       || global::UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton0);
            HeadbuttPressed = global::UnityEngine.Input.GetKeyDown(KeyCode.J)
                           || global::UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton3);
            CatchPressed = global::UnityEngine.Input.GetKeyDown(KeyCode.E)
                        || global::UnityEngine.Input.GetKeyDown(KeyCode.K);
            PausePressed = global::UnityEngine.Input.GetKeyDown(KeyCode.Escape)
                        || global::UnityEngine.Input.GetKeyDown(KeyCode.P)
                        || global::UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton7);
#endif
            UpdateRumble();
        }

        float ApplyDeadzone(float raw)
        {
            float mag = Mathf.Abs(raw);
            if (mag < stickDeadzone) return 0f;
            return Mathf.Sign(raw)
                 * Mathf.Clamp01((mag - stickDeadzone) / (1f - stickDeadzone));
        }

        // ---------- rumble ----------

        /// <summary>
        /// Rumble for a duration (unscaled seconds, so it still lands
        /// during hit-stop). Stronger/longer requests win over weaker
        /// ones already running. No-op without a gamepad, with Vibration
        /// off in settings, or on the legacy fallback path.
        /// </summary>
        public void Rumble(float lowFrequency, float highFrequency, float seconds)
        {
            if (!BlockFallSettings.Vibration) return;
            float until = Time.unscaledTime + Mathf.Max(0f, seconds);
            if (rumbling && until <= rumbleUntil
                && lowFrequency <= rumbleLow && highFrequency <= rumbleHigh)
                return;
            rumbleLow = Mathf.Clamp01(lowFrequency);
            rumbleHigh = Mathf.Clamp01(highFrequency);
            rumbleUntil = Mathf.Max(rumbleUntil, until);
            rumbling = true;
            ApplyRumble();
        }

        void UpdateRumble()
        {
            if (rumbling && Time.unscaledTime >= rumbleUntil) StopRumble();
        }

        void ApplyRumble()
        {
#if ENABLE_INPUT_SYSTEM
            if (Gamepad.current != null)
                Gamepad.current.SetMotorSpeeds(rumbleLow, rumbleHigh);
#endif
        }

        public void StopRumble()
        {
            if (!rumbling) return;
            rumbling = false;
            rumbleLow = rumbleHigh = 0f;
            rumbleUntil = 0f;
#if ENABLE_INPUT_SYSTEM
            if (Gamepad.current != null) Gamepad.current.ResetHaptics();
#endif
        }

        // Static convenience for gameplay call sites.
        public static void RumbleNow(float low, float high, float seconds)
        {
            if (Instance != null) Instance.Rumble(low, high, seconds);
        }
    }
}
