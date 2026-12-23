using System.Collections.Generic;
using BlockFall.Audio;
using BlockFall.Boxes;
using BlockFall.Companions;
using BlockFall.Effects;
using BlockFall.Equipment;
using BlockFall.Feel;
using BlockFall.Input;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif
using UnityEngine;

namespace BlockFall.Gameplay
{
    /// <summary>
    /// Local co-op: P2 drops in and directly drives Rusty or Bolts.
    /// Single-player is unchanged while P2 is absent — this only listens
    /// for a join input and shows the HUD join prompt.
    ///
    /// JOIN (any time, no menu):
    ///   Keyboard   press Numpad 0 or Right Ctrl
    ///   Gamepad    press any button on a SECOND gamepad (P1 keeps the
    ///              first pad + keyboard; PlayerInputReader is restricted
    ///              to those so P2's pad cannot also drive the Sorter)
    /// P2 starts on the companion nearer to P1.
    ///
    /// P2 CONTROLS:
    ///   Move/aim   Arrows (Left/Right move, Up/Down aim height)
    ///              or left stick / D-pad
    ///   Catch/throw Right Ctrl or Numpad 0, or gamepad X (buttonWest):
    ///              HOLD with empty hands to catch falling boxes
    ///              overhead; while carrying, HOLD to aim (trajectory
    ///              shown), RELEASE to throw it as a friendly projectile
    ///   Deliver    Numpad 1 or gamepad B (buttonEast): hand the carried
    ///              box in while standing on either delivery pad
    ///   Hop        Up arrow (not carrying) or gamepad A (buttonSouth)
    ///   Swap bot   Numpad 2 or gamepad Y (buttonNorth): take the other
    ///              companion; the one left behind walks back to its pad
    ///   Drop out   hold Backspace / Numpad . or gamepad Back/Start
    ///              for 0.8s (or unplug P2's pad): AI resumes, the
    ///              companion walks home and idles at its pad
    ///
    /// While P2 drives a companion it moves on the z=0 play plane,
    /// catches any box type (even Heavy Iron, at 1 HP; hazards bite
    /// Rusty for 1 HP, Bolts is built for them), and can deliver to
    /// either pad or throw across to the other companion. An offline
    /// companion cannot move or catch until it reboots; swap or wait.
    /// P1/P2 markers float over the Sorter and the driven companion
    /// while co-op is active.
    ///
    /// Created by editor setup (BF_CoopManager) or auto-created by
    /// GameHUD via Ensure(), so co-op works without re-running setup.
    /// </summary>
    public class CoopManager : MonoBehaviour
    {
        public static CoopManager Instance { get; private set; }

        [Header("P2 companion")]
        public float moveSpeed = 6.2f;
        public float catchHalfWidth = 0.85f;
        public float throwSpeed = 11.5f;
        public float dropOutHoldSeconds = 0.8f;

        public bool P2Joined { get { return controlled != null; } }
        public CompanionBase ControlledCompanion { get { return controlled; } }
        /// <summary>Join prompt / P2 status line for GameHUD.</summary>
        public string HudText { get { return hudText; } }

        enum P2Device { None, Keyboard, Gamepad }

        class CarriedState
        {
            public BoxType? type;
            public GameObject visual;
        }

        struct P2Frame
        {
            public float moveX, moveY;
            public bool catchHeld, catchPressed, catchReleased;
            public bool deliverPressed, swapPressed, hopPressed, dropHeld;
        }

        P2Device device = P2Device.None;
#if ENABLE_INPUT_SYSTEM
        Gamepad p2Pad;
#endif
        CompanionBase rusty, bolts, controlled;
        Transform player;
        Transform leftZone, rightZone;
        readonly List<CompanionBase> returning = new List<CompanionBase>();
        readonly Dictionary<CompanionSide, CarriedState> carried =
            new Dictionary<CompanionSide, CarriedState>();

        float facing = 1f;
        float bobPhase;
        float hopT = -1f;
        bool aiming;
        float aimAngle = 45f;
        float aimFacing = 1f;
        TrajectoryPreview trajectory;
        float catchScanTimer;
        float dropHoldTimer;
        float findTimer;
        float hudTimer;
        float hintTimer;
        bool suppressCatchUntilRelease;
        string hudText = "";

