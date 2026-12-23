using System;
using System.Collections.Generic;
using System.Reflection;
using BlockFall.Audio;
using BlockFall.Character;
using BlockFall.Companions;
using BlockFall.Effects;
using BlockFall.Feel;
using BlockFall.Gameplay;
using BlockFall.Input;
using BlockFall.Sectors;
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
    /// Sector flags come straight from SectorEffects (IceFloor /
    /// ConveyorFloor / Blackout): they drive cleat/conveyor damping
    /// here and headlamp brightness, while SectorRuntime itself skips
    /// ice drift / conveyor push / magnet pull for equipped counters
    /// and thins the blackout overlay for the Headlamp.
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
            EquipmentEffects found = FindAnyObjectByType<EquipmentEffects>();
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

        // HUD overlay: icon chips (shape icon + count + key badge),
        // never plain "EMP x2 [Q]" text lines.
        GameObject hudRoot;
        ConsumableChip empChip, repairChip, shieldChip;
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
            // order 100) is what restores grip. SectorRuntime also
            // reads IceCleatsEquipped / ConveyorResist and skips
            // applying the drift at all; this damping is the backstop.
            if (playerRb == null || controller == null || !controller.IsGrounded) return;
            if (Mathf.Abs(controller.HorizontalInput) > 0.1f) return;
            bool resist = (EquipmentState.IceCleatsEquipped && sectorIceFloor)
                       || (EquipmentState.MagnetProofBootsEquipped && sectorConveyorFloor);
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
                // CurrentAssemblies is UnityEditor.Compilation (editor-only);
                // at runtime resolve Light2D by assembly-qualified name.
                Type t = Type.GetType(
                    "UnityEngine.Rendering.Universal.Light2D, Unity.RenderPipelines.Universal.Runtime");
                if (t != null)
                {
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

        // ---------- sector flags ----------

        void PollSectorFlags()
        {
            sectorIceFloor = SectorEffects.IceFloor;
            sectorConveyorFloor = SectorEffects.ConveyorFloor;
            sectorBlackout = SectorEffects.Blackout;
        }

        // ---------- consumables ----------

        void PollConsumableInput()
        {
            if (player == null) return;
            if (EquipmentShopUI.IsOpen) return;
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

            Block[] blocks = FindObjectsByType<Block>();
            int cleared = 0;
            foreach (Block block in blocks)
            {
                if (block == null || block.isLanded || block.IsHeld) continue;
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
                FindObjectsByType<CompanionBase>();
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

        // ---------- HUD overlay: icon chips ----------

        enum ChipIcon { Bolt, RepairCross, Shield }

        // One icon shape piece; tint is its lit colour, alpha its
        // weight within the icon (highlight pieces sit lower).
        class ChipPart
        {
            public Graphic image;
            public Color tint;
            public float alpha = 1f;
        }

        class ConsumableChip
        {
            public GameObject root;
            public Color accent;
            public Image border, bg, well, gloss, slash;
            public Image badge, badgeShadow;
            public Text label, count, badgeText;
            public readonly List<ChipPart> parts = new List<ChipPart>();
            // Pieces painted in the well colour to punch a hole in
            // the icon (repair ring, shield inset).
            public readonly List<Graphic> cutouts = new List<Graphic>();
        }

        static readonly Color EmpAccent = new Color(0.45f, 0.95f, 1f);
        static readonly Color RepairAccent = new Color(0.45f, 1f, 0.55f);
        static readonly Color ShieldAccent = new Color(1f, 0.82f, 0.30f);
        static readonly Color ChipBg = new Color(0.085f, 0.11f, 0.16f, 0.90f);
        static readonly Color ChipBgOff = new Color(0.07f, 0.09f, 0.12f, 0.62f);
        static readonly Color PartOff = new Color(0.55f, 0.60f, 0.68f);

        void BuildHud()
        {
            Canvas canvas = BlockFallUI.MakeCanvas("BF_EquipmentHud", 24);
            canvas.transform.SetParent(transform, false);

            // Compact consumable row directly under the HP pill
            // (top-left, same 32px margin and 356px width as HP):
            // two 172x48 chips, 12px gap. Bottom corners stay clear
            // for the companions and the playfield.
            hudRoot = new GameObject("BF_ConsumableHud");
            hudRoot.transform.SetParent(canvas.transform, false);
            RectTransform rt = hudRoot.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(210f, -140f);
            rt.sizeDelta = new Vector2(356f, 48f);

            empChip = BuildChip(hudRoot.transform, "EmpChip",
                new Vector2(-92f, 0f), new Vector2(172f, 48f),
                EmpAccent, "EMP", "Q", ChipIcon.Bolt);
            repairChip = BuildChip(hudRoot.transform, "RepairChip",
                new Vector2(92f, 0f), new Vector2(172f, 48f),
                RepairAccent, "REPAIR", "G", ChipIcon.RepairCross);
            shieldChip = BuildChip(hudRoot.transform, "ShieldChip",
                new Vector2(-92f, -56f), new Vector2(172f, 48f),
                ShieldAccent, "SHIELD", null, ChipIcon.Shield);
            shieldChip.root.SetActive(false);

            // EMP flash, above the chips, never blocks input.
            flashImage = BlockFallUI.PanelImage(canvas.transform, "BF_EmpFlash",
                new Color(0.75f, 0.95f, 1f, 0f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(1920f, 1080f));
            flashImage.raycastTarget = false;

            hudRoot.SetActive(false);
        }

        // Chip anatomy, left to right: tinted icon well (shape icon,
        // no font glyphs — they render as boxes in the built-in
        // font), count over a tiny label, round key-cap badge.
        ConsumableChip BuildChip(Transform parent, string name, Vector2 pos,
            Vector2 size, Color accent, string label, string key, ChipIcon icon)
        {
            ConsumableChip chip = new ConsumableChip { accent = accent };

            chip.border = ChipPanel(parent, name + "Border",
                new Color(accent.r, accent.g, accent.b, 0.5f), pos, size + new Vector2(4f, 4f));
            chip.root = chip.border.gameObject;
            chip.bg = ChipPanel(chip.root.transform, name + "Bg", ChipBg,
                Vector2.zero, size);
            chip.gloss = ChipBar(chip.root.transform, name + "Gloss",
                new Color(1f, 1f, 1f, 0.07f),
                new Vector2(0f, size.y * 0.5f - 7f),
                new Vector2(size.x - 36f, 3f), 0f);

            float wellSize = Mathf.Min(key != null ? 52f : 44f, size.y - 10f);
            float wellX = -size.x * 0.5f + wellSize * 0.5f + 7f;
            chip.well = ChipPanel(chip.root.transform, name + "Well",
                new Color(accent.r, accent.g, accent.b, 0.20f),
                new Vector2(wellX, 0f), new Vector2(wellSize, wellSize));
            BuildIcon(chip, icon, new Vector2(wellX, 0f));
            // Disabled slash across the well, toggled by RefreshChip.
            chip.slash = ChipBar(chip.root.transform, name + "Slash",
                new Color(1f, 0.42f, 0.38f, 0.85f),
                new Vector2(wellX, 0f), new Vector2(wellSize + 2f, 5f), -32f);
            chip.slash.gameObject.SetActive(false);

            float textRight = key != null ? size.x * 0.5f - 42f : size.x * 0.5f - 4f;
            float textLeft = wellX + wellSize * 0.5f;
            Vector2 textPos = new Vector2((textLeft + textRight) * 0.5f, 0f);
            Vector2 textSize = new Vector2(textRight - textLeft + 16f, 40f);
            chip.count = ChipLabel(chip.root.transform, name + "Count", "x0", size.y < 60f ? 24 : 34,
                BlockFallUI.Cream, textPos + new Vector2(0f, size.y < 60f ? 9f : 13f), textSize);
            chip.label = ChipLabel(chip.root.transform, name + "Label", label, 14,
                Color.Lerp(accent, BlockFallUI.Cream, 0.35f),
                textPos + new Vector2(0f, size.y < 60f ? -13f : -19f), new Vector2(textSize.x, 22f));

            if (key != null)
            {
                // Key cap: pale disc, darker shadow peeking below it.
                Vector2 badgePos = new Vector2(size.x * 0.5f - 25f, 2f);
                chip.badgeShadow = ChipPanel(chip.root.transform, name + "BadgeShadow",
                    new Color(0f, 0f, 0f, 0.45f),
                    badgePos + new Vector2(0f, -4f), new Vector2(34f, 34f));
                chip.badge = ChipPanel(chip.root.transform, name + "Badge",
                    new Color(0.94f, 0.95f, 0.97f, 1f), badgePos,
                    new Vector2(34f, 34f));
                chip.badgeText = ChipLabel(chip.root.transform, name + "Key", key, 19,
                    BlockFallUI.Ink, badgePos + new Vector2(0f, 1f),
                    new Vector2(34f, 30f));
            }
            return chip;
        }

        // Shape icons built from rotated bars / squircles, centred
        // on the well. Parts register their lit tint so the disabled
        // state can grey the whole icon in one pass.
        void BuildIcon(ConsumableChip chip, ChipIcon icon, Vector2 at)
        {
            Transform root = chip.root.transform;
            Color accent = chip.accent;
            switch (icon)
            {
                case ChipIcon.Bolt:
                    // True lightning silhouette (polygon mesh — bars
                    // read as a slanted stick), pale inner bolt shine.
                    Vector2[] bolt =
                    {
                        new Vector2(10f, 24f), new Vector2(-12f, -4f),
                        new Vector2(0f, -4f), new Vector2(-8f, -24f),
                        new Vector2(14f, 6f), new Vector2(2f, 6f),
                    };
                    IconPolygon(chip, root, accent, 1f, at, bolt, 1f);
                    IconPolygon(chip, root, BlockFallUI.Cream, 0.85f,
                        at + new Vector2(1f, 3f), bolt, 0.52f);
                    break;
                case ChipIcon.RepairCross:
                    // Ring (outer disc + well-coloured cutout) with a
                    // bold cross and a pale diamond heart.
                    IconPanel(chip, root, accent, 1f, at, new Vector2(42f, 42f));
                    chip.cutouts.Add(ChipPanel(root, "RepairRingHole", ChipBg,
                        at, new Vector2(33f, 33f)));
                    IconBar(chip, root, accent, 1f, at, new Vector2(11f, 27f), 0f);
                    IconBar(chip, root, accent, 1f, at, new Vector2(27f, 11f), 0f);
                    IconBar(chip, root, BlockFallUI.Cream, 0.95f, at,
                        new Vector2(9f, 9f), 45f);
                    break;
                case ChipIcon.Shield:
                    // Shield silhouette, well-coloured inset, gold core.
                    Vector2[] shield =
                    {
                        new Vector2(-16f, 18f), new Vector2(16f, 18f),
                        new Vector2(16f, -2f), new Vector2(0f, -20f),
                        new Vector2(-16f, -2f),
                    };
                    IconPolygon(chip, root, accent, 1f, at, shield, 1f);
                    chip.cutouts.Add(MakePolygon(root, "ShieldInset", ChipBg,
                        at, shield, 0.72f));
                    IconBar(chip, root, accent, 1f, at + new Vector2(0f, 1f),
                        new Vector2(12f, 12f), 45f);
                    break;
            }
        }

        static Image ChipPanel(Transform parent, string name, Color color,
            Vector2 pos, Vector2 size)
        {
            Image img = BlockFallUI.PanelImage(parent, name, color,
                new Vector2(0.5f, 0.5f), pos, size);
            img.raycastTarget = false;
            return img;
        }

        static Image ChipBar(Transform parent, string name, Color color,
            Vector2 pos, Vector2 size, float rotationZ)
        {
            RectTransform rt = BlockFallUI.Rect(parent, name,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
            Image img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            rt.localEulerAngles = new Vector3(0f, 0f, rotationZ);
            return img;
        }

        static void IconBar(ConsumableChip chip, Transform parent, Color tint,
            float alpha, Vector2 pos, Vector2 size, float rotationZ)
        {
            Image img = ChipBar(parent, "IconPart",
                new Color(tint.r, tint.g, tint.b, alpha), pos, size, rotationZ);
            chip.parts.Add(new ChipPart { image = img, tint = tint, alpha = alpha });
        }

        static void IconPanel(ConsumableChip chip, Transform parent, Color tint,
            float alpha, Vector2 pos, Vector2 size)
        {
            Image img = ChipPanel(parent, "IconPart",
                new Color(tint.r, tint.g, tint.b, alpha), pos, size);
            chip.parts.Add(new ChipPart { image = img, tint = tint, alpha = alpha });
        }

        static void IconPolygon(ConsumableChip chip, Transform parent,
            Color tint, float alpha, Vector2 pos, Vector2[] points, float scale)
        {
            Graphic img = MakePolygon(parent, "IconPart",
                new Color(tint.r, tint.g, tint.b, alpha), pos, points, scale);
            chip.parts.Add(new ChipPart { image = img, tint = tint, alpha = alpha });
        }

        static Graphic MakePolygon(Transform parent, string name, Color color,
            Vector2 pos, Vector2[] points, float scale)
        {
            RectTransform rt = BlockFallUI.Rect(parent, name,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos,
                new Vector2(52f, 52f));
            PolygonGraphic img = rt.gameObject.AddComponent<PolygonGraphic>();
            img.color = color;
            img.raycastTarget = false;
            img.points = new Vector2[points.Length];
            for (int i = 0; i < points.Length; i++)
                img.points[i] = points[i] * scale;
            return img;
        }

        // Filled simple-polygon graphic (ear clipping), for icon
        // silhouettes bars cannot draw: lightning bolt, shield.
        class PolygonGraphic : Graphic
        {
            public Vector2[] points;

            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();
                if (points == null || points.Length < 3) return;
                float signedArea = 0f;
                for (int i = 0; i < points.Length; i++)
                {
                    Vector2 a = points[i];
                    Vector2 b = points[(i + 1) % points.Length];
                    signedArea += a.x * b.y - b.x * a.y;
                }
                List<int> idx = new List<int>();
                for (int i = 0; i < points.Length; i++) idx.Add(i);
                int guard = points.Length * points.Length;
                while (idx.Count > 3 && guard-- > 0)
                {
                    bool clipped = false;
                    for (int i = 0; i < idx.Count; i++)
                    {
                        int prev = idx[(i + idx.Count - 1) % idx.Count];
                        int curr = idx[i];
                        int next = idx[(i + 1) % idx.Count];
                        float cross = Cross(points[prev], points[curr],
                                            points[next]);
                        if (signedArea > 0f ? cross <= 0f : cross >= 0f)
                            continue;
                        bool ear = true;
                        foreach (int j in idx)
                        {
                            if (j == prev || j == curr || j == next) continue;
                            if (InTriangle(points[j], points[prev],
                                           points[curr], points[next]))
                            { ear = false; break; }
                        }
                        if (!ear) continue;
                        AddTriangle(vh, points[prev], points[curr],
                                    points[next]);
                        idx.RemoveAt(i);
                        clipped = true;
                        break;
                    }
                    if (!clipped) break;
                }
                if (idx.Count == 3)
                    AddTriangle(vh, points[idx[0]], points[idx[1]],
                                points[idx[2]]);
            }

            void AddTriangle(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c)
            {
                int start = vh.currentVertCount;
                vh.AddVert(a, color, Vector2.zero);
                vh.AddVert(b, color, Vector2.zero);
                vh.AddVert(c, color, Vector2.zero);
                vh.AddTriangle(start, start + 1, start + 2);
            }

            static float Cross(Vector2 a, Vector2 b, Vector2 c)
            {
                return (b.x - a.x) * (c.y - b.y)
                     - (b.y - a.y) * (c.x - b.x);
            }

            static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
            {
                float d1 = Cross(a, b, p);
                float d2 = Cross(b, c, p);
                float d3 = Cross(c, a, p);
                return (d1 > 0.001f && d2 > 0.001f && d3 > 0.001f)
                    || (d1 < -0.001f && d2 < -0.001f && d3 < -0.001f);
            }
        }

        static Text ChipLabel(Transform parent, string name, string text,
            int fontSize, Color color, Vector2 pos, Vector2 size)
        {
            Text label = BlockFallUI.Label(parent, name, text, fontSize, color,
                new Vector2(0.5f, 0.5f), pos, size, TextAnchor.MiddleCenter);
            label.raycastTarget = false;
            // Factory shadow muddies small chip text.
            Shadow shadow = label.GetComponent<Shadow>();
            if (shadow != null) Destroy(shadow);
            return label;
        }

        // Lit vs disabled: count 0 greys the icon, dims the chip,
        // fades the key cap and strikes the well with a slash.
        static void RefreshChip(ConsumableChip chip, int count)
        {
            if (chip == null) return;
            bool lit = count > 0;
            Color accent = chip.accent;
            Color bg = lit ? ChipBg : ChipBgOff;
            chip.bg.color = bg;
            chip.border.color = lit
                ? new Color(accent.r, accent.g, accent.b, 0.50f)
                : new Color(1f, 1f, 1f, 0.07f);
            chip.well.color = lit
                ? new Color(accent.r, accent.g, accent.b, 0.20f)
                : new Color(1f, 1f, 1f, 0.05f);
            chip.gloss.color = new Color(1f, 1f, 1f, lit ? 0.07f : 0.03f);
            Color cutout = Color.Lerp(
                new Color(bg.r, bg.g, bg.b, 1f),
                lit ? accent : Color.white, lit ? 0.20f : 0.05f);
            foreach (Graphic hole in chip.cutouts) hole.color = cutout;
            foreach (ChipPart part in chip.parts)
                part.image.color = lit
                    ? new Color(part.tint.r, part.tint.g, part.tint.b, part.alpha)
                    : new Color(PartOff.r, PartOff.g, PartOff.b, part.alpha * 0.38f);
            chip.count.text = "x" + count;
            chip.count.color = lit ? BlockFallUI.Cream
                : new Color(BlockFallUI.Dim.r, BlockFallUI.Dim.g,
                            BlockFallUI.Dim.b, 0.5f);
            Color labelLit = Color.Lerp(accent, BlockFallUI.Cream, 0.35f);
            chip.label.color = lit
                ? new Color(labelLit.r, labelLit.g, labelLit.b, 0.9f)
                : new Color(BlockFallUI.Dim.r, BlockFallUI.Dim.g,
                            BlockFallUI.Dim.b, 0.45f);
            if (chip.badge != null)
            {
                chip.badge.color = lit
                    ? new Color(0.94f, 0.95f, 0.97f, 1f)
                    : new Color(0.35f, 0.40f, 0.48f, 0.45f);
                chip.badgeShadow.color = new Color(0f, 0f, 0f, lit ? 0.45f : 0.20f);
                chip.badgeText.color = lit ? BlockFallUI.Ink
                    : new Color(BlockFallUI.Dim.r, BlockFallUI.Dim.g,
                                BlockFallUI.Dim.b, 0.6f);
            }
            chip.slash.gameObject.SetActive(!lit);
        }

        void RefreshHud()
        {
            if (hudRoot == null) return;
            bool shopOpen = EquipmentShopUI.IsOpen;
            bool show = player != null && !shopOpen;
            if (hudRoot.activeSelf != show) hudRoot.SetActive(show);
            if (!show) return;

            int emp = EquipmentState.Count(EquipmentCatalog.EmpGrenadeId);
            int repair = EquipmentState.Count(EquipmentCatalog.RepairKitId);
            bool hat = EquipmentState.HardHatEquipped;
            string key = emp + "|" + repair + "|" + shieldCharges + "|" + hat;
            if (key == lastHudKey) return;
            lastHudKey = key;
            RefreshChip(empChip, emp);
            RefreshChip(repairChip, repair);
            if (shieldChip.root.activeSelf != hat)
                shieldChip.root.SetActive(hat);
            if (hat) RefreshChip(shieldChip, shieldCharges);
        }
    }
}
