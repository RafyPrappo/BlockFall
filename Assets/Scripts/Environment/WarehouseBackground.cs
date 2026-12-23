using BlockFall.Character;
using BlockFall.Gameplay;
using System.Collections.Generic;
using UnityEngine;

namespace BlockFall.Environment
{

    /// <summary>
    /// Layered side-view warehouse built from primitives at runtime.
    ///
    /// The camera is orthographic, so depth is faked in the picture plane
    /// (2.5D): the back wall is NARROWER than the screen (x +/-6.9 of a
    /// +/-9.0 design rect), pallet racking recedes along both side walls
    /// with shrinking uprights and converging orange beams, and the floor
    /// is a dark steel/concrete perspective band (strips, expansion
    /// joints, riveted plates — no painted lane/dash/walkway guides)
    /// from the front lip (y=0.15, the real ground line) to the back
    /// wall base (y=1.22).
    /// Arena-fills-screen pass (18.0 x 10.125 design rect, view
    /// y -0.25..9.87, tightened from 20.8 x 11.7): the depth dressing
    /// stays — far skyline + clerestory windows, skylight soffits,
    /// racking, swaying bay signs, foreground silhouettes
    /// — but the edge pieces (signs, nearest racking, foreground
    /// crates/barrel/hook) moved in to the new +/-9.0 frame so they
    /// still crop at the screen edges instead of sitting off-screen,
    /// and parallax eased so nothing foreground crosses the player
    /// clamp (+/-7.825) or occludes the zones (edge +/-7.7). The
    /// skyline/soffit tops now crop above the frame at 16:9 (ceiling
    /// continuing off-screen); they reappear on taller aspects, where
    /// CameraFitter expands the visible height.
    /// Depth pass: sharp-edged wall-base/ceiling AO bands, a contact-
    /// shadow strip under the drop zone and shaded racking-crate sides
    /// join the same top-left key rig as the boxes and Sorter.
    /// Gameplay (z=0) always sits in front of the floor band/pads
    /// (z=1.6), racking (z=4) and back wall (z=6); a dark foreground
    /// silhouette layer (z=-2.2) frames it. No vignette strips, light
    /// shafts, glow discs or halos (sharpening pass): stacked low-alpha
    /// overlays read as blur over the flat shapes, so light is shown
    /// only by the bright fixture itself + a faint floor pool.
    ///
    /// Also: gradient-banded back wall with panel seams, high windows
    /// with mullions + floor light pools, hanging lamps, ceiling
    /// conveyor rail with rollers, trapezoid delivery pads (left warm
    /// orange/Rusty, right blue/Bolts at x=+/-6.6), drifting dust motes,
    /// and a big back-wall screen where The Optimizer's red eye tracks
    /// the player and blinks. Subtle parallax by player X (floor/pads
    /// stay locked to the gameplay grid). Toggle with `enabled` /
    /// SetVisible. Attach to an empty GameObject (BF_Background).
    ///
    /// All colours are unlit and capped below white (see
    /// BlockFallMaterials) so nothing blows out. Graphics-detail pass:
    /// wall bands/side walls, floor slabs, racking crates, conveyor
    /// rail and the steel front edge carry generated textures
    /// (Assets/Resources/Textures, neutral maps tinted by the palette
    /// colours below, flat fallback if missing).
    /// </summary>
    public class WarehouseBackground : MonoBehaviour
    {
        [Header("Layout (match GridManager)")]
        public float dropZoneHalfWidth = 5.225f; // 11 cols x 0.95 / 2
        public float zoneCenterX = 7.30f;
        public float zoneWidth = 2.2f;
        public bool showZonePads = true;
        public bool showOptimizerEye = true;

        // Picture-plane perspective anchors.
        const float FrontLipY = 0.15f;   // real ground top / front floor edge
        const float BackFloorY = 1.22f;  // where floor meets back wall
        const float BackWallHalf = 6.9f; // back wall half-width (< screen 9.0)
        const float BackCeilY = 9.9f;    // where side walls meet ceiling

        Transform farLayer, midLayer, nearLayer, floorLayer, foreLayer;
        Transform pupil, lidTop, lidBottom;
        Transform player;
        float eyeBaseX, eyeBaseY;
        float blinkTimer = 2.6f;
        float blinkPhase = -1f; // <0 idle, 0..1 closing/opening
        Transform signL, signR; // hanging bay signs (sway pivots)
        Transform[] dust;
        Vector3[] dustBase;
        float[] dustPhase;

        // Optimizer screen live readouts + glitch/boss reveal.
        Transform screenGroup, eyeGroup, bossGroup, scanSweep;
        TextMesh statusMesh;
        Material glitchOverlayMat, bossMat;
        float glitchTimer = 3.5f, glitchLeft, bossTimer = 9f, bossLeft;
        string[] glitchWords = { "SYSTEM ERROR", "SIGNAL LOST", "ERR 0x7F3A",
            "OPTIMIZER: FAULT", "RECALIBRATING..." };
        int glitchWordIx;

        // Day/night: each stage starts at night, ends at day.
        // StageProgress 0..1 drives sky, windows, lamps and a subtle
        // blue night wash over the background only (behind gameplay).
        float day01; // displayed, smoothed (wraps day->night on stage up)
        float prevStageProgress, wrapFrom = -1f, wrapT;
        Material nightWashMat;
        readonly List<Material> skyMats = new List<Material>();
        readonly List<Material> windowMats = new List<Material>();
        readonly List<Material> lampBulbMats = new List<Material>();
        readonly List<Material> coneMats = new List<Material>();
        readonly List<Material> poolMats = new List<Material>();
        Transform[] coneDust;
        Vector3[] coneDustBase;
        float[] coneDustPhase;
        float lampFlickerTimer = 6f, lampFlickerLeft;
        int lampFlickerIx;

        // Muted blue-grey warehouse palette (all channels well under 1).
        // Steel ramp: night #222938 -> dawn #3B465E -> day #5C6B85 (Gemini Phase 2)
        static readonly Color WallLow = new Color(0.078f, 0.094f, 0.141f); // #141824 ink
        static readonly Color WallHigh = new Color(0.133f, 0.161f, 0.220f); // #222938 steel night
        static readonly Color Seam = new Color(0.04f, 0.06f, 0.09f);
        static readonly Color Girder = new Color(0.133f, 0.161f, 0.220f); // #222938
        static readonly Color SideWall = new Color(0.133f, 0.161f, 0.220f); // #222938
        static readonly Color UprightNear = new Color(0.13f, 0.22f, 0.38f);
        static readonly Color UprightFar = new Color(0.24f, 0.33f, 0.46f);
        static readonly Color BeamNear = new Color(0.62f, 0.32f, 0.12f);
        static readonly Color BeamFar = new Color(0.55f, 0.36f, 0.24f);
        static readonly Color FloorBack = new Color(0.17f, 0.20f, 0.26f);
        static readonly Color FloorFront = new Color(0.07f, 0.09f, 0.12f);
        static readonly Color Stripe = new Color(0.88f, 0.66f, 0.12f);
        static readonly Color DarkMetal = new Color(0.12f, 0.15f, 0.20f);
        static readonly Color Silhouette = new Color(0.078f, 0.094f, 0.141f); // #141824

        void Awake() { Build(); }

        void Start()
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
        }

        public void SetVisible(bool visible) { gameObject.SetActive(visible); }

        float purgeTimer;
        void Update()
        {
            // Dotted teal guide dashes kept reappearing from objects
            // created after Awake by other systems; sweep the first
            // seconds by name AND by geometry+colour (thin, tall,
            // bright-cyan, near arena edges) so source doesn't matter.
            if (purgeTimer < 3f)
            {
                purgeTimer += Time.deltaTime;
                PurgeCyanDashes();
            }
            float px = player != null ? player.position.x : 0f;
            float py = player != null ? player.position.y : 1f;
            // Gentle parallax: far layers drift least, foreground most.
            // Floor/pads (floorLayer) and conveyor/lamps (nearLayer) are
            // locked to gameplay, so they do not move.
            // Eased for the tighter 18-wide frame: max fore shift is
            // 7.825 * 0.04 = 0.31, so foreground innermost edges stay
            // clear of the player clamp (see BuildForeground).
            if (farLayer != null) farLayer.localPosition = new Vector3(-px * 0.015f, 0f, 6f);
            if (midLayer != null) midLayer.localPosition = new Vector3(-px * 0.03f, 0f, 4f);
            if (foreLayer != null) foreLayer.localPosition = new Vector3(-px * 0.04f, 0f, -2.2f);
            // Hanging signs sway gently on their chains (opposite phase).
            float sway = Mathf.Sin(Time.time * 0.9f) * 1.6f;
            if (signL != null) signL.localRotation = Quaternion.Euler(0f, 0f, sway);
            if (signR != null) signR.localRotation = Quaternion.Euler(0f, 0f, -sway);

            // The Optimizer watches you.
            if (pupil != null)
            {
                float tx = Mathf.Clamp(px * 0.15f, -0.8f, 0.8f);
                float ty = Mathf.Clamp((py - 2.2f) * 0.045f, -0.16f, 0.22f);
                Vector3 pos = pupil.localPosition;
                pos.x = Mathf.Lerp(pos.x, eyeBaseX + tx, Time.deltaTime * 3.5f);
                pos.y = Mathf.Lerp(pos.y, eyeBaseY + ty, Time.deltaTime * 3.5f);
                pupil.localPosition = pos;
            }
            UpdateBlink();
            UpdateDust();
            UpdateScreen();
            UpdateDayNight();
        }

        void UpdateBlink()
        {
            if (lidTop == null) return;
            if (blinkPhase < 0f)
            {
                blinkTimer -= Time.deltaTime;
                if (blinkTimer <= 0f) { blinkPhase = 0f; blinkTimer = 2.8f + Random.value * 2.4f; }
                return;
            }
            blinkPhase += Time.deltaTime / 0.32f;
            if (blinkPhase >= 1f) blinkPhase = -1f;
            float close = blinkPhase < 0f ? 0f : Mathf.Sin(Mathf.Clamp01(blinkPhase) * Mathf.PI);
            float h = 0.06f + close * 0.52f; // lid height; eye half-height ~0.58
            lidTop.localScale = new Vector3(2.7f, h, 0.06f);
            lidTop.localPosition = new Vector3(0f, 0.58f - h * 0.5f, -0.16f);
            lidBottom.localScale = new Vector3(2.7f, h * 0.7f, 0.06f);
            lidBottom.localPosition = new Vector3(0f, -0.58f + h * 0.35f, -0.16f);
        }