        GameObject p1Marker, p2Marker;

        public static CoopManager Ensure()
        {
            if (Instance != null) return Instance;
            CoopManager found = FindAnyObjectByType<CoopManager>();
            if (found != null) return found;
            GameObject go = new GameObject("BF_CoopManager");
            return go.AddComponent<CoopManager>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            carried[CompanionSide.Left] = new CarriedState();
            carried[CompanionSide.Right] = new CarriedState();
        }

        void OnDestroy()
        {
            ClearP1Restrictions();
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            FindSceneObjects();
            UpdateHudText();

            GameManager gm = GameManager.Instance;
            if (gm != null && (gm.IsPaused || gm.IsGameOver))
            {
                UpdateMarkers();
                return;
            }

            float dt = Time.deltaTime;
            hintTimer = Mathf.Max(0f, hintTimer - dt);

            if (!P2Joined)
            {
                TryJoin();
            }
            else
            {
                P2Frame frame = SampleP2();
                if (suppressCatchUntilRelease)
                {
                    // The join press itself must not start a catch/aim.
                    frame.catchPressed = false;
                    frame.catchHeld = false;
                    if (!RawCatchHeld()) suppressCatchUntilRelease = false;
                }
                UpdateControlled(frame, dt);

                if (frame.dropHeld) dropHoldTimer += dt;
                else dropHoldTimer = 0f;
                if (dropHoldTimer >= dropOutHoldSeconds) DropOut();
                else if (device == P2Device.Gamepad && P2PadGone()) DropOut();
            }

            UpdateReturning(dt);
            UpdateMarkers();
        }

        // ---------- scene lookup ----------

