using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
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
    ///   Jump     Space, W, Up arrow, gamepad A (W/Up also climbs:
    ///            hold Up + toward a stack to grip its side, Up/Down
    ///            climb, toward at the top mantles on; JumpButton
    ///            below is Space/A only, so it can jump OFF a climb
    ///            without W's climb input also reading as a jump)
    ///   Crouch   S, Down arrow, Ctrl, C, D-pad down, left stick down
    ///   Headbutt J, gamepad Y   (a headbutt IS a jump into a box, so
    ///            PlayerController also treats this as a jump press)
    ///   Catch    E, K, right shoulder, right trigger (held = active
    ///            catch: Block lets a held Catch snatch a box mid-hop,
    ///            not only while grounded; held while CARRYING it aims
    ///            a carry-throw instead, release throws)
    ///   Dash     L, Left Alt, left shoulder
    ///   Throw    F, right stick press (hold to aim, release to throw;
    ///            aim height with W/S, Up/Down or left stick Y)
    ///   Pause    Esc, P, gamepad Start
    ///
    /// Co-op split (CoopManager): arrow-key bindings live on their own
    /// actions so they can be suppressed while P2 drives a companion
    /// with the arrows (SuppressArrowKeys), and the whole asset can be
    /// restricted to P1's gamepad + keyboard while P2 uses a second
    /// pad (SetGamepadRestriction) — otherwise the generic &lt;Gamepad&gt;
    /// bindings would let P2's pad drive the Sorter too.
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
        public float MoveY { get; private set; }        // aim height -1..1
        public bool RunHeld { get; private set; }
        public bool CrouchHeld { get; private set; }
        public bool CatchHeld { get; private set; }
        public bool JumpHeld { get; private set; }
        public bool ThrowHeld { get; private set; }
        public bool JumpPressed { get; private set; }   // edge, this frame
        public bool JumpButtonPressed { get; private set; } // Space/A only (no W/Up): jump off a climb
        public bool HeadbuttPressed { get; private set; }
        public bool CatchPressed { get; private set; }
        public bool CatchReleased { get; private set; }
        public bool CrouchPressed { get; private set; }
        public bool DashPressed { get; private set; }
        public bool ThrowPressed { get; private set; }
        public bool ThrowReleased { get; private set; }
        public bool PausePressed { get; private set; }

        /// <summary>While true, arrow keys do not drive P1 (P2 has them
        /// in keyboard co-op). Set/cleared by CoopManager only.</summary>
        public bool SuppressArrowKeys { get; set; }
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
        InputAction moveAction, moveArrowsAction, aimYAction, aimYArrowsAction,
                    runAction, jumpAction, jumpArrowAction,
                    crouchAction, crouchArrowAction, jumpButtonAction,
                    headbuttAction, catchAction, dashAction, throwAction,
                    pauseAction;
        Gamepad restrictedGamepad;   // P1's pad while P2 uses another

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
            PlayerInputReader found = FindAnyObjectByType<PlayerInputReader>();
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
                .With("Negative", "<Gamepad>/dpad/left")
                .With("Positive", "<Gamepad>/dpad/right");
            moveAction.AddBinding("<Gamepad>/leftStick/x");

            // Arrows on separate actions: keyboard co-op hands them to P2.
            moveArrowsAction = map.AddAction("MoveArrows", InputActionType.Value);
            moveArrowsAction.AddCompositeBinding("1DAxis")
                .With("Negative", "<Keyboard>/leftArrow")
                .With("Positive", "<Keyboard>/rightArrow");

            // Aim height for the carry-throw (W/S double as jump/crouch;
            // PlayerController suppresses those while aiming).
            aimYAction = map.AddAction("AimY", InputActionType.Value);
            aimYAction.AddCompositeBinding("1DAxis")
                .With("Negative", "<Keyboard>/s")
                .With("Positive", "<Keyboard>/w");
            aimYAction.AddBinding("<Gamepad>/leftStick/y");

            aimYArrowsAction = map.AddAction("AimYArrows", InputActionType.Value);
            aimYArrowsAction.AddCompositeBinding("1DAxis")
                .With("Negative", "<Keyboard>/downArrow")
                .With("Positive", "<Keyboard>/upArrow");

            runAction = Button(map, "Run",
                "<Keyboard>/leftShift", "<Keyboard>/rightShift",
                "<Gamepad>/buttonWest", "<Gamepad>/buttonEast",
                "<Gamepad>/leftTrigger");

            jumpAction = Button(map, "Jump",
                "<Keyboard>/space", "<Keyboard>/w",
                "<Gamepad>/buttonSouth");
            jumpArrowAction = Button(map, "JumpArrow", "<Keyboard>/upArrow");
            // Space/A without W/Up: while climbing, W/Up is the climb
            // axis, so jump-off needs its own edge.
            jumpButtonAction = Button(map, "JumpButton",
                "<Keyboard>/space", "<Gamepad>/buttonSouth");

            crouchAction = Button(map, "Crouch",
                "<Keyboard>/s",
                "<Keyboard>/leftCtrl", "<Keyboard>/c",
                "<Gamepad>/dpad/down", "<Gamepad>/leftStick/down");
            crouchArrowAction = Button(map, "CrouchArrow",
                "<Keyboard>/downArrow");

            headbuttAction = Button(map, "Headbutt",
                "<Keyboard>/j", "<Gamepad>/buttonNorth");

            catchAction = Button(map, "Catch",
                "<Keyboard>/e", "<Keyboard>/k",
                "<Gamepad>/rightShoulder", "<Gamepad>/rightTrigger");

            dashAction = Button(map, "Dash",
                "<Keyboard>/l", "<Keyboard>/leftAlt",
                "<Gamepad>/leftShoulder");

            throwAction = Button(map, "Throw",
                "<Keyboard>/f", "<Gamepad>/rightStickPress");

            pauseAction = Button(map, "Pause",
                "<Keyboard>/escape", "<Keyboard>/p", "<Gamepad>/start");

            // Track which device family the player is actually using:
            // drives disconnect-pause (and any future prompt icons).
            InputAction[] all = { moveAction, moveArrowsAction, aimYAction,
                                  aimYArrowsAction, runAction, jumpAction,
                                  jumpArrowAction, crouchAction,
                                  crouchArrowAction, jumpButtonAction,
                                  headbuttAction,
                                  catchAction, dashAction, throwAction,
                                  pauseAction };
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

        /// <summary>Co-op: while P2 drives a companion with a second
        /// gamepad, restrict P1's actions to the keyboard + P1's pad so
        /// P2's pad cannot also move the Sorter. Pass null to clear.
        /// Rumble follows the restricted pad.</summary>
        public void SetGamepadRestriction(Gamepad p1Pad)
        {
            restrictedGamepad = p1Pad;
            if (asset == null) return;
            if (p1Pad == null)
            {
                // Null = unrestricted. (An empty array would mean
                // "no devices allowed" and kill all P1 input.)
                asset.devices = null;
                return;
            }
            List<InputDevice> devices = new List<InputDevice>();
            if (Keyboard.current != null) devices.Add(Keyboard.current);
            devices.Add(p1Pad);
            asset.devices = new ReadOnlyArray<InputDevice>(devices.ToArray());
        }

        void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (!(device is Gamepad)) return;
            if (change != InputDeviceChange.Disconnected
                && change != InputDeviceChange.Removed) return;
            if (restrictedGamepad != null && device != restrictedGamepad)
                return; // P2's pad went away: CoopManager handles drop-out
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
            if (!SuppressArrowKeys && moveArrowsAction != null)
                raw += moveArrowsAction.ReadValue<float>();
            MoveX = ApplyDeadzone(Mathf.Clamp(raw, -1f, 1f));
            float rawY = aimYAction != null ? aimYAction.ReadValue<float>() : 0f;
            if (!SuppressArrowKeys && aimYArrowsAction != null)
                rawY += aimYArrowsAction.ReadValue<float>();
            MoveY = ApplyDeadzone(Mathf.Clamp(rawY, -1f, 1f));
            RunHeld = runAction != null && runAction.IsPressed();
            CrouchHeld = (crouchAction != null && crouchAction.IsPressed())
                || (!SuppressArrowKeys && crouchArrowAction != null
                    && crouchArrowAction.IsPressed());
            CatchHeld = catchAction != null && catchAction.IsPressed();
            JumpHeld = (jumpAction != null && jumpAction.IsPressed())
                || (!SuppressArrowKeys && jumpArrowAction != null
                    && jumpArrowAction.IsPressed());
            ThrowHeld = throwAction != null && throwAction.IsPressed();
            JumpPressed = (jumpAction != null && jumpAction.WasPressedThisFrame())
                || (!SuppressArrowKeys && jumpArrowAction != null
                    && jumpArrowAction.WasPressedThisFrame());
            JumpButtonPressed = jumpButtonAction != null && jumpButtonAction.WasPressedThisFrame();
            HeadbuttPressed = headbuttAction != null && headbuttAction.WasPressedThisFrame();
            CatchPressed = catchAction != null && catchAction.WasPressedThisFrame();
            CatchReleased = catchAction != null && catchAction.WasReleasedThisFrame();
            CrouchPressed = (crouchAction != null && crouchAction.WasPressedThisFrame())
                || (!SuppressArrowKeys && crouchArrowAction != null
                    && crouchArrowAction.WasPressedThisFrame());
            DashPressed = dashAction != null && dashAction.WasPressedThisFrame();
            ThrowPressed = throwAction != null && throwAction.WasPressedThisFrame();
            ThrowReleased = throwAction != null && throwAction.WasReleasedThisFrame();
            PausePressed = pauseAction != null && pauseAction.WasPressedThisFrame();
