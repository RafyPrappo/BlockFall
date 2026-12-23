using System;
using System.Reflection;
using BlockFall.Audio;
using BlockFall.Character;
using BlockFall.Companions;
using BlockFall.Effects;
using BlockFall.Feel;
using BlockFall.Gameplay;
using BlockFall.Input;
using BlockFall.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace BlockFall.Equipment
{
    /// <summary>
    /// Runtime wiring for equipped gear. Self-spawning (no scene setup):
    /// bootstrapped after the first scene load, survives scene changes,
    /// finds the Player by tag and re-attaches its guards/lamp per run.
    ///
    /// Controls (checked against PlayerInputReader: Move A/D, Run
    /// Shift/X/B, Jump Space/A, Headbutt J/Y, Catch E/RB, Pause Esc/Start;
    /// movement stream adds Dash L/LB):
    ///   EMP Grenade        Q        / gamepad D-pad Up
    ///   Companion Repair   G        / gamepad D-pad Left
    /// (Pad North/West are Headbutt/Run, so the D-pad carries consumables.)
    ///
    /// Sector-stream hooks are read by reflection so this branch compiles
    /// standalone: a static SectorEffects type with bool IceFloor /
    /// ConveyorFloor / Blackout / MagneticPull members, if present after
    /// the merge, drives cleat/conveyor damping and headlamp brightness.
    /// Without it, cleats still damp slide when no input is held and the
    /// headlamp burns at its low always-on level.
    /// </summary>
    [DefaultExecutionOrder(100)] // after PlayerController's FixedUpdate
    public class EquipmentEffects : MonoBehaviour
    {
        public static EquipmentEffects Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            Ensure();
            // Remove-then-add: exactly one subscription even with
            // domain reload disabled in Enter Play Mode options.
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (Instance != null) Instance.HandleSceneLoaded();
            PlayfieldWidthConfig.ApplyCameraFraming();
        }

        public static EquipmentEffects Ensure()
        {
            if (Instance != null) return Instance;
            EquipmentEffects found = FindFirstObjectByType<EquipmentEffects>();
            if (found != null) return found;
            GameObject go = new GameObject("BF_EquipmentEffects");
            return go.AddComponent<EquipmentEffects>();
        }

        // Player cache (rebuilt whenever the Player object changes).
        GameObject player;
        Rigidbody playerRb;
        PlayerController controller;
        PlayerInteractor interactor;
        PlayerStatus status;
        float baseZoneHalfWidth = 1.15f;
        GameObject shieldGuardGo;
        GameObject magnetGuardGo;
        GameObject headlampGo;
        Component headlampLight;      // Light2D via reflection (Renderer2D)
        bool headlampIs2D;
        MemberInfo catchRadiusMember; // PlayerInteractor field/prop, if any
        float catchRadiusBase;

        int shieldCharges;
        public int ShieldCharges { get { return shieldCharges; } }

        float pollTimer;
        string lastHatId = "";
        bool sectorIceFloor, sectorConveyorFloor, sectorBlackout;

        // HUD overlay.
        GameObject hudRoot;
        Text empText, repairText, shieldText;
        Image flashImage;
        float flashAlpha;
        string lastHudKey = "";

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            EquipmentState.EnsureLoaded();
            EquipmentState.Changed += SyncEquipment;
            BuildHud();
        }

        void OnDestroy()
        {
            EquipmentState.Changed -= SyncEquipment;
            if (Instance == this) Instance = null;
        }

        void HandleSceneLoaded()
        {
            // Force a player re-find and a fresh shield refill next poll.
            player = null;
            pollTimer = 0f;
            EquipmentState.ApplyDerivedPrefs();
        }

        // ---------- per-frame ----------

        void Update()
        {
            pollTimer -= Time.deltaTime;
            if (pollTimer <= 0f)
            {
                pollTimer = 0.2f;
                PollSectorFlags();
                EnsurePlayer();
                SyncEquipment();
                RefreshHud();
            }
            PollConsumableInput();
            if (flashAlpha > 0f)
            {
                flashAlpha = Mathf.Max(0f, flashAlpha - Time.unscaledDeltaTime * 2.2f);
                if (flashImage != null)
                    flashImage.color = new Color(0.75f, 0.95f, 1f, flashAlpha * 0.55f);
            }
        }

        void FixedUpdate()
        {
            // Ice Cleats / Magnet-Proof Boots: kill residual slide/drag
            // when the player is not steering. PlayerController writes
            // velocity from input each step, so sector ice/conveyor code
            // must be adding drift on top; damping after it (execution
            // order 100) is what restores grip. Coordinator hook: sector
            // friction/drag code should ALSO read
            // EquipmentState.IceCleatsEquipped / ConveyorResist and skip
            // applying drift at all for a cleaner feel.
            if (playerRb == null || controller == null || !controller.IsGrounded) return;
            if (Mathf.Abs(controller.HorizontalInput) > 0.1f) return;
            bool resist = (EquipmentState.IceCleatsEquipped && sectorIceFloor)
                       || (EquipmentState.MagnetProofBootsEquipped && sectorConveyorFloor)
                       || (EquipmentState.IceCleatsEquipped && !SectorBridgePresent);
            if (!resist) return;
            Vector3 vel = playerRb.linearVelocity;
            vel.x *= 0.55f;
            playerRb.linearVelocity = vel;
        }

        // ---------- player attach ----------

        void EnsurePlayer()
        {
            GameObject found = GameObject.FindGameObjectWithTag("Player");
            if (found == player) return;
            player = found;
            playerRb = null; controller = null; interactor = null; status = null;
            shieldGuardGo = null; magnetGuardGo = null; headlampGo = null;
            headlampLight = null; catchRadiusMember = null;
            if (player == null) { RefreshHud(); return; }

            playerRb = player.GetComponent<Rigidbody>();
            controller = player.GetComponent<PlayerController>();
            interactor = player.GetComponent<PlayerInteractor>();
            status = player.GetComponent<PlayerStatus>();
            if (interactor != null) baseZoneHalfWidth = interactor.zoneHalfWidth;
            ResolveCatchRadiusMember();

            shieldCharges = EquipmentState.ShieldChargesMax;
            lastHatId = EquipmentState.EquippedId(EquipmentSlot.Hat);
            AttachGuardsAndLamp();
            SyncEquipment();
            RefreshHud();
        }

        void AttachGuardsAndLamp()
        {
            // Shield plate above the hat (capsule top ~y+1.0, hat ~+1.05).
            shieldGuardGo = new GameObject("BF_HatShieldGuard");
            shieldGuardGo.transform.SetParent(player.transform, false);
            shieldGuardGo.transform.localPosition = new Vector3(0f, 1.28f, 0f);
            BoxCollider shieldCol = shieldGuardGo.AddComponent<BoxCollider>();
            shieldCol.isTrigger = true;
            shieldCol.size = new Vector3(1.15f, 0.5f, 1f);
            shieldGuardGo.AddComponent<HardHatShieldGuard>().Init(player.transform);

            // Magnet catch field: hat width plus the bonus on each side.
            magnetGuardGo = new GameObject("BF_MagnetCatchGuard");
            magnetGuardGo.transform.SetParent(player.transform, false);
            magnetGuardGo.transform.localPosition = new Vector3(0f, 1.2f, 0f);
            BoxCollider magnetCol = magnetGuardGo.AddComponent<BoxCollider>();
            magnetCol.isTrigger = true;
            magnetCol.size = new Vector3(
                1.15f + EquipmentState.CatchRadiusBonusValue * 2f, 0.65f, 1f);
            magnetGuardGo.AddComponent<MagnetCatchGuard>().Init(player.transform);

            // Headlamp: emissive bulb + Light2D (project is Renderer2D,
            // so a 3D Light would not light the sprites). Light2D lives
            // in the URP assembly, which this asmdef does not reference,
            // hence reflection; the bulb alone is the fallback.
            headlampGo = new GameObject("BF_EquipHeadlamp");
            headlampGo.transform.SetParent(player.transform, false);
            headlampGo.transform.localPosition = new Vector3(0f, 1.22f, -0.38f);
            GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bulb.name = "Bulb";
            bulb.transform.SetParent(headlampGo.transform, false);
            bulb.transform.localScale = Vector3.one * 0.17f;
            Collider bulbCol = bulb.GetComponent<Collider>();
            if (bulbCol != null) Destroy(bulbCol);
            Renderer bulbRenderer = bulb.GetComponent<Renderer>();
            if (bulbRenderer != null)
                bulbRenderer.sharedMaterial = BlockFallMaterials.MakeEmissive(
                    new Color(1f, 0.92f, 0.55f), new Color(1f, 0.85f, 0.4f), 1.6f);
            headlampLight = TryAddLight2D(headlampGo);
            headlampIs2D = headlampLight != null;
        }

        static Component TryAddLight2D(GameObject host)
        {
            try
            {
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type t = asm.GetType("UnityEngine.Rendering.Universal.Light2D");
                    if (t == null) continue;
                    Component light = host.AddComponent(t);
                    SetMember(light, "lightType", "Point");
                    SetMember(light, "color", new Color(1f, 0.92f, 0.72f));
                    SetMember(light, "pointLightInnerRadius", 1.1f);
                    SetMember(light, "falloffIntensity", 0.55f);
                    return light;
                }
            }
            catch (Exception) { /* bulb-only fallback */ }
            return null;
        }

        static void SetMember(object target, string name, object value)
        {
            try
            {
                Type t = target.GetType();
                PropertyInfo prop = t.GetProperty(name);
                if (prop != null && prop.CanWrite)
                {
                    object v = value;
                    if (prop.PropertyType.IsEnum && value is string)
                        v = Enum.Parse(prop.PropertyType, (string)value);
                    prop.SetValue(target, v, null);
                    return;
                }
                FieldInfo field = t.GetField(name);
                if (field != null)
                {
                    object v = value;
                    if (field.FieldType.IsEnum && value is string)
                        v = Enum.Parse(field.FieldType, (string)value);
                    field.SetValue(target, v);
                }
            }
            catch (Exception) { /* best-effort visual */ }
        }

        // ---------- equipment sync ----------

        void SyncEquipment()
        {
            // Shield refill when the hard hat is newly equipped.
            string hatId = EquipmentState.EquippedId(EquipmentSlot.Hat);
            if (hatId != lastHatId)
            {
                lastHatId = hatId;
                if (EquipmentState.HardHatEquipped)
                    shieldCharges = EquipmentState.ShieldChargesMax;
            }

            if (status != null)
            {
                status.burnImmune = EquipmentState.BurnImmune;
                status.radiationImmune = EquipmentState.RadiationImmune;
                status.iceSlowImmune = EquipmentState.IceSlowImmune;
                status.disruptImmune = EquipmentState.MagnetDisruptImmune;
                // Equipping a counter mid-effect cleanses that effect.
                if (status.burnImmune && status.IsBurning) status.ClearBurn();
                if (status.radiationImmune && status.IsSlowed && !status.SlowFromIce)
                    status.ClearSlow();
                if (status.iceSlowImmune && status.SlowFromIce) status.ClearSlow();
                if (status.disruptImmune && status.IsDisrupted) status.ClearDisrupt();
            }

            if (shieldGuardGo != null)
                shieldGuardGo.SetActive(EquipmentState.HardHatEquipped && shieldCharges > 0);
            if (magnetGuardGo != null)
                magnetGuardGo.SetActive(EquipmentState.MagnetGlovesEquipped);
            if (headlampGo != null)
            {
                headlampGo.SetActive(EquipmentState.HeadlampEquipped);
                if (headlampIs2D && headlampLight != null)
                {
                    // Bright in a blackout, a low glow otherwise.
                    SetMember(headlampLight, "intensity", sectorBlackout ? 1.7f : 0.4f);
                    SetMember(headlampLight, "pointLightOuterRadius",
                        sectorBlackout ? 6.5f : 3.5f);
                }
            }

            // Gear Magnet standalone wiring: slightly wider delivery
            // zones (the bonus radius); coordinator pickup attraction
            // should read bf_gear_magnet_bonus / GearMagnetBonus.
            if (interactor != null)
                interactor.zoneHalfWidth = baseZoneHalfWidth
                    + (EquipmentState.GearMagnetEquipped ? 0.3f : 0f);
            ApplyCatchRadiusMember();
            RefreshHud();
        }

        public bool TrySpendShieldCharge()
        {
            if (shieldCharges <= 0 || !EquipmentState.HardHatEquipped) return false;
            shieldCharges--;
            if (shieldGuardGo != null && shieldCharges <= 0)
                shieldGuardGo.SetActive(false);
            RefreshHud();
            return true;
        }

        void ResolveCatchRadiusMember()
        {
            catchRadiusMember = null;
            if (interactor == null) return;
            try
            {
                Type t = interactor.GetType();
                foreach (FieldInfo f in t.GetFields(
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                {
                    if (f.FieldType == typeof(float) && IsCatchRadiusName(f.Name))
                    { catchRadiusMember = f; catchRadiusBase = (float)f.GetValue(interactor); return; }
                }
                foreach (PropertyInfo p in t.GetProperties(
                    BindingFlags.Public | BindingFlags.Instance))
                {
                    if (p.PropertyType == typeof(float) && p.CanRead && p.CanWrite
                        && IsCatchRadiusName(p.Name))
                    { catchRadiusMember = p; catchRadiusBase = (float)p.GetValue(interactor, null); return; }
                }
            }
            catch (Exception) { catchRadiusMember = null; }
        }

        static bool IsCatchRadiusName(string name)
        {
            string n = name.ToLowerInvariant();
            return n.Contains("catch")
                && (n.Contains("radius") || n.Contains("range") || n.Contains("width"));
        }

        void ApplyCatchRadiusMember()
        {
            if (catchRadiusMember == null || interactor == null) return;
            float value = catchRadiusBase + EquipmentState.CatchRadiusBonus;
            try
            {
                FieldInfo f = catchRadiusMember as FieldInfo;
                if (f != null) f.SetValue(interactor, value);
                PropertyInfo p = catchRadiusMember as PropertyInfo;
                if (p != null) p.SetValue(interactor, value, null);
            }
            catch (Exception) { catchRadiusMember = null; }
        }

        // ---------- sector flags (reflection bridge) ----------

        static bool sectorBridgeResolved;
        static MemberInfo sectorIceMember, sectorConveyorMember, sectorBlackoutMember;
        static bool SectorBridgePresent
        {
            get { ResolveSectorBridge(); return sectorIceMember != null
                        || sectorConveyorMember != null || sectorBlackoutMember != null; }
        }

        static void ResolveSectorBridge()
        {
            if (sectorBridgeResolved) return;
            sectorBridgeResolved = true;
            try
            {
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type[] types;
                    try { types = asm.GetTypes(); }
                    catch (Exception) { continue; }
                    foreach (Type t in types)
                    {
                        if (t.Name != "SectorEffects") continue;
                        sectorIceMember = StaticBoolMember(t, "IceFloor");
                        sectorConveyorMember = StaticBoolMember(t, "ConveyorFloor");
                        sectorBlackoutMember = StaticBoolMember(t, "Blackout");
                        return;
                    }
                }
            }
            catch (Exception) { /* standalone: no sector flags */ }
        }

        static MemberInfo StaticBoolMember(Type t, string name)
        {
            PropertyInfo p = t.GetProperty(name,
                BindingFlags.Public | BindingFlags.Static);
            if (p != null && p.PropertyType == typeof(bool)) return p;
            FieldInfo f = t.GetField(name, BindingFlags.Public | BindingFlags.Static);
            if (f != null && f.FieldType == typeof(bool)) return f;
            return null;
        }

        static bool ReadStaticBool(MemberInfo member)
        {
            if (member == null) return false;
            try
            {
                PropertyInfo p = member as PropertyInfo;
                if (p != null) return (bool)p.GetValue(null, null);
                FieldInfo f = member as FieldInfo;
                if (f != null) return (bool)f.GetValue(null);
            }
            catch (Exception) { /* treat as off */ }
            return false;
        }

        void PollSectorFlags()
        {
            ResolveSectorBridge();
            sectorIceFloor = ReadStaticBool(sectorIceMember);
            sectorConveyorFloor = ReadStaticBool(sectorConveyorMember);
            sectorBlackout = ReadStaticBool(sectorBlackoutMember);
        }

        // ---------- consumables ----------

        void PollConsumableInput()
        {
            if (player == null) return;
            if (EquipmentShopUI.Instance != null && EquipmentShopUI.Instance.IsOpen) return;
            GameManager gm = GameManager.Instance;
            if (gm != null && (gm.IsPaused || gm.IsGameOver)) return;
            if (Time.timeScale <= 0f) return;

            bool emp = false, repair = false;
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                emp = kb.qKey.wasPressedThisFrame;
                repair = kb.gKey.wasPressedThisFrame;
            }
            Gamepad pad = Gamepad.current;
            if (pad != null)
            {
                emp = emp || pad.dpad.up.wasPressedThisFrame;
                repair = repair || pad.dpad.left.wasPressedThisFrame;
            }
#else
            emp = UnityEngine.Input.GetKeyDown(KeyCode.Q);
            repair = UnityEngine.Input.GetKeyDown(KeyCode.G);
#endif
            if (emp) UseEmp();
            else if (repair) UseRepairKit();
        }

        /// <summary>EMP Grenade: clear every falling box. Not consumed
        /// when there is nothing to clear or none are carried.</summary>
        public bool UseEmp()
        {
            if (EquipmentState.Count(EquipmentCatalog.EmpGrenadeId) <= 0)
            { Denied("NO EMP GRENADES"); return false; }

            Block[] blocks = FindObjectsByType<Block>(FindObjectsSortMode.None);
            int cleared = 0;
            foreach (Block block in blocks)
            {
                if (block == null || block.isLanded) continue;
                Collider col = block.GetComponent<Collider>();
                if (col != null && col.enabled)
                {
                    // In the grid: BreakBlock unregisters + collapses.
                    block.BreakBlock(false);
                    cleared++;
                }
                else
                {
                    // Launched (already out of the grid): destroy directly,
                    // BreakBlock would collapse the column a second time.
                    BlockFallEffects.HeadbuttBurst(block.transform.position);
                    Destroy(block.gameObject);
                    cleared++;
                }
            }
            if (cleared == 0) { Denied("NO FALLING BOXES"); return false; }

            EquipmentState.Consume(EquipmentCatalog.EmpGrenadeId);
            flashAlpha = 1f;
            CameraShake.AddTrauma(0.45f);
            HitStop.Freeze(0.05f, 0.10f);
            AudioManager.Sfx(SfxId.BlockBreak, 1f, 0.55f);
            AudioManager.Sfx(SfxId.DeliverGears, 0.8f, 1.5f);
            PlayerInputReader.RumbleNow(0.6f, 0.4f, 0.2f);
            if (player != null)
                BlockFallEffects.FloatingText(player.transform.position + Vector3.up * 2.1f,
                    "EMP!", new Color(0.45f, 0.95f, 1f), 1.15f);
            RefreshHud();
            return true;
        }

        /// <summary>Repair Kit: instantly reboot offline companions.
        /// Not consumed when both are already online.</summary>
        public bool UseRepairKit()
        {
            if (EquipmentState.Count(EquipmentCatalog.RepairKitId) <= 0)
            { Denied("NO REPAIR KITS"); return false; }

            CompanionBase[] companions =
                FindObjectsByType<CompanionBase>(FindObjectsSortMode.None);
            int rebooted = 0;
            foreach (CompanionBase companion in companions)
            {
                if (companion == null || companion.IsOnline) continue;
                companion.Reboot();
                rebooted++;
            }
            if (rebooted == 0) { Denied("COMPANIONS ONLINE"); return false; }

            EquipmentState.Consume(EquipmentCatalog.RepairKitId);
            AudioManager.Sfx(SfxId.CompanionHappy, 0.9f, 1.1f);
            PlayerInputReader.RumbleNow(0.3f, 0.3f, 0.15f);
            if (player != null)
                BlockFallEffects.FloatingText(player.transform.position + Vector3.up * 2.1f,
                    "REPAIRED!", new Color(0.45f, 1f, 0.55f), 1.05f);
            RefreshHud();
            return true;
        }

        void Denied(string message)
        {
            AudioManager.Sfx(SfxId.WarningTick, 0.6f, 0.7f);
            if (player != null)
                BlockFallEffects.FloatingText(player.transform.position + Vector3.up * 2.1f,
                    message, new Color(1f, 0.75f, 0.4f), 0.85f);
        }

        // ---------- HUD overlay ----------

        void BuildHud()
        {
            Canvas canvas = BlockFallUI.MakeCanvas("BF_EquipmentHud", 24);
            canvas.transform.SetParent(transform, false);
            Vector2 bottomLeft = new Vector2(0f, 0f);

            hudRoot = new GameObject("BF_ConsumableHud");
            hudRoot.transform.SetParent(canvas.transform, false);
            RectTransform rt = hudRoot.AddComponent<RectTransform>();
            rt.anchorMin = bottomLeft; rt.anchorMax = bottomLeft;
            rt.anchoredPosition = new Vector2(205f, 82f);
            rt.sizeDelta = new Vector2(390f, 144f);
            Image panel = hudRoot.AddComponent<Image>();
            panel.sprite = BlockFallUI.Rounded;
            panel.type = Image.Type.Sliced;
            panel.color = new Color(0.10f, 0.12f, 0.16f, 0.72f);
            panel.raycastTarget = false;

            empText = BlockFallUI.Label(hudRoot.transform, "EmpCount", "", 30,
                BlockFallUI.Cream, new Vector2(0.5f, 0.5f), new Vector2(0f, 44f),
                new Vector2(370f, 42f), TextAnchor.MiddleLeft);
            repairText = BlockFallUI.Label(hudRoot.transform, "RepairCount", "", 30,
                BlockFallUI.Cream, new Vector2(0.5f, 0.5f), new Vector2(0f, 2f),
                new Vector2(370f, 42f), TextAnchor.MiddleLeft);
            shieldText = BlockFallUI.Label(hudRoot.transform, "ShieldCount", "", 30,
                new Color(1f, 0.85f, 0.35f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -40f), new Vector2(370f, 42f), TextAnchor.MiddleLeft);
            foreach (Text t in new[] { empText, repairText, shieldText })
                t.raycastTarget = false;

            // EMP flash, above the HUD panel, never blocks input.
            flashImage = BlockFallUI.PanelImage(canvas.transform, "BF_EmpFlash",
                new Color(0.75f, 0.95f, 1f, 0f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(1920f, 1080f));
            flashImage.raycastTarget = false;

            hudRoot.SetActive(false);
        }

        void RefreshHud()
        {
            if (hudRoot == null) return;
            bool shopOpen = EquipmentShopUI.Instance != null
                            && EquipmentShopUI.Instance.IsOpen;
            bool show = player != null && !shopOpen;
            if (hudRoot.activeSelf != show) hudRoot.SetActive(show);
            if (!show) return;

            int emp = EquipmentState.Count(EquipmentCatalog.EmpGrenadeId);
            int repair = EquipmentState.Count(EquipmentCatalog.RepairKitId);
            bool hat = EquipmentState.HardHatEquipped;
            string key = emp + "|" + repair + "|" + shieldCharges + "|" + hat;
            if (key == lastHudKey) return;
            lastHudKey = key;
            empText.text = "  EMP x" + emp + "   [Q]";
            empText.color = emp > 0 ? BlockFallUI.Cream : BlockFallUI.Dim;
            repairText.text = "  REPAIR x" + repair + "   [G]";
            repairText.color = repair > 0 ? BlockFallUI.Cream : BlockFallUI.Dim;
            shieldText.text = hat ? "  SHIELD x" + shieldCharges : "";
        }
    }
}