        void FindSceneObjects()
        {
            if (rusty != null && bolts != null && player != null) return;
            findTimer -= Time.deltaTime;
            if (findTimer > 0f) return;
            findTimer = 0.5f;

            if (rusty == null || bolts == null)
            {
                CompanionBase[] all =
                    FindObjectsByType<CompanionBase>();
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i].Side == CompanionSide.Left) rusty = all[i];
                    else bolts = all[i];
                }
            }
            if (player == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) player = p.transform;
            }
            if (leftZone == null)
            {
                GameObject z = GameObject.Find("LeftZone");
                if (z != null) leftZone = z.transform;
            }
            if (rightZone == null)
            {
                GameObject z = GameObject.Find("RightZone");
                if (z != null) rightZone = z.transform;
            }
        }

        // ---------- join / drop out / swap ----------

        void TryJoin()
        {
            if (rusty == null && bolts == null) return; // nothing to drive

            // Keyboard split: Numpad 0 / Right Ctrl.
            if (KeyboardJoinPressed())
            {
                Join(P2Device.Keyboard);
                return;
            }

#if ENABLE_INPUT_SYSTEM
            // Second gamepad: any button on a pad that is not P1's.
            if (Gamepad.all.Count >= 2)
            {
                for (int i = 0; i < Gamepad.all.Count; i++)
                {
                    Gamepad pad = Gamepad.all[i];
                    if (pad != null && AnyButtonPressed(pad))
                    {
                        p2Pad = pad;
                        Gamepad p1Pad = null;
                        for (int j = 0; j < Gamepad.all.Count; j++)
                            if (Gamepad.all[j] != pad)
                            { p1Pad = Gamepad.all[j]; break; }
                        PlayerInputReader reader = PlayerInputReader.Instance;
                        if (reader != null) reader.SetGamepadRestriction(p1Pad);
                        Join(P2Device.Gamepad);
                        return;
                    }
                }
            }
#endif
        }

        void Join(P2Device joinedDevice)
        {
            device = joinedDevice;
            suppressCatchUntilRelease = true;
            dropHoldTimer = 0f;

            // Start on the companion nearer to P1.
            CompanionBase pick = rusty;
            if (rusty != null && bolts != null && player != null)
            {
                float dl = Mathf.Abs(rusty.transform.position.x - player.position.x);
                float dr = Mathf.Abs(bolts.transform.position.x - player.position.x);
                pick = dl <= dr ? rusty : bolts;
            }
            else if (pick == null) pick = bolts;

            if (device == P2Device.Keyboard)
            {
                PlayerInputReader reader = PlayerInputReader.Instance;
                if (reader != null) reader.SuppressArrowKeys = true;
            }
            TakeControl(pick);
            BlockFallEffects.FloatingText(
                pick.transform.position + Vector3.up * 2.6f,
                "P2 JOINED - " + pick.DisplayName + "!",
                new Color(0.55f, 0.95f, 1f), 1.1f);
            AudioManager.SfxAt(SfxId.CompanionHappy,
                               pick.transform.position, 0.8f, 1.2f);
            hudTimer = 0f;
        }

        void DropOut()
        {
            if (controlled != null)
            {
                BlockFallEffects.FloatingText(
                    controlled.transform.position + Vector3.up * 2.6f,
                    "P2 LEFT", new Color(0.55f, 0.95f, 1f), 1f);
                ReleaseControl(controlled);
                controlled = null;
            }
            device = P2Device.None;
#if ENABLE_INPUT_SYSTEM
            p2Pad = null;
#endif
            aiming = false;
            if (trajectory != null) trajectory.Hide();
            ClearP1Restrictions();
            hudTimer = 0f;
        }

        void ClearP1Restrictions()
        {
            PlayerInputReader reader = PlayerInputReader.Instance;
            if (reader == null) return;
            reader.SuppressArrowKeys = false;
#if ENABLE_INPUT_SYSTEM
            reader.SetGamepadRestriction(null);
#endif
        }

        void TakeControl(CompanionBase companion)
        {
            returning.Remove(companion);
            controlled = companion;
            companion.SetPlayerControlled(true);
            facing = companion.Side == CompanionSide.Left ? 1f : -1f;
            hopT = -1f;
            aiming = false;
        }

        void ReleaseControl(CompanionBase companion)
        {
            companion.SetPlayerControlled(false);
            companion.NotifyControlledMove(0f);
            if (!returning.Contains(companion)) returning.Add(companion);
        }

        void SwapCompanion()
        {
            CompanionBase other = controlled == rusty ? bolts : rusty;
            if (other == null || other == controlled) return;
            ReleaseControl(controlled);
            TakeControl(other);
            if (trajectory != null) trajectory.Hide();
            BlockFallEffects.FloatingText(
                other.transform.position + Vector3.up * 2.6f,
                "P2 - " + other.DisplayName + "!",
                new Color(0.55f, 0.95f, 1f), 1f);
            AudioManager.SfxAt(SfxId.CompanionHappy,
                               other.transform.position, 0.6f, 1.15f);
            hudTimer = 0f;
        }

        // ---------- P2 driving ----------

        void UpdateControlled(P2Frame frame, float dt)
        {
            if (controlled == null) return;
            if (frame.swapPressed) { SwapCompanion(); return; }

            bool online = controlled.IsOnline;
            float moveX = online ? frame.moveX : 0f;
            if (Mathf.Abs(moveX) > 0.2f) facing = Mathf.Sign(moveX);
            controlled.NotifyControlledMove(moveX);

            if (online && frame.hopPressed && !IsCarrying(controlled)
                && hopT < 0f)
            {
                hopT = 0f;
                AudioManager.SfxAt(SfxId.Jump,
                                   controlled.transform.position, 0.45f, 1.25f);
            }
            if (hopT >= 0f)
            {
                hopT += dt / 0.42f;
                if (hopT >= 1f) hopT = -1f;
            }

            // Move along the floor on the play plane (z -> 0 so catches
            // line up with the falling boxes).
            Vector3 pos = controlled.transform.position;
            float clampX = PlayfieldWidthConfig.PlayerClampX;
            pos.x = Mathf.Clamp(pos.x + moveX * moveSpeed * dt, -clampX, clampX);
            pos.z = Mathf.MoveTowards(pos.z, 0f, dt * 3f);
            bobPhase += dt * (4f + Mathf.Abs(moveX) * 7f);
            float bob = Mathf.Abs(Mathf.Sin(bobPhase))
                      * 0.07f * Mathf.Clamp01(Mathf.Abs(moveX));
            float hop = hopT >= 0f ? Mathf.Sin(hopT * Mathf.PI) * 0.55f : 0f;
            pos.y = controlled.HomePosition.y + bob + hop;
            controlled.transform.position = pos;
            float lean = -moveX * 9f;
            float yaw = facing * 18f;
            controlled.transform.rotation = Quaternion.Slerp(
                controlled.transform.rotation,
                Quaternion.Euler(0f, yaw, lean), dt * 10f);

            if (!online)
            {
                aiming = false;
                if (trajectory != null) trajectory.Hide();
                return;
            }

            if (IsCarrying(controlled))
                UpdateThrow(frame, dt);
            else if (frame.catchHeld)
                TryCatchOverhead(dt);

            if (frame.deliverPressed && IsCarrying(controlled) && !aiming)
                TryDeliver();
        }

        bool IsCarrying(CompanionBase companion)
        {
            return carried[companion.Side].type.HasValue;
        }

        void TryCatchOverhead(float dt)
        {
            catchScanTimer -= dt;
            if (catchScanTimer > 0f) return;
            catchScanTimer = 0.05f;

            Vector3 centre = controlled.transform.position;
            Block[] blocks = FindObjectsByType<Block>();
            for (int i = 0; i < blocks.Length; i++)
            {
                Block block = blocks[i];
                if (block == null || block.isLanded) continue;
                if (block.GetComponent<ThrownBox>() != null) continue;
                Vector3 bp = block.transform.position;
                if (Mathf.Abs(bp.x - centre.x) > catchHalfWidth) continue;
                float dy = bp.y - centre.y;
                if (dy < 1.25f || dy > 2.7f) continue;

                BoxType type = block.boxType;
                // Same grid removal Block does for a Sorter catch.
                if (GridManager.Instance != null && block.column >= 0)
                    GridManager.Instance.RemoveBlockAndCollapse(block);
                Destroy(block.gameObject);
                SetCarried(controlled, type);
                ComboTracker combo = ComboTracker.Ensure();
                combo.CountCatch();
                combo.RegisterAction(centre + Vector3.up * 1.6f);
                AudioManager.SfxAt(SfxId.CatchPop, centre, 0.9f, 0.9f);
                BlockFallEffects.PickupSparkle(centre + Vector3.up * 1.6f);
                BlockFallEffects.FloatingText(centre + Vector3.up * 2.3f,
                    "CAUGHT!", new Color(0.55f, 0.95f, 1f), 0.9f);

                // Robots are sturdier than the Sorter: Heavy Iron can be
                // caught, and hazards only bite Rusty (Bolts recycles).
                BoxTypeData data = BoxTypes.Get(type);
                if (type == BoxType.HeavyIron
                    || (data.isHazard
                        && controlled.Side == CompanionSide.Left))
                    controlled.TakeDamage(1, bp);
                hudTimer = 0f;
                return;
            }
        }

        void UpdateThrow(P2Frame frame, float dt)
        {
            if (!aiming)
            {
                if (frame.catchPressed)
                {
                    aiming = true;
                    aimFacing = facing;
                    aimAngle = 45f;
                    if (trajectory == null)
                        trajectory = ThrownBox.MakeTrajectory(
                            "BF_P2ThrowTrajectory",
                            new Color(0.55f, 0.95f, 1f, 0.9f));
                }
                return;
            }

            if (Mathf.Abs(frame.moveX) > 0.35f)
                aimFacing = Mathf.Sign(frame.moveX);
            aimAngle = Mathf.Clamp(aimAngle + frame.moveY * 65f * dt,
                                   12f, 78f);
            Vector3 origin = ThrowOrigin();
            Vector3 velocity = ThrownBox.AimVelocity(aimFacing, aimAngle,
                                                     throwSpeed);
            if (trajectory != null)
                ThrownBox.DrawTrajectory(trajectory, origin, velocity);

            if (frame.catchReleased || !frame.catchHeld)
            {
                BoxType type = carried[controlled.Side].type.Value;
                aiming = false;
                if (trajectory != null) trajectory.Hide();
                SetCarried(controlled, null);
                // Origin-side exclusion: the other companion (or this
                // one, after a second) receives it as a delivery.
                ThrownBox.Spawn(type, origin, velocity, true,
                                controlled.Side);
                CompanionAnimator anim =
                    controlled.GetComponent<CompanionAnimator>();
                if (anim != null) anim.PlayExcited();
                AudioManager.SfxAt(SfxId.NearMiss, origin, 0.5f, 0.85f);
                hudTimer = 0f;
            }
        }

        Vector3 ThrowOrigin()
        {
            return controlled.transform.position
                 + new Vector3(aimFacing * 0.55f, 2.0f, 0f);
        }

        void TryDeliver()
        {
            Vector3 pos = controlled.transform.position;
            bool atLeft = leftZone != null
                && Mathf.Abs(pos.x - leftZone.position.x) < 1.15f;
            bool atRight = rightZone != null
                && Mathf.Abs(pos.x - rightZone.position.x) < 1.15f;
            if (!atLeft && !atRight)
            {
                if (hintTimer <= 0f)
                {
                    hintTimer = 1.2f;
                    BlockFallEffects.FloatingText(pos + Vector3.up * 2.4f,
                        "DELIVER ON A PAD!", new Color(1f, 0.8f, 0.4f),
                        0.85f);
                }
                return;
            }
            CompanionSide side = atLeft ? CompanionSide.Left
                                        : CompanionSide.Right;
            Vector3 zonePos = (atLeft ? leftZone : rightZone).position
                            + Vector3.up * 1.2f;
            BoxType type = carried[controlled.Side].type.Value;
            SetCarried(controlled, null);
            PlayerInteractor.AwardDelivery(side, type, zonePos);
            hudTimer = 0f;
        }

        void SetCarried(CompanionBase companion, BoxType? type)
        {
            CarriedState state = carried[companion.Side];
            state.type = type;
            if (state.visual != null) Destroy(state.visual);
            state.visual = null;
            if (type.HasValue)
            {
                state.visual = BoxVisualBuilder.Build(
                    type.Value, companion.transform, 0.74f);
                state.visual.name = "BF_P2CarriedBox";
                state.visual.transform.localPosition =
                    new Vector3(0f, 2.0f, 0f);
            }
        }

        // ---------- AI resume: walk home ----------

        void UpdateReturning(float dt)
        {
            for (int i = returning.Count - 1; i >= 0; i--)
            {
                CompanionBase companion = returning[i];
                if (companion == null || companion == controlled)
                {
                    returning.RemoveAt(i);
                    continue;
                }
                Vector3 pos = companion.transform.position;
                Vector3 home = companion.HomePosition;
                Vector3 flat = new Vector3(home.x - pos.x, 0f, home.z - pos.z);
                float dist = flat.magnitude;
                if (dist < 0.05f)
                {
                    companion.transform.position = home;
                    companion.transform.rotation = companion.HomeRotation;
                    returning.RemoveAt(i);
                    continue;
                }
                Vector3 step = flat.normalized
                             * Mathf.Min(dist, 4.5f * dt);
                pos += step;
                pos.y = home.y + Mathf.Abs(Mathf.Sin(Time.time * 9f)) * 0.05f;
                companion.transform.position = pos;
                companion.transform.rotation = Quaternion.Slerp(
                    companion.transform.rotation, companion.HomeRotation,
                    dt * 6f);
            }
        }

        // ---------- markers + HUD ----------

        void UpdateMarkers()
        {
            bool show = P2Joined;
            if (show && p1Marker == null)
            {
                p1Marker = MakeMarker("P1", new Color(1f, 0.62f, 0.16f));
                p2Marker = MakeMarker("P2", new Color(0.55f, 0.95f, 1f));
            }
            if (p1Marker != null) p1Marker.SetActive(show && player != null);
            if (p2Marker != null) p2Marker.SetActive(show);
            if (!show) return;
            float bob = Mathf.Sin(Time.time * 4f) * 0.06f;
            if (player != null && p1Marker != null)
                p1Marker.transform.position =
                    player.position + new Vector3(0f, 2.55f + bob, -0.3f);
            if (controlled != null && p2Marker != null)
                p2Marker.transform.position =
                    controlled.transform.position
                    + new Vector3(0f, 2.75f - bob, -0.3f);
        }

        static GameObject MakeMarker(string text, Color color)
        {
            GameObject go = new GameObject("BF_Marker_" + text);
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.fontSize = 64;
            tm.characterSize = 0.075f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = color;
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            if (font != null)
            {
                tm.font = font;
                MeshRenderer mr = go.GetComponent<MeshRenderer>();
                if (mr != null) mr.sharedMaterial = font.material;
            }
            return go;
        }

        void UpdateHudText()
        {
            hudTimer -= Time.deltaTime;
            if (hudTimer > 0f) return;
            hudTimer = 0.25f;
            if (rusty == null && bolts == null) { hudText = ""; return; }
            if (!P2Joined)
            {
                hudText = "P2 JOIN: NUMPAD 0 / R-CTRL OR 2ND PAD BUTTON";
                return;
            }
            string text = "P2 - " + controlled.DisplayName
                        + "  HP " + controlled.Health + "/"
                        + controlled.MaxHealth;
            if (!controlled.IsOnline) text += "  OFFLINE";
            else if (IsCarrying(controlled))
                text += "  CARRYING "
                      + BoxTypes.Get(carried[controlled.Side].type.Value)
                                .displayName.ToUpper();
            hudText = text;
        }

        // ---------- P2 input sampling ----------

        bool KeyboardJoinPressed()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            return kb != null
                && (kb.numpad0Key.wasPressedThisFrame
                    || kb.rightCtrlKey.wasPressedThisFrame);