        void UpdateDust()
        {
            if (dust == null) return;
            float t = Time.time;
            for (int i = 0; i < dust.Length; i++)
            {
                Vector3 b = dustBase[i];
                dust[i].localPosition = new Vector3(
                    b.x + Mathf.Sin(t * 0.22f + dustPhase[i]) * 0.35f,
                    b.y + Mathf.Sin(t * 0.13f + dustPhase[i] * 1.7f) * 0.45f,
                    b.z);
            }
        }

        void Build()
        {
            farLayer = Group("BF_BG_Far", 6f);
            midLayer = Group("BF_BG_Mid", 4f);
            nearLayer = Group("BF_BG_Near", 2.2f);
            floorLayer = Group("BF_BG_Floor", 1.6f);
            foreLayer = Group("BF_BG_Foreground", -2.2f);

            PurgePersistedGuides();
            // Real geometry only. The generated photo backdrop was
            // removed: it read as a pasted image with a yellow cast.
            BuildSkyline();
            BuildBackWall();
            BuildSideWallsAndRacking();
            BuildWindowsAndShafts();
            BuildCeilingAndConveyor();
            BuildHangingSigns();
            BuildLamps();
            if (showOptimizerEye) BuildOptimizerScreen();
            BuildFloor();
            if (showZonePads)
            {
                BuildZonePad(-zoneCenterX, BlockFallMaterials.SafetyAmber, "RustyPad");
                BuildZonePad(zoneCenterX, BlockFallMaterials.IndustrialTeal, "BoltsPad");
            }
            BuildCompanionAlcoves();
            BuildBoundaryWalls();
            BuildWallDetail();
            BuildDust();
            BuildConeDust();
            BuildNightWash();
            // No foreground silhouettes: they read as empty brown/black
            // boxes behind the companions.
        }


        // Kill guide/zone visuals persisted in the scene by older builds
        // (dotted teal zone-edge line, white ground band) at runtime too,
        // not only in editor Apply — colliders stay, renderers go.
        static void PurgeCyanDashes()
        {
            foreach (Renderer r in FindObjectsByType<Renderer>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (r == null || !r.enabled) continue;
                string n = r.gameObject.name;
                bool named = n.Contains("Dash") || n.Contains("Guide")
                    || n.Contains("LaneLine") || n.Contains("PadPost")
                    || n.Contains("PadPlate") || n.Contains("ConeBase")
                    || n.Contains("ConeTip") || n.Contains("SectorTint")
                    || n.Contains("SectorBanner");
                Vector3 sz = r.bounds.size;
                Vector3 c = r.bounds.center;
                bool thinTall = sz.x < 0.22f && sz.y > 0.12f && sz.y < 6f;
                bool edge = Mathf.Abs(c.x) > 6.2f;
                bool cyan = false;
                Material m = r.sharedMaterial;
                if (m != null)
                {
                    Color col = m.HasProperty("_BaseColor")
                        ? m.GetColor("_BaseColor") : m.color;
                    cyan = col.g > 0.75f && col.b > 0.75f && col.r < 0.45f;
                    if (!cyan && m.HasProperty("_EmissionColor"))
                    {
                        Color e = m.GetColor("_EmissionColor");
                        cyan = e.g > 0.5f && e.b > 0.5f && e.r < 0.35f;
                    }
                }
                if (named || (thinTall && edge && cyan)) r.enabled = false;
            }
        }

        static void PurgePersistedGuides()
        {
            string[] names = { "ZoneVisual", "Ground", "LaneLine", "LaneDash",
                "WalkwayLine", "FloorEdgePlate", "RustyPadPost", "BoltsPadPost",
                "RustyPadEdgeL", "RustyPadEdgeR", "BoltsPadEdgeL", "BoltsPadEdgeR" };
            foreach (GameObject go in FindObjectsByType<GameObject>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (go == null) continue;
                // Geometry sweep: any thin tall post near companion pads
                // (persisted under unknown names) is destroyed.
                Renderer gr = go.GetComponent<Renderer>();
                if (gr != null && go.transform.parent == null)
                {
                    Vector3 sz = gr.bounds.size; Vector3 c = gr.bounds.center;
                    if (sz.x < 0.35f && sz.y > 0.25f && sz.y < 1.6f
                        && Mathf.Abs(c.x) > 5.8f && c.y < 1.4f
                        && !go.name.Contains("Companion")
                        && !go.name.Contains("Rusty") && !go.name.Contains("Bolts"))
                    { Destroy(go); continue; }
                }
                if (go.name.Contains("PadPost") || go.name.Contains("Pillar")
                    || go.name.Contains("PadEdge") || go.name.Contains("PadPlate")
                    || go.name.Contains("ConeBase") || go.name.Contains("ConeTip")
                    || go.name.Contains("SectorTint")
                    || go.name.Contains("SectorBanner"))
                {
                    // Persisted orange/white pad post under Bolts:
                    // destroy outright, disabling kept resurrecting it.
                    Destroy(go);
                    continue;
                }
                foreach (string n in names)
                {
                    if (go.name != n) continue;
                    foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
                        r.enabled = false;
                    break;
                }
            }
        }

        // ---------- far skyline (through the skylight) ----------

        void BuildSkyline()
        {
            // Pale sky panel + hazy distant rooftops behind/above the
            // back wall, visible through the skylight gap in the ceiling
            // soffits and in the top corners. Farthest thing in frame:
            // flat, desaturated, small lit windows — pure depth cue.
            for (int i = 0; i < 3; i++)
            {
                Color c = Color.Lerp(new Color(0.30f, 0.40f, 0.52f),
                                     new Color(0.16f, 0.24f, 0.36f), i / 2f);
                Transform band = Box(farLayer, "SkyBand",
                    new Vector3(0f, 10.35f + i * 0.85f, 0.55f),
                    new Vector3(25f, 0.87f, 0.1f), c);
                skyMats.Add(UniqueMat(band));
            }
            Material roofMat = BlockFallMaterials.Make(new Color(0.13f, 0.19f, 0.28f), 0.25f);
            Material roofFarMat = BlockFallMaterials.Make(new Color(0.20f, 0.28f, 0.39f), 0.25f);
            Material litMat = BlockFallMaterials.MakeEmissive(
                new Color(0.85f, 0.72f, 0.45f), new Color(0.85f, 0.68f, 0.38f), 0.8f);
            System.Random rng = new System.Random(1234);
            // Two rooftop rows: far row taller/hazier, near row darker.
            for (int row = 0; row < 2; row++)
            {
                float x = -12.5f;
                float z = row == 0 ? 0.42f : 0.30f;
                while (x < 12.5f)
                {
                    float w = 1.4f + (float)rng.NextDouble() * 1.8f;
                    float h = (row == 0 ? 1.5f : 0.9f) + (float)rng.NextDouble() * 1.1f;
                    Box(farLayer, "SkylineBlock",
                        new Vector3(x + w * 0.5f, 9.95f + h * 0.5f, z),
                        new Vector3(w, h, 0.08f), row == 0 ? roofFarMat : roofMat);
                    // Sparse lit windows on the near row only.
                    if (row == 1)
                        for (int wy = 0; wy < 3; wy++)
                            for (int wx = 0; wx < 4; wx++)
                                if (10.25f + wy * 0.38f < 9.8f + h
                                    && rng.NextDouble() < 0.30)
                                    Box(farLayer, "SkylineWindow",
                                        new Vector3(x + 0.3f + wx * (w - 0.5f) / 3f,
                                                    10.25f + wy * 0.38f, z - 0.06f),
                                        new Vector3(0.13f, 0.17f, 0.03f), litMat);
                    x += w + 0.12f + (float)rng.NextDouble() * 0.5f;
                }
            }
            // Water tower (left) + dock crane (right) silhouettes.
            Cylinder(farLayer, "WaterTowerTank", new Vector3(-8.9f, 11.1f, 0.34f),
                new Vector3(0.95f, 0.55f, 0.3f), roofMat);
            foreach (float lx in new[] { -9.25f, -8.55f })
                Beam(farLayer, "WaterTowerLeg", new Vector2(lx, 10.0f),
                    new Vector2(-8.9f + (lx + 8.9f) * 0.55f, 10.62f), 0.09f, 0.34f, roofMat);
            Box(farLayer, "CraneMast", new Vector3(9.3f, 10.45f, 0.34f),
                new Vector3(0.16f, 1.5f, 0.08f), roofMat);
            Beam(farLayer, "CraneJib", new Vector2(9.3f, 11.12f),
                new Vector2(7.6f, 10.85f), 0.11f, 0.34f, roofMat);
            Beam(farLayer, "CraneTie", new Vector2(9.3f, 11.18f),
                new Vector2(8.1f, 10.94f), 0.04f, 0.34f, roofMat);
            Box(farLayer, "CraneCable", new Vector3(7.85f, 10.62f, 0.34f),
                new Vector3(0.035f, 0.55f, 0.03f), roofMat);
        }

        // ---------- back wall ----------