#else
            // Legacy fallback (Active Input Handling = Old): the exact
            // pre-migration mapping, plus J/E for headbutt/catch and
            // L/F for dash/throw. Arrow suppression reads A/D + W/S
            // directly because the Horizontal/Vertical axes mix arrows in.
            if (SuppressArrowKeys)
            {
                MoveX = (global::UnityEngine.Input.GetKey(KeyCode.D) ? 1f : 0f)
                      - (global::UnityEngine.Input.GetKey(KeyCode.A) ? 1f : 0f);
                MoveY = (global::UnityEngine.Input.GetKey(KeyCode.W) ? 1f : 0f)
                      - (global::UnityEngine.Input.GetKey(KeyCode.S) ? 1f : 0f);
            }
            else
            {
                MoveX = global::UnityEngine.Input.GetAxisRaw("Horizontal");
                MoveY = global::UnityEngine.Input.GetAxisRaw("Vertical");
            }
            RunHeld = global::UnityEngine.Input.GetKey(KeyCode.LeftShift)
                   || global::UnityEngine.Input.GetKey(KeyCode.RightShift)
                   || global::UnityEngine.Input.GetKey(KeyCode.JoystickButton2)
                   || global::UnityEngine.Input.GetAxis("Fire2") > 0.5f;
            CrouchHeld = global::UnityEngine.Input.GetKey(KeyCode.LeftControl)
                      || global::UnityEngine.Input.GetKey(KeyCode.S)
                      || global::UnityEngine.Input.GetKey(KeyCode.C)
                      || (!SuppressArrowKeys
                          && global::UnityEngine.Input.GetKey(KeyCode.DownArrow));
            CatchHeld = global::UnityEngine.Input.GetKey(KeyCode.E)
                     || global::UnityEngine.Input.GetKey(KeyCode.K)
                     || global::UnityEngine.Input.GetKey(KeyCode.JoystickButton5);
            JumpHeld = global::UnityEngine.Input.GetKey(KeyCode.Space)
                    || global::UnityEngine.Input.GetKey(KeyCode.W)
                    || global::UnityEngine.Input.GetKey(KeyCode.JoystickButton0);
            ThrowHeld = global::UnityEngine.Input.GetKey(KeyCode.F)
                     || global::UnityEngine.Input.GetKey(KeyCode.JoystickButton9);
            JumpPressed = global::UnityEngine.Input.GetKeyDown(KeyCode.Space)
                       || global::UnityEngine.Input.GetKeyDown(KeyCode.W)
                       || (!SuppressArrowKeys
                           && global::UnityEngine.Input.GetKeyDown(KeyCode.UpArrow))
                       || global::UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton0);
            JumpButtonPressed = global::UnityEngine.Input.GetKeyDown(KeyCode.Space)
                       || global::UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton0);
            HeadbuttPressed = global::UnityEngine.Input.GetKeyDown(KeyCode.J)
                           || global::UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton3);
            CatchPressed = global::UnityEngine.Input.GetKeyDown(KeyCode.E)
                        || global::UnityEngine.Input.GetKeyDown(KeyCode.K)
                        || global::UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton5);
            CatchReleased = global::UnityEngine.Input.GetKeyUp(KeyCode.E)
                         || global::UnityEngine.Input.GetKeyUp(KeyCode.K)
                         || global::UnityEngine.Input.GetKeyUp(KeyCode.JoystickButton5);
            CrouchPressed = global::UnityEngine.Input.GetKeyDown(KeyCode.S)
                         || global::UnityEngine.Input.GetKeyDown(KeyCode.C)
                         || global::UnityEngine.Input.GetKeyDown(KeyCode.LeftControl)
                         || (!SuppressArrowKeys
                             && global::UnityEngine.Input.GetKeyDown(KeyCode.DownArrow));
            DashPressed = global::UnityEngine.Input.GetKeyDown(KeyCode.L)
                       || global::UnityEngine.Input.GetKeyDown(KeyCode.LeftAlt)
                       || global::UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton4);
            ThrowPressed = global::UnityEngine.Input.GetKeyDown(KeyCode.F)
                        || global::UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton9);
            ThrowReleased = global::UnityEngine.Input.GetKeyUp(KeyCode.F)
                         || global::UnityEngine.Input.GetKeyUp(KeyCode.JoystickButton9);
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
            Gamepad pad = restrictedGamepad != null
                ? restrictedGamepad : Gamepad.current;
            if (pad != null) pad.SetMotorSpeeds(rumbleLow, rumbleHigh);
#endif
        }

        public void StopRumble()
        {
            if (!rumbling) return;
            rumbling = false;
            rumbleLow = rumbleHigh = 0f;
            rumbleUntil = 0f;
#if ENABLE_INPUT_SYSTEM
            Gamepad pad = restrictedGamepad != null
                ? restrictedGamepad : Gamepad.current;
            if (pad != null) pad.ResetHaptics();
#endif
        }

        // Static convenience for gameplay call sites.
        public static void RumbleNow(float low, float high, float seconds)
        {
            if (Instance != null) Instance.Rumble(low, high, seconds);
        }
    }
}