#else
            return UnityEngine.Input.GetKeyDown(KeyCode.Keypad0)
                || UnityEngine.Input.GetKeyDown(KeyCode.RightControl);
#endif
        }

        bool RawCatchHeld()
        {
            if (device == P2Device.Keyboard)
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard kb = Keyboard.current;
                return kb != null && (kb.rightCtrlKey.isPressed
                                      || kb.numpad0Key.isPressed);
#else
                return UnityEngine.Input.GetKey(KeyCode.RightControl)
                    || UnityEngine.Input.GetKey(KeyCode.Keypad0);
#endif
            }
#if ENABLE_INPUT_SYSTEM
            return p2Pad != null && p2Pad.buttonWest.isPressed;
#else
            return false;
#endif
        }

        bool P2PadGone()
        {
#if ENABLE_INPUT_SYSTEM
            if (p2Pad == null) return true;
            for (int i = 0; i < Gamepad.all.Count; i++)
                if (Gamepad.all[i] == p2Pad) return false;
            return true;
#else
            return false;
#endif
        }

#if ENABLE_INPUT_SYSTEM
        static bool AnyButtonPressed(Gamepad pad)
        {
            ButtonControl[] buttons =
            {
                pad.buttonSouth, pad.buttonEast, pad.buttonWest,
                pad.buttonNorth, pad.leftShoulder, pad.rightShoulder,
                pad.leftTrigger, pad.rightTrigger, pad.startButton,
                pad.selectButton, pad.dpad.up, pad.dpad.down,
                pad.dpad.left, pad.dpad.right, pad.leftStickButton,
                pad.rightStickButton,
            };
            for (int i = 0; i < buttons.Length; i++)
                if (buttons[i] != null && buttons[i].wasPressedThisFrame)
                    return true;
            return false;
        }