        void BuildBackWall()
        {
            // Gradient-feel wall: horizontal bands, hazy lighter up high
            // (window light), darker toward the floor. Wider than the
            // visible back rect so parallax never shows an edge.
            int bands = 8;
            float y0 = 0.7f, y1 = 10.15f;
            for (int i = 0; i < bands; i++)
            {
                float f = i / (float)(bands - 1);
                float h = (y1 - y0) / bands;
                Color c = Color.Lerp(WallLow, WallHigh, f * f);
                Box(farLayer, "WallBand", new Vector3(0f, y0 + h * (i + 0.5f), 0f),
                    new Vector3(BackWallHalf * 2f + 1.6f, h + 0.02f, 0.2f),
                    BlockFallMaterials.MakeTextured("wall_panel", c, c,
                        0.3f, 6f, 1f));
            }
            // Vertical panel seams + horizontal girders with rivet dots.
            for (int i = -4; i <= 4; i++)
                Box(farLayer, "WallSeam", new Vector3(i * 1.55f, 5.45f, -0.13f),
                    new Vector3(0.05f, 9.3f, 0.04f), Seam);
            foreach (float gy in new[] { 2.35f, 5.05f, 8.05f, BackCeilY })
            {
                Box(farLayer, "Girder", new Vector3(0f, gy, -0.16f),
                    new Vector3(BackWallHalf * 2f + 0.8f, 0.16f, 0.08f), Girder);
                Box(farLayer, "GirderLip", new Vector3(0f, gy - 0.11f, -0.18f),
                    new Vector3(BackWallHalf * 2f + 0.8f, 0.05f, 0.06f), Seam);
                for (int i = -8; i <= 8; i++)
                    Sphere(farLayer, "Rivet", new Vector3(i * 0.8f, gy, -0.22f),
                        new Vector3(0.055f, 0.055f, 0.03f), DarkMetal);
            }
            // Corner columns where back wall meets side walls (depth cue).
            foreach (float s in new[] { -1f, 1f })
            {
                Box(farLayer, "CornerColumn", new Vector3(s * BackWallHalf, 5.55f, -0.2f),
                    new Vector3(0.34f, 8.9f, 0.3f), new Color(0.14f, 0.18f, 0.25f));
                Box(farLayer, "CornerStripe", new Vector3(s * (BackWallHalf - 0.22f), 5.55f, -0.28f),
                    new Vector3(0.07f, 8.9f, 0.05f), Stripe);
            }
            // Low wall vents + conduit pipes + warning plates, both sides.
            foreach (float s in new[] { -1f, 1f })
            {
                for (int i = 0; i < 5; i++)
                    Box(farLayer, "VentSlat", new Vector3(s * 5.55f, 1.75f + i * 0.14f, -0.16f),
                        new Vector3(1.15f, 0.07f, 0.05f), Seam);
                Box(farLayer, "VentFrame", new Vector3(s * 5.55f, 2.03f, -0.12f),
                    new Vector3(1.3f, 0.85f, 0.04f), Girder);
                // Re-draw slats in front of frame centre (frame is a plate).
                for (int i = 0; i < 5; i++)
                    Box(farLayer, "VentSlatF", new Vector3(s * 5.55f, 1.75f + i * 0.14f, -0.18f),
                        new Vector3(1.15f, 0.07f, 0.05f), Seam);
                Cylinder(farLayer, "PipeH", new Vector3(s * 5.3f, 3.35f, -0.22f),
                    new Vector3(0.13f, 1.35f, 0.13f), DarkMetal, 90f);
                Cylinder(farLayer, "PipeV", new Vector3(s * 6.25f, 2.6f, -0.22f),
                    new Vector3(0.13f, 0.8f, 0.13f), DarkMetal, 0f);
                // Warning plate: yellow square, black diagonal.
                Box(farLayer, "WarnPlate", new Vector3(s * 4.45f, 3.3f, -0.18f),
                    new Vector3(0.52f, 0.52f, 0.04f), Stripe);
                Transform diag = Box(farLayer, "WarnDiag", new Vector3(s * 4.45f, 3.3f, -0.22f),
                    new Vector3(0.62f, 0.13f, 0.03f), Seam);
                diag.localRotation = Quaternion.Euler(0f, 0f, s * 45f);
            }
            // Hanging bay banners flanking the screen + mid-wall panel
            // insets + crate silhouettes along the back wall base, so the
            // wall between screen and floor is not empty.
            foreach (float s in new[] { -1f, 1f })
            {
                Box(farLayer, "Banner", new Vector3(s * 3.3f, 6.35f, -0.20f),
                    new Vector3(0.58f, 3.1f, 0.05f), new Color(0.10f, 0.28f, 0.32f));
                Box(farLayer, "BannerStripe", new Vector3(s * 3.3f, 7.72f, -0.24f),
                    new Vector3(0.58f, 0.16f, 0.04f), Stripe);
                Box(farLayer, "BannerStripeB", new Vector3(s * 3.3f, 4.98f, -0.24f),
                    new Vector3(0.58f, 0.16f, 0.04f), BeamNear);
                for (int i = 0; i < 3; i++)
                {
                    float cy = 7.05f - i * 0.62f;
                    Beam(farLayer, "BannerChev", new Vector2(s * 3.3f - 0.17f, cy + 0.14f),
                        new Vector2(s * 3.3f, cy - 0.10f), 0.09f, -0.25f,
                        BlockFallMaterials.Make(new Color(0.78f, 0.72f, 0.58f), 0.3f));
                    Beam(farLayer, "BannerChev", new Vector2(s * 3.3f, cy - 0.10f),
                        new Vector2(s * 3.3f + 0.17f, cy + 0.14f), 0.09f, -0.25f,
                        BlockFallMaterials.Make(new Color(0.78f, 0.72f, 0.58f), 0.3f));
                }
                // Panel inset frame, mid-wall.
                Box(farLayer, "PanelInset", new Vector3(s * 5.15f, 4.35f, -0.10f),
                    new Vector3(1.7f, 1.5f, 0.04f),
                    BlockFallMaterials.Shade(WallHigh, 0.82f));
                Box(farLayer, "PanelInsetInner", new Vector3(s * 5.15f, 4.35f, -0.14f),
                    new Vector3(1.45f, 1.25f, 0.04f),
                    BlockFallMaterials.Shade(WallLow, 1.25f));
            }
            // AO: dark band where wall meets floor and under the ceiling
            // girder, so the wall sits in the room instead of floating.
            Box(farLayer, "WallBaseAO", new Vector3(0f, BackFloorY + 0.22f, -0.24f),
                new Vector3(BackWallHalf * 2f + 0.8f, 0.45f, 0.04f),
                BlockFallMaterials.MakeTransparent(new Color(0.01f, 0.02f, 0.04f, 0.32f)));
            Box(farLayer, "WallCeilAO", new Vector3(0f, BackCeilY - 0.28f, -0.24f),
                new Vector3(BackWallHalf * 2f + 0.8f, 0.55f, 0.04f),
                BlockFallMaterials.MakeTransparent(new Color(0.01f, 0.02f, 0.04f, 0.26f)));
            // (No key/rim washes: low-alpha overlays read as blur —
            // sharpening pass. AO bands above are sharp-edged.)
        }

        // Framed side work-alcoves behind Rusty/Bolts (Gemini Phase 3):
        // I-beam columns at x=+/-5.45 framing the drop zone, bay status
        // lights (amber Rusty / teal Bolts), diagonal dust-light cones.
        // No shelving/crate stack behind the companions (x=+/-6.75):
        // the filled brown crate quad read as a flat block behind them,
        // so the alcove stays open to the side wall/racking.
        void BuildCompanionAlcoves()
        {
            foreach (float s in new[] { -1f, 1f })
            {
                Color bay = s < 0f ? BlockFallMaterials.SafetyAmber
                                   : BlockFallMaterials.IndustrialTeal;
                // I-beam column: web + two flanges.
                Box(midLayer, "AlcoveIBeamWeb", new Vector3(s * 5.45f, 4.4f, -0.4f),
                    new Vector3(0.16f, 8.8f, 0.30f), BlockFallMaterials.SteelDawn);
                Box(midLayer, "AlcoveIBeamFlangeF", new Vector3(s * 5.45f, 4.4f, -0.62f),
                    new Vector3(0.42f, 8.8f, 0.10f), BlockFallMaterials.SteelNight);
                Box(midLayer, "AlcoveIBeamFlangeB", new Vector3(s * 5.45f, 4.4f, -0.18f),
                    new Vector3(0.42f, 8.8f, 0.10f), BlockFallMaterials.SteelNight);
                // Bay status light strip on the column + overhead lamp.
                Box(midLayer, "AlcoveBayLight", new Vector3(s * 5.45f, 7.6f, -0.70f),
                    new Vector3(0.20f, 0.55f, 0.06f), bay);
                Sphere(midLayer, "AlcoveBayLamp", new Vector3(s * 7.4f, 8.35f, -0.5f),
                    new Vector3(0.34f, 0.22f, 0.22f), bay);
                // Diagonal dust-light cone from the bay lamp.
                Material cone = BlockFallMaterials.MakeTransparent(
                    new Color(bay.r, bay.g, bay.b, 0.07f));
                Transform dustCone = Box(nearLayer, "AlcoveDustCone",
                    new Vector3(s * 7.15f, 5.4f, 0.4f),
                    new Vector3(1.5f, 6.2f, 0.05f), cone);
                dustCone.localRotation = Quaternion.Euler(0f, 0f, s * 7f);
            }
        }

        // Boundary walls at the frame edges (x=+/-7.6, the 15.2-wide
        // design rect half-width): dark steel columns centred on the
        // edge so the inner half (from +/-7.42) is in frame, clear of
        // the companions at +/-6.75, with diagonal hazard stripes down
        // the inner face marking the playfield limit.
        void BuildBoundaryWalls()
        {
            foreach (float s in new[] { -1f, 1f })
            {
                Box(midLayer, "BoundaryWall", new Vector3(s * 7.6f, 4.2f, -0.4f),
                    new Vector3(0.36f, 8.55f, 0.34f), BlockFallMaterials.SteelNight);
                Box(midLayer, "BoundaryWallFace", new Vector3(s * 7.6f, 4.2f, -0.60f),
                    new Vector3(0.24f, 8.55f, 0.06f), BlockFallMaterials.SteelDawn);
                for (int i = 0; i < 11; i++)
                {
                    Transform stripe = Box(midLayer, "BoundaryHazardStripe",
                        new Vector3(s * 7.6f, 0.45f + i * 0.78f, -0.66f),
                        new Vector3(0.34f, 0.16f, 0.04f), Stripe);
                    stripe.localRotation = Quaternion.Euler(0f, 0f, s * 45f);
                }
            }
        }

        // ---------- side walls + receding pallet racking ----------

        void BuildSideWallsAndRacking()
        {
            foreach (float s in new[] { -1f, 1f })
            {
                // Side wall panel: big quad behind the racking, its top and
                // bottom edges are the converging ceiling/floor lines.
                Box(midLayer, "SideWall", new Vector3(s * 8.9f, 5.2f, 0.55f),
                    new Vector3(4.6f, 11.5f, 0.15f),
                    BlockFallMaterials.MakeTextured("wall_panel",
                        SideWall, SideWall, 0.3f, 2f, 8f));
                Beam(midLayer, "CeilEdge", new Vector2(s * BackWallHalf, BackCeilY),
                    new Vector2(s * 11.4f, 11.0f), 0.14f, 0.35f, Girder);
                Beam(midLayer, "FloorEdge", new Vector2(s * BackWallHalf, BackFloorY),
                    new Vector2(s * 11.4f, FrontLipY - 0.05f), 0.12f, 0.35f, Girder);

                BuildRacking(s);
            }
        }