#endif

        P2Frame SampleP2()
        {
            P2Frame frame = new P2Frame();
            if (device == P2Device.Keyboard)
            {
#if ENABLE_INPUT_SYSTEM
                Keyboard kb = Keyboard.current;
                if (kb == null) return frame;
                frame.moveX = (kb.rightArrowKey.isPressed ? 1f : 0f)
                            - (kb.leftArrowKey.isPressed ? 1f : 0f);
                frame.moveY = (kb.upArrowKey.isPressed ? 1f : 0f)
                            - (kb.downArrowKey.isPressed ? 1f : 0f);
                frame.catchHeld = kb.rightCtrlKey.isPressed
                               || kb.numpad0Key.isPressed;
                frame.catchPressed = kb.rightCtrlKey.wasPressedThisFrame
                                  || kb.numpad0Key.wasPressedThisFrame;
                frame.catchReleased = kb.rightCtrlKey.wasReleasedThisFrame
                                   || kb.numpad0Key.wasReleasedThisFrame;
                frame.deliverPressed = kb.numpad1Key.wasPressedThisFrame;
                frame.swapPressed = kb.numpad2Key.wasPressedThisFrame;
                frame.hopPressed = kb.upArrowKey.wasPressedThisFrame;
                frame.dropHeld = kb.backspaceKey.isPressed
                              || kb.numpadPeriodKey.isPressed;
#else
                frame.moveX = (UnityEngine.Input.GetKey(KeyCode.RightArrow) ? 1f : 0f)
                            - (UnityEngine.Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f);
                frame.moveY = (UnityEngine.Input.GetKey(KeyCode.UpArrow) ? 1f : 0f)
                            - (UnityEngine.Input.GetKey(KeyCode.DownArrow) ? 1f : 0f);
                frame.catchHeld = UnityEngine.Input.GetKey(KeyCode.RightControl)
                               || UnityEngine.Input.GetKey(KeyCode.Keypad0);
                frame.catchPressed = UnityEngine.Input.GetKeyDown(KeyCode.RightControl)
                                  || UnityEngine.Input.GetKeyDown(KeyCode.Keypad0);
                frame.catchReleased = UnityEngine.Input.GetKeyUp(KeyCode.RightControl)
                                   || UnityEngine.Input.GetKeyUp(KeyCode.Keypad0);
                frame.deliverPressed = UnityEngine.Input.GetKeyDown(KeyCode.Keypad1);
                frame.swapPressed = UnityEngine.Input.GetKeyDown(KeyCode.Keypad2);
                frame.hopPressed = UnityEngine.Input.GetKeyDown(KeyCode.UpArrow);
                frame.dropHeld = UnityEngine.Input.GetKey(KeyCode.Backspace)
                              || UnityEngine.Input.GetKey(KeyCode.KeypadPeriod);
#endif
            }
            else if (device == P2Device.Gamepad)
            {
#if ENABLE_INPUT_SYSTEM
                if (p2Pad == null) return frame;
                Vector2 stick = p2Pad.leftStick.ReadValue();
                frame.moveX = stick.x
                    + (p2Pad.dpad.right.isPressed ? 1f : 0f)
                    - (p2Pad.dpad.left.isPressed ? 1f : 0f);
                frame.moveY = stick.y
                    + (p2Pad.dpad.up.isPressed ? 1f : 0f)
                    - (p2Pad.dpad.down.isPressed ? 1f : 0f);
                if (Mathf.Abs(frame.moveX) < 0.18f) frame.moveX = 0f;
                if (Mathf.Abs(frame.moveY) < 0.18f) frame.moveY = 0f;
                frame.moveX = Mathf.Clamp(frame.moveX, -1f, 1f);
                frame.moveY = Mathf.Clamp(frame.moveY, -1f, 1f);
                frame.catchHeld = p2Pad.buttonWest.isPressed;
                frame.catchPressed = p2Pad.buttonWest.wasPressedThisFrame;
                frame.catchReleased = p2Pad.buttonWest.wasReleasedThisFrame;
                frame.deliverPressed = p2Pad.buttonEast.wasPressedThisFrame;
                frame.swapPressed = p2Pad.buttonNorth.wasPressedThisFrame;
                frame.hopPressed = p2Pad.buttonSouth.wasPressedThisFrame;
                frame.dropHeld = p2Pad.selectButton.isPressed
                              || p2Pad.startButton.isPressed;
#endif
            }
            return frame;
        }
    }
}