        void BuildRacking(float s)
        {
            // Five upright frames receding toward the back wall: each one
            // shorter, higher-based, thinner and hazier than the last.
            // The nearest (x +/-9.5) is cropped by the +/-9.0 screen
            // edge — it sells the stage width without entering the
            // play band (mid layer is behind gameplay regardless).
            float[] ux = { 9.5f, 8.6f, 7.75f, 6.95f, 6.35f };
            float[] top = { 8.6f, 7.95f, 7.35f, 6.85f, 6.4f };
            float[] baseY = { FrontLipY, 0.42f, 0.66f, 0.88f, 1.06f };
            float[] thick = { 0.26f, 0.22f, 0.18f, 0.15f, 0.13f };
            float[] levels = { 0.30f, 0.55f, 0.80f, 1.0f }; // beam heights (fraction)
            System.Random rng = new System.Random(s < 0 ? 37 : 41);
            Color[] crateColors =
            {
                new Color(0.42f, 0.33f, 0.22f), new Color(0.27f, 0.38f, 0.44f),
                new Color(0.46f, 0.30f, 0.21f), new Color(0.32f, 0.42f, 0.30f),
                new Color(0.38f, 0.36f, 0.40f), new Color(0.30f, 0.30f, 0.46f),
            };

            for (int i = 0; i < ux.Length; i++)
            {
                float f = i / (float)(ux.Length - 1); // 0 near, 1 far
                Color uc = Color.Lerp(UprightNear, UprightFar, f);
                float h = top[i] - baseY[i];
                Box(midLayer, "RackUpright", new Vector3(s * ux[i], baseY[i] + h * 0.5f, 0f),
                    new Vector3(thick[i], h, 0.4f), uc);
                // Upright face highlight + foot plate.
                Box(midLayer, "RackUprightFace",
                    new Vector3(s * ux[i] - s * thick[i] * 0.28f, baseY[i] + h * 0.5f, -0.22f),
                    new Vector3(thick[i] * 0.4f, h, 0.04f), BlockFallMaterials.Shade(uc, 1.35f));
                Box(midLayer, "RackFoot", new Vector3(s * ux[i], baseY[i] + 0.05f, -0.1f),
                    new Vector3(thick[i] * 2.2f, 0.1f, 0.3f), DarkMetal);
            }

            // Beams + crates per bay segment between upright i and i+1.
            for (int i = 0; i < ux.Length - 1; i++)
            {
                float f = i / (float)(ux.Length - 2);
                Color bc = Color.Lerp(BeamNear, BeamFar, f);
                Material beamMat = BlockFallMaterials.Make(bc, 0.35f);
                for (int l = 0; l < levels.Length; l++)
                {
                    Vector2 a = new Vector2(s * ux[i],
                        Mathf.Lerp(baseY[i], top[i], levels[l]));
                    Vector2 b = new Vector2(s * ux[i + 1],
                        Mathf.Lerp(baseY[i + 1], top[i + 1], levels[l]));
                    Beam(midLayer, "RackBeam", a, b, 0.15f - i * 0.02f, -0.12f, beamMat);
                    Beam(midLayer, "RackBeamLip", a + Vector2.down * 0.1f,
                        b + Vector2.down * 0.1f, 0.045f, -0.14f,
                        BlockFallMaterials.Make(BlockFallMaterials.Shade(bc, 0.6f), 0.3f));

                    // Crates resting on this beam (not on the top beam).
                    if (l == levels.Length - 1) continue;
                    float segW = Mathf.Abs(ux[i] - ux[i + 1]);
                    int crates = 1 + rng.Next(2);
                    for (int cix = 0; cix < crates; cix++)
                    {
                        float t = crates == 1 ? 0.5f : 0.28f + cix * 0.44f;
                        Vector2 onBeam = Vector2.Lerp(a, b, t);
                        float cw = segW * (0.34f + (float)rng.NextDouble() * 0.14f);
                        float ch = (0.62f + (float)rng.NextDouble() * 0.5f) * (1f - f * 0.25f);
                        Color cc = crateColors[rng.Next(crateColors.Length)];
                        cc = Color.Lerp(cc, new Color(0.30f, 0.36f, 0.46f), f * 0.45f);
                        Box(midLayer, "RackCrate",
                            new Vector3(onBeam.x, onBeam.y + 0.08f + ch * 0.5f, 0.08f),
                            new Vector3(cw, ch, 0.5f),
                            BlockFallMaterials.MakeTextured("crate_wood",
                                Color.Lerp(Color.white, cc, 0.45f), cc, 0.3f));
                        // Crate top light + label so it reads as a box, not a slab.
                        Box(midLayer, "RackCrateTop",
                            new Vector3(onBeam.x, onBeam.y + 0.08f + ch - 0.045f, -0.18f),
                            new Vector3(cw, 0.09f, 0.04f),
                            BlockFallMaterials.Shade(cc, 1.3f));
                        Box(midLayer, "RackCrateSide",
                            new Vector3(onBeam.x + cw * 0.44f, onBeam.y + 0.08f + ch * 0.5f, -0.18f),
                            new Vector3(cw * 0.12f, ch, 0.04f),
                            BlockFallMaterials.RimTint(cc, 0.62f));
                        Box(midLayer, "RackCrateLabel",
                            new Vector3(onBeam.x - cw * 0.22f, onBeam.y + 0.08f + ch * 0.55f, -0.19f),
                            new Vector3(cw * 0.3f, ch * 0.28f, 0.03f),
                            new Color(0.72f, 0.70f, 0.62f));
                    }
                }
                // Cross-brace X on the nearest bay only (detail where big).
                if (i == 0)
                {
                    Material brace = BlockFallMaterials.Make(
                        BlockFallMaterials.Shade(UprightNear, 0.75f), 0.3f);
                    Vector2 a = new Vector2(s * ux[0], Mathf.Lerp(baseY[0], top[0], 0.55f));
                    Vector2 b = new Vector2(s * ux[1], Mathf.Lerp(baseY[1], top[1], 0.80f));
                    Vector2 c = new Vector2(s * ux[0], Mathf.Lerp(baseY[0], top[0], 0.80f));
                    Vector2 d = new Vector2(s * ux[1], Mathf.Lerp(baseY[1], top[1], 0.55f));
                    Beam(midLayer, "RackBrace", a, b, 0.05f, 0.18f, brace);
                    Beam(midLayer, "RackBrace", c, d, 0.05f, 0.18f, brace);
                }
            }
        }

        // ---------- windows, shafts, ceiling, lamps ----------

        void BuildWindowsAndShafts()
        {
            Material windowMat = BlockFallMaterials.MakeEmissive(
                new Color(0.42f, 0.60f, 0.74f), new Color(0.38f, 0.56f, 0.74f), 0.85f);
            Material frameMat = BlockFallMaterials.Make(new Color(0.10f, 0.13f, 0.18f), 0.4f);
            Material poolMat = BlockFallMaterials.MakeTransparent(
                new Color(0.72f, 0.83f, 0.95f, 0.06f));

            foreach (float wx in new[] { -5.55f, -3.4f, 3.4f, 5.55f })
            {
                // Frame, glass, mullions (no halo disc — it only softened
                // the window edge; the bright glass carries the light).
                Box(farLayer, "WindowFrame", new Vector3(wx, 9.15f, -0.16f),
                    new Vector3(1.85f, 1.1f, 0.08f), frameMat);
                Transform glass = Box(farLayer, "WindowGlass",
                    new Vector3(wx, 9.15f, -0.22f),
                    new Vector3(1.65f, 0.9f, 0.05f), windowMat);
                windowMats.Add(UniqueMat(glass));
                Box(farLayer, "WindowBarV", new Vector3(wx, 9.15f, -0.26f),
                    new Vector3(0.07f, 0.9f, 0.04f), frameMat);
                Box(farLayer, "WindowBarH", new Vector3(wx, 9.15f, -0.26f),
                    new Vector3(1.65f, 0.07f, 0.04f), frameMat);
                // Faint floor pool only — no diagonal shaft overlay
                // washing over the racking/screen behind gameplay.
                Sphere(floorLayer, "LightPool", new Vector3(wx + 1.9f, 0.62f, -0.25f),
                    new Vector3(1.9f, 0.5f, 0.08f), poolMat);
            }
        }

        void BuildCeilingAndConveyor()
        {
            // Ceiling soffits left/right with a central skylight gap:
            // the far skyline/clerestory shows through above the conveyor,
            // which is where the extra headroom pays off. Skylight frame
            // beams cross the gap; truss diagonals run under the soffits.
            Color soffit = new Color(0.07f, 0.09f, 0.13f);
            foreach (float s in new[] { -1f, 1f })
            {
                Box(nearLayer, "CeilingSoffit", new Vector3(s * 7.6f, 10.62f, 0.3f),
                    new Vector3(7.0f, 0.55f, 0.3f), soffit);
                Box(nearLayer, "SoffitEdge", new Vector3(s * 4.15f, 10.42f, 0.22f),
                    new Vector3(0.16f, 0.95f, 0.24f), Girder);
                for (int i = 0; i < 4; i++)
                {
                    float x0 = s * (4.6f + i * 1.55f);
                    Beam(nearLayer, "Truss", new Vector2(x0, 10.35f),
                        new Vector2(x0 + s * 1.55f, 9.8f), 0.07f, 0.25f, DarkMetal);
                }
            }
            foreach (float bx in new[] { -2.75f, -1.4f, 0f, 1.4f, 2.75f })
                Box(nearLayer, "SkylightBar", new Vector3(bx, 10.5f, 0.28f),
                    new Vector3(0.12f, 0.3f, 0.2f), DarkMetal);
            Box(nearLayer, "SkylightRail", new Vector3(0f, 10.38f, 0.24f),
                new Vector3(8.5f, 0.1f, 0.16f), Girder);

            // Conveyor rail across the drop zone: body, stripe, rollers,
            // hangers, end drums.
            Color railColor = new Color(0.26f, 0.30f, 0.37f);
            Material railMat = BlockFallMaterials.MakeTextured(
                "steel_diamond", railColor, railColor, 0.5f, 10f, 1f);
            float railW = dropZoneHalfWidth * 2f + 1.8f;
            Box(nearLayer, "ConveyorRail", new Vector3(0f, 9.08f, 0f),
                new Vector3(railW, 0.24f, 0.55f), railMat);
            Box(nearLayer, "ConveyorBelt", new Vector3(0f, 8.93f, -0.1f),
                new Vector3(railW, 0.09f, 0.4f), new Color(0.10f, 0.11f, 0.14f));
            Box(nearLayer, "ConveyorStripe", new Vector3(0f, 9.08f, -0.30f),
                new Vector3(railW, 0.08f, 0.04f), Stripe);
            for (int i = -5; i <= 5; i++)
            {
                Cylinder(nearLayer, "Roller", new Vector3(i * 0.95f, 8.93f, -0.32f),
                    new Vector3(0.17f, 0.05f, 0.17f), DarkMetal, 0f, 90f);
                Box(nearLayer, "RailHanger", new Vector3(i * 0.95f, 9.75f, 0f),
                    new Vector3(0.07f, 1.25f, 0.07f), railMat);
            }
            foreach (float s in new[] { -1f, 1f })
                Cylinder(nearLayer, "EndDrum", new Vector3(s * railW * 0.5f, 9.0f, -0.1f),
                    new Vector3(0.42f, 0.22f, 0.42f), railMat, 0f, 90f);
        }

        void BuildLamps()
        {
            Material lampMat = BlockFallMaterials.MakeEmissive(
                new Color(0.92f, 0.80f, 0.55f), new Color(0.95f, 0.80f, 0.48f), 1.15f);
            Material shadeMat = BlockFallMaterials.Make(new Color(0.18f, 0.24f, 0.30f), 0.55f);
            foreach (float lx in new[] { -6.6f, 0f, 6.6f })
            {
                Box(nearLayer, "LampCord", new Vector3(lx, 9.6f, 0.35f),
                    new Vector3(0.045f, 1.75f, 0.045f), DarkMetal);
                // Shade: wide disc + dome; bulb peeking below.
                Cylinder(nearLayer, "LampShade", new Vector3(lx, 8.72f, 0.35f),
                    new Vector3(0.78f, 0.10f, 0.78f), shadeMat);
                Sphere(nearLayer, "LampShadeDome", new Vector3(lx, 8.80f, 0.35f),
                    new Vector3(0.52f, 0.34f, 0.52f), shadeMat);
                Transform bulb = Sphere(nearLayer, "LampBulb",
                    new Vector3(lx, 8.60f, 0.30f),
                    new Vector3(0.34f, 0.26f, 0.34f), lampMat);
                lampBulbMats.Add(UniqueMat(bulb));
                BuildLightCone(lx);
                // Volumetric cone (BuildLightCone) + floor pool:
                // centre lamp pools on the drop zone, sides on pads.
                Transform pool = Sphere(floorLayer, "LampPool",
                    new Vector3(lx, 0.55f, -0.3f),
                    new Vector3(2.6f, 0.62f, 0.08f),
                    BlockFallMaterials.MakeTransparentUnique(
                        new Color(0.95f, 0.86f, 0.60f, 0.10f)));
                poolMats.Add(pool.GetComponent<Renderer>().sharedMaterial);
            }
        }


        // ---------- hanging bay signs ----------

        void BuildHangingSigns()
        {
            // Swaying signs over the aprons (x +/-8.0, board edge 8.8
            // inside the +/-9.0 frame: clear of the drop columns and
            // above/outside the delivery zones). Pivot groups sit at
            // the soffit so Update's sway swings board + chains together.
            signL = BuildSign(-8.0f, new Color(0.90f, 0.48f, 0.16f), -1f);
            signR = BuildSign(8.0f, new Color(0.24f, 0.55f, 0.90f), 1f);
        }

        Transform BuildSign(float cx, Color accent, float s)
        {
            Transform pivot = Group(s < 0 ? "BF_SignL" : "BF_SignR", 0f);
            pivot.SetParent(nearLayer, false);
            pivot.localPosition = new Vector3(cx, 10.35f, 0.1f);
            foreach (float dx in new[] { -0.62f, 0.62f })
                for (int i = 0; i < 7; i++)
                    Sphere(pivot, "SignChain",
                        new Vector3(dx, -0.14f - i * 0.16f, 0f),
                        new Vector3(0.07f, 0.11f, 0.04f), DarkMetal);
            // Board: dark plate, accent border + stripe, arrow chevrons
            // pointing toward the delivery zone below, bay pips.
            Box(pivot, "SignBoard", new Vector3(0f, -1.62f, 0f),
                new Vector3(1.6f, 0.78f, 0.07f), new Color(0.09f, 0.11f, 0.16f));
            Box(pivot, "SignBorderT", new Vector3(0f, -1.27f, -0.05f),
                new Vector3(1.6f, 0.08f, 0.04f), accent);
            Box(pivot, "SignBorderB", new Vector3(0f, -1.97f, -0.05f),
                new Vector3(1.6f, 0.08f, 0.04f), accent);
            Material chev = BlockFallMaterials.Make(
                new Color(0.82f, 0.80f, 0.70f), 0.3f);
            for (int i = 0; i < 2; i++)
            {
                float x0 = -s * 0.42f + s * i * 0.34f;
                Beam(pivot, "SignChevron", new Vector2(x0, -1.44f),
                    new Vector2(x0 + s * 0.24f, -1.62f), 0.09f, -0.06f, chev);
                Beam(pivot, "SignChevron", new Vector2(x0 + s * 0.24f, -1.62f),
                    new Vector2(x0, -1.80f), 0.09f, -0.06f, chev);
            }
            for (int i = 0; i < 3; i++)
                Sphere(pivot, "SignPip",
                    new Vector3(-s * 0.62f, -1.44f - i * 0.18f, -0.06f),
                    new Vector3(0.09f, 0.09f, 0.04f),
                    BlockFallMaterials.MakeEmissive(accent, accent, 0.9f));
            return pivot;
        }

        // ---------- Optimizer screen ----------

        void BuildOptimizerScreen()
        {
            Material frame = BlockFallMaterials.Make(new Color(0.07f, 0.08f, 0.11f), 0.5f);
            Material rim = BlockFallMaterials.MakeEmissive(
                new Color(0.45f, 0.10f, 0.10f), new Color(0.7f, 0.08f, 0.08f), 0.8f);
            Material eyeWhite = BlockFallMaterials.MakeEmissive(
                new Color(0.84f, 0.80f, 0.76f), new Color(0.72f, 0.66f, 0.60f), 0.7f);
            Material iris = BlockFallMaterials.MakeEmissive(
                new Color(0.82f, 0.10f, 0.10f), new Color(0.95f, 0.08f, 0.08f), 1.25f);
            Material irisRing = BlockFallMaterials.MakeEmissive(
                new Color(0.55f, 0.06f, 0.06f), new Color(0.8f, 0.06f, 0.06f), 1.0f);
            Material pupilMat = BlockFallMaterials.Make(new Color(0.04f, 0.02f, 0.02f), 0.4f);
            Material lidMat = BlockFallMaterials.Make(new Color(0.13f, 0.05f, 0.07f), 0.3f);

            Transform g = Group("BF_OptimizerScreen", 0f);
            g.SetParent(farLayer, false);
            g.localPosition = new Vector3(0f, 6.62f, -0.45f);
            screenGroup = g;

            // Frame, glowing rim, screen with a dark-red vertical
            // gradient (no red halo disc bleeding onto the wall).
            Box(g, "ScreenFrame", Vector3.zero, new Vector3(4.75f, 2.62f, 0.14f), frame);
            Box(g, "ScreenRim", new Vector3(0f, 0f, -0.09f), new Vector3(4.48f, 2.36f, 0.05f), rim);
            for (int i = 0; i < 5; i++)
            {
                float f = i / 4f;
                Color c = Color.Lerp(new Color(0.16f, 0.05f, 0.07f),
                                     new Color(0.07f, 0.03f, 0.05f), f);
                Box(g, "ScreenBand", new Vector3(0f, -0.88f + i * 0.44f, -0.13f),
                    new Vector3(4.3f, 0.46f, 0.04f),
                    BlockFallMaterials.MakeEmissive(c, new Color(0.30f, 0.03f, 0.04f), 0.55f));
            }
            // Corner brackets.
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sy in new[] { -1f, 1f })
                {
                    Box(g, "BracketH", new Vector3(sx * 2.28f, sy * 1.22f, -0.16f),
                        new Vector3(0.42f, 0.09f, 0.04f), rim);
                    Box(g, "BracketV", new Vector3(sx * 2.44f, sy * 1.06f, -0.16f),
                        new Vector3(0.09f, 0.42f, 0.04f), rim);
                }
            // Side data bars (fake telemetry) + status dots.
            System.Random rng = new System.Random(7);
            for (int i = 0; i < 6; i++)
            {
                float w = 0.25f + (float)rng.NextDouble() * 0.5f;
                Material barMat = BlockFallMaterials.MakeTransparent(
                    new Color(0.9f, 0.35f, 0.25f, 0.85f));
                Box(g, "DataBarL", new Vector3(-2.02f + w * 0.5f, 0.78f - i * 0.24f, -0.16f),
                    new Vector3(w, 0.09f, 0.03f), barMat);
                Box(g, "DataBarR", new Vector3(2.02f - w * 0.5f, 0.78f - i * 0.24f, -0.16f),
                    new Vector3(w, 0.09f, 0.03f), barMat);
            }
            for (int i = 0; i < 5; i++)
            {
                Color dc = i == 0 ? new Color(0.9f, 0.15f, 0.12f)
                                   : new Color(0.85f, 0.55f, 0.15f);
                Sphere(g, "StatusDot", new Vector3(-1.9f + i * 0.28f, -1.02f, -0.16f),
                    new Vector3(0.11f, 0.11f, 0.04f),
                    BlockFallMaterials.MakeEmissive(dc, dc, 1.1f));
            }

            // Final-boss silhouette behind the eye: hidden normally,
            // revealed during glitch bursts (system fault) — the
            // Optimizer itself looming on its own screen.
            bossGroup = Group("BossSilhouette", 0f);
            bossGroup.SetParent(g, false);
            bossGroup.localPosition = new Vector3(0f, -0.05f, -0.155f);
            bossMat = BlockFallMaterials.MakeTransparentUnique(
                new Color(0.05f, 0.01f, 0.02f, 0f));
            Sphere(bossGroup, "BossHead", new Vector3(0f, 0.28f, 0f),
                new Vector3(1.55f, 1.45f, 0.08f), bossMat);
            Box(bossGroup, "BossShoulders", new Vector3(0f, -0.72f, 0f),
                new Vector3(3.1f, 0.85f, 0.08f), bossMat);
            foreach (float sx in new[] { -1f, 1f })
            {
                Beam(bossGroup, "BossHorn", new Vector2(sx * 0.62f, 0.82f),
                    new Vector2(sx * 1.05f, 1.28f), 0.13f, 0f, bossMat);
                Beam(bossGroup, "BossJaw", new Vector2(sx * 0.55f, -0.18f),
                    new Vector2(sx * 0.30f, -0.55f), 0.11f, 0f, bossMat);
            }
            bossGroup.localScale = Vector3.one * 0.82f;
            bossGroup.gameObject.SetActive(false);

            // The eye: almond white, ringed iris, tracking pupil, glint.
            // Grouped so glitch/boss reveals can scale it as one.
            eyeGroup = Group("OptimizerEye", 0f);
            eyeGroup.SetParent(g, false);
            eyeGroup.localPosition = new Vector3(0f, 0.10f, -0.18f);
            Sphere(eyeGroup, "EyeWhite", Vector3.zero,
                new Vector3(2.65f, 1.32f, 0.22f), eyeWhite);
            Sphere(eyeGroup, "EyeShade", new Vector3(0f, -0.44f, -0.02f),
                new Vector3(2.3f, 0.5f, 0.1f),
                BlockFallMaterials.MakeTransparent(new Color(0.45f, 0.18f, 0.16f, 0.35f)));
            pupil = Group("Pupil", 0f);
            pupil.SetParent(eyeGroup, false);
            pupil.localPosition = new Vector3(0f, 0f, -0.12f);
            eyeBaseX = 0f;
            eyeBaseY = 0f;
            Sphere(pupil, "IrisRing", Vector3.zero, new Vector3(0.86f, 0.86f, 0.16f), irisRing);
            Sphere(pupil, "Iris", new Vector3(0f, 0f, -0.05f),
                new Vector3(0.68f, 0.68f, 0.16f), iris);
            Sphere(pupil, "PupilCore", new Vector3(0f, 0f, -0.12f),
                new Vector3(0.34f, 0.34f, 0.12f), pupilMat);
            Sphere(pupil, "EyeGlint", new Vector3(-0.14f, 0.16f, -0.20f),
                new Vector3(0.13f, 0.13f, 0.05f),
                BlockFallMaterials.MakeEmissive(new Color(0.92f, 0.90f, 0.88f),
                    new Color(0.9f, 0.88f, 0.85f), 0.9f));
            // Eyelids (scaled by the blink in Update).
            lidTop = Box(eyeGroup, "LidTop", new Vector3(0f, 0.55f, -0.16f),
                new Vector3(2.7f, 0.06f, 0.06f), lidMat);
            lidBottom = Box(eyeGroup, "LidBottom", new Vector3(0f, -0.56f, -0.16f),
                new Vector3(2.7f, 0.04f, 0.06f), lidMat);

            // Scan lines across the whole screen + a brighter sweep line.
            Material scan = BlockFallMaterials.MakeTransparent(
                new Color(0.9f, 0.30f, 0.25f, 0.13f));
            for (int i = 0; i < 11; i++)
                Box(g, "ScanLine", new Vector3(0f, -1.05f + i * 0.21f, -0.38f),
                    new Vector3(4.3f, 0.035f, 0.02f), scan);
            scanSweep = Box(g, "ScanSweep", new Vector3(0f, -0.82f, -0.40f),
                new Vector3(3.4f, 0.06f, 0.02f),
                BlockFallMaterials.MakeEmissive(new Color(0.8f, 0.16f, 0.14f),
                    new Color(0.9f, 0.12f, 0.10f), 1.0f));

            // Status line only, centred and sized to fit inside the
            // screen frame (longest line: OPTIMIZER: WATCHING YOU).
            // Score/gears live in the HUD pill, not on this screen.
            statusMesh = ScreenText(g, "ScreenStatus",
                "OPTIMIZER // SECTOR 7",
                new Vector3(0f, -1.02f, -0.42f), TextAnchor.MiddleCenter,
                new Color(0.90f, 0.42f, 0.34f));
            statusMesh.characterSize = 0.040f;

            // Glitch flash overlay (alpha animated in UpdateScreen).
            glitchOverlayMat = BlockFallMaterials.MakeTransparentUnique(
                new Color(0.95f, 0.25f, 0.20f, 0f));
            Box(g, "GlitchOverlay", new Vector3(0f, 0f, -0.44f),
                new Vector3(4.3f, 2.2f, 0.02f), glitchOverlayMat);
        }

        TextMesh ScreenText(Transform parent, string name, string text,
            Vector3 pos, TextAnchor anchor, Color color)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.fontSize = 64;
            tm.characterSize = 0.058f;
            tm.anchor = anchor;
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
            return tm;
        }

        // ---------- floor + pads ----------

        void BuildFloor()
        {
            // Dark steel/concrete floor band, front lip (y=0.15, the
            // real ground line) to back wall base. No painted guides:
            // the old converging lane lines, centre dashes and yellow
            // walkway lines read as stray dashed verticals, and the
            // segmented front edge plates as a dashed light band, so
            // detail comes from the material itself — gradient
            // concrete strips, dark expansion joints, riveted steel
            // plates, worn stains and a continuous dark front edge.
            // Slabs/joints/plates sit behind the pads (pad fill z=0,
            // floor detail z>=0.03) so pads occlude what is under them.
            int strips = 5;
            for (int i = 0; i < strips; i++)
            {
                float f = i / (float)(strips - 1); // 0 front, 1 back
                float h = (BackFloorY + 0.08f - FrontLipY) / strips;
                Color c = Color.Lerp(FloorFront, FloorBack, f);
                Box(floorLayer, "FloorStrip",
                    new Vector3(0f, FrontLipY + h * (i + 0.5f), 0.15f),
                    new Vector3(23.5f, h + 0.02f, 0.1f), c);
                // Concrete slab segments over the strip: alternating
                // tone, hairline gaps showing the darker strip below.
                float slabW = 2.35f;
                for (int seg = -5; seg < 5; seg++)
                {
                    float tone = ((seg + i) & 1) == 0 ? 1.10f : 0.88f;
                    Color slabColor = BlockFallMaterials.Shade(c, tone);
                    Box(floorLayer, "FloorSlab",
                        new Vector3((seg + 0.5f) * slabW,
                                    FrontLipY + h * (i + 0.5f), 0.10f),
                        new Vector3(slabW - 0.045f, h - 0.025f, 0.05f),
                        BlockFallMaterials.MakeTextured("floor_concrete",
                            slabColor, slabColor, 0.35f));
                }
            }
            // Dark shadow line where floor meets the back wall (was a
            // pale edge band).
            Box(floorLayer, "FloorBackEdge", new Vector3(0f, BackFloorY + 0.03f, 0.05f),
                new Vector3(BackWallHalf * 2f + 0.6f, 0.07f, 0.05f), Seam);
            // Contact-shadow strip under the whole drop zone, where
            // the stacks ground.
            Sphere(floorLayer, "DropZoneContactShadow",
                new Vector3(0.12f, FrontLipY + 0.05f, -0.02f),
                new Vector3(dropZoneHalfWidth * 2f + 0.7f, 0.34f, 0.05f),
                BlockFallMaterials.MakeTransparent(new Color(0.01f, 0.02f, 0.04f, 0.20f)));

            // Expansion joints across the band.
            Material jointMat = BlockFallMaterials.MakeTransparent(
                new Color(0.02f, 0.03f, 0.05f, 0.55f));
            foreach (float jy in new[] { 0.42f, 0.72f, 0.98f })
                Box(floorLayer, "FloorJoint", new Vector3(0f, jy, 0.06f),
                    new Vector3(23.5f, 0.035f, 0.03f), jointMat);

            // Riveted steel plates in offset rows (smaller toward the
            // back wall, floor perspective), alternating two dark
            // steel tones. Behind the pads, so no plate crosses a pad.
            Material plateA = BlockFallMaterials.Make(
                new Color(0.14f, 0.17f, 0.22f), 0.4f);
            Material plateB = BlockFallMaterials.Make(
                new Color(0.11f, 0.13f, 0.18f), 0.4f);
            float[] plateRowsY = { 0.33f, 0.60f, 0.87f };
            float[] plateRowsH = { 0.17f, 0.14f, 0.11f };
            for (int row = 0; row < plateRowsY.Length; row++)
            {
                float offset = (row & 1) == 0 ? 0f : 0.95f;
                for (int i = -6; i <= 6; i++)
                {
                    float px = i * 1.90f + offset;
                    if (Mathf.Abs(px) > 11.2f) continue;
                    Box(floorLayer, "FloorPlate",
                        new Vector3(px, plateRowsY[row], 0.06f),
                        new Vector3(1.72f, plateRowsH[row], 0.03f),
                        ((i + row) & 1) == 0 ? plateA : plateB);
                    foreach (float dx in new[] { -0.74f, 0.74f })
                        Sphere(floorLayer, "FloorPlateRivet",
                            new Vector3(px + dx, plateRowsY[row], 0.03f),
                            new Vector3(0.045f, 0.045f, 0.03f), DarkMetal);
                }
            }
            // Worn dark stains on the concrete (deterministic spots).
            Material stainMat = BlockFallMaterials.MakeTransparent(
                new Color(0.02f, 0.03f, 0.04f, 0.20f));
            foreach (Vector2 sp in new[]
            {
                new Vector2(-8.4f, 0.48f), new Vector2(-4.2f, 0.80f),
                new Vector2(-1.3f, 0.38f), new Vector2(1.8f, 0.74f),
                new Vector2(4.6f, 0.44f), new Vector2(8.5f, 0.52f),
            })
                Sphere(floorLayer, "FloorStain",
                    new Vector3(sp.x, sp.y, 0.04f),
                    new Vector3(1.15f, 0.20f, 0.03f), stainMat);

            // Front lip: dark band + worn ochre hazard stripes
            // (front-facing, rotation around Z where the camera sees
            // it), dimmed so the lip is not a light band.
            Box(floorLayer, "FloorLip", new Vector3(0f, FrontLipY - 0.14f, -0.05f),
                new Vector3(23.5f, 0.30f, 0.12f), new Color(0.06f, 0.07f, 0.10f));
            // Single worn ochre wear line, no diamond/hazard row.
            Box(floorLayer, "FloorWearLine", new Vector3(0f, FrontLipY - 0.03f, -0.14f),
                new Vector3(23.5f, 0.035f, 0.03f), new Color(0.42f, 0.30f, 0.10f));
            // Continuous dark steel front edge with rivets and dark
            // joint ticks — one solid edge, no segmented light plates.
            Color edgeSteelColor = new Color(0.11f, 0.14f, 0.18f);
            Box(floorLayer, "FloorEdgeSteel",
                new Vector3(0f, FrontLipY + 0.005f, -0.10f),
                new Vector3(23.5f, 0.055f, 0.06f),
                BlockFallMaterials.MakeTextured("steel_diamond",
                    edgeSteelColor, edgeSteelColor, 0.35f, 16f, 1f));
            for (int i = -12; i <= 12; i++)
            {
                Sphere(floorLayer, "FloorEdgeSteelRivet",
                    new Vector3(i * 0.95f, FrontLipY + 0.005f, -0.14f),
                    new Vector3(0.04f, 0.04f, 0.03f), DarkMetal);
                Box(floorLayer, "FloorEdgeJoint",
                    new Vector3(i * 0.95f + 0.475f, FrontLipY + 0.005f, -0.13f),
                    new Vector3(0.03f, 0.055f, 0.03f), Seam);
            }
        }

        void BuildZonePad(float cx, Color color, string name)
        {
            // Flat dark steel delivery plate with a thin coloured
            // front edge only. No trapezoid fill/chevrons: they read
            // as a stray blue artifact under Bolts.
            Box(floorLayer, name + "Plate", new Vector3(cx, 0.30f, 0.02f),
                new Vector3(zoneWidth, 0.28f, 0.05f),
                BlockFallMaterials.Make(new Color(0.10f,0.12f,0.16f),0.4f));
            Box(floorLayer, name + "EdgeFront", new Vector3(cx, FrontLipY + 0.04f, -0.06f),
                new Vector3(zoneWidth, 0.07f, 0.05f),
                BlockFallMaterials.MakeEmissive(BlockFallMaterials.Shade(color,0.9f), color, 0.9f));
        }

        // ---------- atmosphere: dust, foreground ----------


        // Extra background detail: wall panel seams, vents, pipes,
        // hazard stripes and stencilled bay numbers on the back wall
        // so the warehouse reads built, not flat.
        void BuildWallDetail()
        {
            Material seam = BlockFallMaterials.Make(new Color(0.16f,0.19f,0.24f),0.3f);
            Material pipe = BlockFallMaterials.Make(new Color(0.35f,0.40f,0.47f),0.6f);
            Material vent = BlockFallMaterials.Make(new Color(0.22f,0.26f,0.32f),0.4f);
            Material stripe = BlockFallMaterials.MakeEmissive(new Color(0.95f,0.72f,0.12f),new Color(0.6f,0.42f,0.05f),0.5f);
            for (int i=-4;i<=4;i++)
                Box(farLayer,"WallSeam",new Vector3(i*2.1f,4.6f,-0.32f),new Vector3(0.06f,9.2f,0.05f),seam);
            foreach (float y in new[]{2.4f,6.8f})
                Box(farLayer,"WallRail",new Vector3(0f,y,-0.32f),new Vector3(19f,0.08f,0.05f),seam);
            foreach (float x in new[]{-6.3f,-2.1f,2.1f,6.3f})
            {
                Box(farLayer,"Vent",new Vector3(x,7.9f,-0.34f),new Vector3(1.3f,0.8f,0.08f),vent);
                for(int i=0;i<4;i++)
                    Box(farLayer,"VentSlat",new Vector3(x,7.68f+i*0.16f,-0.40f),new Vector3(1.15f,0.05f,0.04f),seam);
            }
            foreach (float y in new[]{8.55f,8.85f})
            {
                Transform p=Cylinder(farLayer,"WallPipe",new Vector3(0f,y,-0.38f),new Vector3(0.16f,9.5f,0.16f),pipe);
                p.rotation=Quaternion.Euler(0f,0f,90f);
            }
            for(int i=0;i<12;i++)
            {
                Transform h=Box(farLayer,"HazardStripe",new Vector3(-5.8f+i*1.05f,1.05f,-0.34f),new Vector3(0.55f,0.16f,0.04f),stripe);
                h.rotation=Quaternion.Euler(0f,0f,35f);
            }
        }

        void BuildDust()
        {
            Material dustMat = BlockFallMaterials.MakeTransparent(
                new Color(0.85f, 0.90f, 0.97f, 0.08f));
            System.Random rng = new System.Random(99);
            int n = 30;
            dust = new Transform[n];
            dustBase = new Vector3[n];
            dustPhase = new float[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 pos = new Vector3(
                    -8.8f + (float)rng.NextDouble() * 17.6f,
                    1.6f + (float)rng.NextDouble() * 7.8f,
                    -1.2f + (float)rng.NextDouble() * 0.8f);
                float sz = 0.025f + (float)rng.NextDouble() * 0.035f;
                dust[i] = Sphere(midLayer, "DustMote", pos,
                    new Vector3(sz, sz, sz), dustMat);
                dustBase[i] = pos;
                dustPhase[i] = (float)rng.NextDouble() * 6.28f;
            }
        }


        // ---------- Optimizer screen: live values, glitch, boss ----------

        void UpdateScreen()
        {
            if (screenGroup == null) return;
            // Scan sweep drifts up the screen, wraps.
            if (scanSweep != null)
            {
                Vector3 sp = scanSweep.localPosition;
                sp.y += Time.deltaTime * 0.55f;
                if (sp.y > 1.05f) sp.y = -1.05f;
                scanSweep.localPosition = sp;
            }

            // Random short glitch bursts; rarer longer boss reveal.
            glitchTimer -= Time.deltaTime;
            if (glitchTimer <= 0f && glitchLeft <= 0f && bossLeft <= 0f)
            {
                glitchLeft = 0.22f + Random.value * 0.30f;
                glitchTimer = 2.6f + Random.value * 3.8f;
                glitchWordIx = Random.Range(0, glitchWords.Length);
            }
            bossTimer -= Time.deltaTime;
            if (bossTimer <= 0f && bossLeft <= 0f)
            {
                bossLeft = 1.7f;
                bossTimer = 16f + Random.value * 14f;
                if (bossGroup != null) bossGroup.gameObject.SetActive(true);
            }

            float glitch = 0f, boss = 0f;
            if (glitchLeft > 0f) { glitchLeft -= Time.deltaTime; glitch = 1f; }
            if (bossLeft > 0f)
            {
                bossLeft -= Time.deltaTime;
                // Ease in/out over the reveal.
                float t = 1f - Mathf.Clamp01(bossLeft / 1.7f);
                boss = Mathf.Sin(t * Mathf.PI);
                if (bossLeft <= 0f && bossGroup != null)
                    bossGroup.gameObject.SetActive(false);
            }

            // Screen jitter/squash + red flash while faulting.
            float amp = glitch * 0.055f + boss * 0.03f;
            screenGroup.localPosition = new Vector3(
                amp > 0f ? (Random.value - 0.5f) * 2f * amp : 0f,
                6.62f + (amp > 0f ? (Random.value - 0.5f) * amp : 0f),
                -0.45f);
            screenGroup.localScale = new Vector3(
                1f + (glitch > 0f ? (Random.value - 0.5f) * 0.05f : 0f),
                1f - glitch * 0.04f, 1f);
            if (glitchOverlayMat != null)
                SetMatColor(glitchOverlayMat, new Color(0.95f, 0.25f, 0.20f,
                    glitch * (0.10f + Random.value * 0.16f) + boss * 0.10f));
            if (eyeGroup != null)
                eyeGroup.localScale = Vector3.one *
                    (1f + boss * 0.38f + glitch * 0.06f);
            if (bossGroup != null && bossGroup.gameObject.activeSelf)
            {
                bossGroup.localScale = Vector3.one * (0.82f + boss * 0.30f);
                if (bossMat != null)
                    SetMatColor(bossMat,
                        new Color(0.05f, 0.01f, 0.02f, boss * 0.92f));
            }
            if (statusMesh != null)
            {
                string want = boss > 0.25f ? "OPTIMIZER: WATCHING YOU"
                    : glitch > 0f ? glitchWords[glitchWordIx]
                    : "OPTIMIZER // SECTOR 7";
                if (statusMesh.text != want) statusMesh.text = want;
            }
        }

        // ---------- day/night: stage starts night, ends day ----------

        void BuildNightWash()
        {
            // Subtle blue wash over the background only (z=1.0, behind
            // gameplay at z<=0). Fades out as dawn breaks; never yellow.
            nightWashMat = BlockFallMaterials.MakeTransparentUnique(
                new Color(0.05f, 0.09f, 0.20f, 0.22f));
            Box(transform, "NightWash", new Vector3(0f, 4.9f, 1.0f),
                new Vector3(26f, 13f, 0.05f), nightWashMat);
        }

        void UpdateDayNight()
        {
            GameManager gm = GameManager.Instance;
            float target = gm != null ? gm.StageProgress : 0f;
            // Smooth, wrapping day->night when a new stage begins.
            float diff = target - day01;
            if (diff < -0.5f) diff += 1f;
            day01 = Mathf.Repeat(
                day01 + Mathf.Clamp(diff, -Time.deltaTime * 0.25f,
                                    Time.deltaTime * 0.25f), 1f);
            float d = Mathf.SmoothStep(0f, 1f, day01);
            // Stage up: fade day back to night over ~2.5s instead of
            // popping (new stage starts at night again).
            if (prevStageProgress > 0.8f && target < 0.2f && wrapFrom < 0f)
            { wrapFrom = d; wrapT = 0f; }
            prevStageProgress = target;
            if (wrapFrom >= 0f)
            {
                wrapT += Time.deltaTime / 2.5f;
                d = Mathf.Lerp(wrapFrom, d, Mathf.SmoothStep(0f, 1f,
                    Mathf.Clamp01(wrapT)));
                if (wrapT >= 1f) wrapFrom = -1f;
            }
            // Dawn warmth peaks mid-transition.
            float dawn = Mathf.Sin(d * Mathf.PI);

            for (int i = 0; i < skyMats.Count; i++)
            {
                float f = skyMats.Count > 1 ? i / (float)(skyMats.Count - 1) : 0f;
                Color night = Color.Lerp(new Color(0.05f, 0.08f, 0.16f),
                                         new Color(0.03f, 0.05f, 0.11f), f);
                Color day = Color.Lerp(new Color(0.45f, 0.62f, 0.78f),
                                       new Color(0.62f, 0.76f, 0.88f), f);
                Color c = Color.Lerp(night, day, d);
                c = Color.Lerp(c, new Color(0.85f, 0.55f, 0.32f), dawn * 0.35f);
                SetMatColor(skyMats[i], c);
            }
            Color win = Color.Lerp(new Color(0.10f, 0.16f, 0.28f),
                                   new Color(0.62f, 0.78f, 0.90f), d);
            win = Color.Lerp(win, new Color(0.92f, 0.62f, 0.36f), dawn * 0.30f);
            foreach (Material m in windowMats) SetMatColor(m, win);

            // Ceiling lamps carry the night, fade back by day.
            // One lamp occasionally flickers (faulty tube).
            lampFlickerTimer -= Time.deltaTime;
            if (lampFlickerTimer <= 0f && lampFlickerLeft <= 0f)
            {
                lampFlickerLeft = 0.35f + Random.value * 0.4f;
                lampFlickerTimer = 5f + Random.value * 7f;
                lampFlickerIx = lampBulbMats.Count > 0
                    ? Random.Range(0, lampBulbMats.Count) : 0;
            }
            float flick = 1f;
            if (lampFlickerLeft > 0f)
            {
                lampFlickerLeft -= Time.deltaTime;
                flick = Random.value < 0.45f ? 0.25f : 1f;
            }
            float lamp = Mathf.Lerp(1f, 0.35f, d);
            for (int i = 0; i < lampBulbMats.Count; i++)
            {
                float k = lamp * (i == lampFlickerIx ? flick : 1f);
                SetMatColor(lampBulbMats[i], Color.Lerp(
                    new Color(0.45f, 0.40f, 0.32f),
                    new Color(0.98f, 0.86f, 0.58f), k));
            }
            for (int i = 0; i < coneMats.Count; i++)
            {
                // Cones stored 4 segments per lamp, alpha baked in tag
                // order; scale by lamp strength of its lamp.
                int lampIx = i / 4;
                float k = lamp * (lampIx == lampFlickerIx ? flick : 1f);
                float baseA = coneBaseAlpha[i % 4];
                SetMatColor(coneMats[i],
                    new Color(0.98f, 0.88f, 0.62f, baseA * k));
            }
            for (int i = 0; i < poolMats.Count; i++)
            {
                float k = lamp * (i == lampFlickerIx ? flick : 1f);
                SetMatColor(poolMats[i],
                    new Color(0.95f, 0.86f, 0.60f, 0.11f * k));
            }
            if (nightWashMat != null)
            {
                Color wash = Color.Lerp(new Color(0.05f, 0.09f, 0.20f),
                                        new Color(0.55f, 0.32f, 0.16f),
                                        dawn * 0.5f);
                wash.a = Mathf.Lerp(0.22f, 0f, d);
                SetMatColor(nightWashMat, wash);
            }
            UpdateConeDust(lamp);
        }

        // ---------- volumetric ceiling light cones + dust ----------

        static readonly float[] coneBaseAlpha = { 0.10f, 0.075f, 0.05f, 0.03f };

        void BuildLightCone(float lx)
        {
            // Four stacked frustums, apex at the bulb widening to the
            // floor, alpha fading downward — fake volumetrics that
            // read as light through dusty air, strongest at night.
            float topY = 8.58f, botY = 0.55f;
            float topR = 0.20f, botR = 2.05f;
            for (int seg = 0; seg < 4; seg++)
            {
                float f0 = seg / 4f, f1 = (seg + 1) / 4f;
                Material mat = BlockFallMaterials.MakeTransparentUnique(
                    new Color(0.98f, 0.88f, 0.62f, coneBaseAlpha[seg]));
                coneMats.Add(mat);
                GameObject go = new GameObject("LightCone");
                go.transform.SetParent(nearLayer, false);
                go.transform.localPosition = new Vector3(lx, 0f, 0.30f);
                MeshFilter mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = FrustumMesh(
                    Mathf.Lerp(topY, botY, f0), Mathf.Lerp(topR, botR, f0),
                    Mathf.Lerp(topY, botY, f1), Mathf.Lerp(topR, botR, f1));
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
        }

        static Mesh FrustumMesh(float y0, float r0, float y1, float r1)
        {
            const int seg = 24;
            Vector3[] verts = new Vector3[(seg + 1) * 2];
            int[] tris = new int[seg * 6];
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                float cx = Mathf.Cos(a), cz = Mathf.Sin(a);
                verts[i * 2] = new Vector3(cx * r0, y0, cz * r0);
                verts[i * 2 + 1] = new Vector3(cx * r1, y1, cz * r1);
            }
            for (int i = 0; i < seg; i++)
            {
                int v = i * 2, t = i * 6;
                tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2;
                tris[t + 3] = v + 1; tris[t + 4] = v + 3; tris[t + 5] = v + 2;
            }
            Mesh mesh = new Mesh();
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        void BuildConeDust()
        {
            // Brighter motes drifting down inside the light cones.
            Material mat = BlockFallMaterials.MakeTransparent(
                new Color(0.98f, 0.92f, 0.75f, 0.35f));
            System.Random rng = new System.Random(4242);
            float[] lamps = { -6.6f, 0f, 6.6f };
            int n = 42;
            coneDust = new Transform[n];
            coneDustBase = new Vector3[n];
            coneDustPhase = new float[n];
            for (int i = 0; i < n; i++)
            {
                float lx = lamps[i % lamps.Length];
                float y = 1.0f + (float)rng.NextDouble() * 7.2f;
                float r = Mathf.Lerp(2.0f, 0.25f, (y - 0.55f) / 8.0f)
                    * (float)rng.NextDouble();
                float a = (float)rng.NextDouble() * 6.28f;
                Vector3 pos = new Vector3(lx + Mathf.Cos(a) * r, y,
                    0.30f + Mathf.Sin(a) * r * 0.4f);
                float sz = 0.03f + (float)rng.NextDouble() * 0.04f;
                coneDust[i] = Sphere(nearLayer, "ConeDust", pos,
                    new Vector3(sz, sz, sz), mat);
                coneDustBase[i] = pos;
                coneDustPhase[i] = (float)rng.NextDouble() * 6.28f;
            }
        }

        void UpdateConeDust(float lamp)
        {
            if (coneDust == null) return;
            float t = Time.time;
            for (int i = 0; i < coneDust.Length; i++)
            {
                Vector3 b = coneDustBase[i];
                float fall = Mathf.Repeat(t * 0.07f + coneDustPhase[i], 7.2f);
                coneDust[i].localPosition = new Vector3(
                    b.x + Mathf.Sin(t * 0.35f + coneDustPhase[i]) * 0.16f,
                    8.2f - fall, b.z);
                coneDust[i].gameObject.SetActive(lamp > 0.45f);
            }
        }

        static Material UniqueMat(Transform t)
        {
            Renderer r = t.GetComponent<Renderer>();
            Material m = new Material(r.sharedMaterial);
            r.sharedMaterial = m;
            return m;
        }

        static void SetMatColor(Material m, Color c)
        {
            if (m == null) return;
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        // ---------- primitive helpers ----------

        Transform Group(string name, float z)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, z);
            return go.transform;
        }

        /// <summary>Thin box stretched between two picture-plane points —
        /// the workhorse for every converging/perspective line.</summary>
        Transform Beam(Transform parent, string name, Vector2 a, Vector2 b,
                       float thickness, float z, Color color)
        {
            return Beam(parent, name, a, b, thickness, z,
                BlockFallMaterials.Make(color, 0.3f));
        }

        Transform Beam(Transform parent, string name, Vector2 a, Vector2 b,
                       float thickness, float z, Material mat)
        {
            Vector2 mid = (a + b) * 0.5f;
            float len = Vector2.Distance(a, b);
            Transform t = Box(parent, name, new Vector3(mid.x, mid.y, z),
                new Vector3(len, thickness, 0.06f), mat);
            t.localRotation = Quaternion.Euler(0f, 0f,
                Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg);
            return t;
        }

        Transform Box(Transform parent, string name, Vector3 pos, Vector3 scale, Color color)
        {
            return Box(parent, name, pos, scale, BlockFallMaterials.Make(color, 0.3f));
        }

        Transform Box(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            return Prim(PrimitiveType.Cube, parent, name, pos, scale, mat);
        }

        Transform Sphere(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            return Prim(PrimitiveType.Sphere, parent, name, pos, scale, mat);
        }

        Transform Sphere(Transform parent, string name, Vector3 pos, Vector3 scale, Color color)
        {
            return Prim(PrimitiveType.Sphere, parent, name, pos, scale,
                BlockFallMaterials.Make(color, 0.3f));
        }

        // Cylinder axis is Y; rotZ=90 lays it horizontal, rotX=90 faces camera.
        Transform Cylinder(Transform parent, string name, Vector3 pos, Vector3 scale,
                           Material mat, float rotZ = 0f, float rotX = 0f)
        {
            Transform t = Prim(PrimitiveType.Cylinder, parent, name, pos, scale, mat);
            t.localRotation = Quaternion.Euler(rotX, 0f, rotZ);
            return t;
        }

        Transform Cylinder(Transform parent, string name, Vector3 pos, Vector3 scale,
                           Color color, float rotZ = 0f, float rotX = 0f)
        {
            return Cylinder(parent, name, pos, scale,
                BlockFallMaterials.Make(color, 0.35f), rotZ, rotX);
        }

        Transform Prim(PrimitiveType type, Transform parent, string name,
                       Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            Collider col = go.GetComponent<Collider>();
            if (col != null) { col.enabled = false; Destroy(col); }
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }
    }
}
