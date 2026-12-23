using BlockFall.Character;
using UnityEngine;

namespace BlockFall.Environment
{

    /// <summary>
    /// Layered side-view warehouse built from primitives at runtime.
    ///
    /// The camera is orthographic, so depth is faked in the picture plane
    /// (2.5D): the back wall is NARROWER than the screen (x +/-5.6 of a
    /// +/-8 design rect), pallet racking recedes along both side walls
    /// with shrinking uprights and converging orange beams, and the floor
    /// is a perspective band whose lane lines converge from the front lip
    /// (y=0.15, the real ground line) to the back wall base (y=1.22).
    /// Gameplay (z=0) always sits in front of the floor band/pads
    /// (z=1.6), racking (z=4) and back wall (z=6); a dark foreground
    /// silhouette layer (z=-2.2) and vignette strips (z=-3) frame it.
    ///
    /// Also: gradient-banded back wall with panel seams, high windows
    /// with mullions + low-alpha light shafts + floor light pools,
    /// hanging lamps with layered glow discs and light cones, ceiling
    /// conveyor rail with rollers, trapezoid delivery pads (left warm
    /// orange/Rusty, right blue/Bolts at x=+/-6.3), drifting dust motes,
    /// and a big back-wall screen where The Optimizer's red eye tracks
    /// the player and blinks. Subtle parallax by player X (floor/pads
    /// stay locked to the gameplay grid). Toggle with `enabled` /
    /// SetVisible. Attach to an empty GameObject (BF_Background).
    ///
    /// All colours are unlit and capped below white (see
    /// BlockFallMaterials) so nothing blows out.
    /// </summary>
    public class WarehouseBackground : MonoBehaviour
    {
        [Header("Layout (match GridManager)")]
        public float dropZoneHalfWidth = 4.8f;   // 8 cols x 1.2 / 2
        public float zoneCenterX = 6.3f;
        public float zoneWidth = 2.2f;
        public bool showZonePads = true;
        public bool showOptimizerEye = true;

        // Picture-plane perspective anchors.
        const float FrontLipY = 0.15f;   // real ground top / front floor edge
        const float BackFloorY = 1.22f;  // where floor meets back wall
        const float BackWallHalf = 5.6f; // back wall half-width (< screen 8)
        const float BackCeilY = 8.7f;    // where side walls meet ceiling

        Transform farLayer, midLayer, nearLayer, floorLayer, foreLayer;
        Transform pupil, lidTop, lidBottom;
        Transform player;
        float eyeBaseX, eyeBaseY;
        float blinkTimer = 2.6f;
        float blinkPhase = -1f; // <0 idle, 0..1 closing/opening
        Transform[] dust;
        Vector3[] dustBase;
        float[] dustPhase;

        // Muted blue-grey warehouse palette (all channels well under 1).
        static readonly Color WallLow = new Color(0.09f, 0.12f, 0.17f);
        static readonly Color WallHigh = new Color(0.21f, 0.26f, 0.35f);
        static readonly Color Seam = new Color(0.07f, 0.09f, 0.13f);
        static readonly Color Girder = new Color(0.16f, 0.20f, 0.27f);
        static readonly Color SideWall = new Color(0.11f, 0.14f, 0.20f);
        static readonly Color UprightNear = new Color(0.13f, 0.22f, 0.38f);
        static readonly Color UprightFar = new Color(0.24f, 0.33f, 0.46f);
        static readonly Color BeamNear = new Color(0.62f, 0.32f, 0.12f);
        static readonly Color BeamFar = new Color(0.55f, 0.36f, 0.24f);
        static readonly Color FloorBack = new Color(0.23f, 0.27f, 0.34f);
        static readonly Color FloorFront = new Color(0.13f, 0.15f, 0.19f);
        static readonly Color Stripe = new Color(0.82f, 0.62f, 0.12f);
        static readonly Color Lane = new Color(0.50f, 0.62f, 0.72f, 0.50f);
        static readonly Color DarkMetal = new Color(0.16f, 0.19f, 0.24f);
        static readonly Color Silhouette = new Color(0.04f, 0.05f, 0.08f);

        void Awake() { Build(); }

        void Start()
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
        }

        public void SetVisible(bool visible) { gameObject.SetActive(visible); }

        void Update()
        {
            float px = player != null ? player.position.x : 0f;
            float py = player != null ? player.position.y : 1f;
            // Gentle parallax: far layers drift least, foreground most.
            // Floor/pads (floorLayer) and conveyor/lamps (nearLayer) are
            // locked to gameplay, so they do not move.
            if (farLayer != null) farLayer.localPosition = new Vector3(-px * 0.015f, 0f, 6f);
            if (midLayer != null) midLayer.localPosition = new Vector3(-px * 0.03f, 0f, 4f);
            if (foreLayer != null) foreLayer.localPosition = new Vector3(-px * 0.08f, 0f, -2.2f);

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
            lidTop.localPosition = new Vector3(0f, 0.68f - h * 0.5f, -0.34f);
            lidBottom.localScale = new Vector3(2.7f, h * 0.7f, 0.06f);
            lidBottom.localPosition = new Vector3(0f, -0.48f + h * 0.35f, -0.34f);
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

            BuildBackWall();
            BuildSideWallsAndRacking();
            if (showOptimizerEye) BuildOptimizerScreen();
            BuildWindowsAndShafts();
            BuildCeilingAndConveyor();
            BuildLamps();
            BuildFloor();
            if (showZonePads)
            {
                BuildZonePad(-zoneCenterX, new Color(0.90f, 0.48f, 0.16f), "RustyPad");
                BuildZonePad(zoneCenterX, new Color(0.24f, 0.55f, 0.90f), "BoltsPad");
            }
            BuildDust();
            BuildForeground();
            BuildVignette();
        }

        // ---------- back wall ----------

        void BuildBackWall()
        {
            // Gradient-feel wall: horizontal bands, hazy lighter up high
            // (window light), darker toward the floor. Wider than the
            // visible back rect so parallax never shows an edge.
            int bands = 8;
            float y0 = 0.7f, y1 = 9.9f;
            for (int i = 0; i < bands; i++)
            {
                float f = i / (float)(bands - 1);
                float h = (y1 - y0) / bands;
                Color c = Color.Lerp(WallLow, WallHigh, f * f);
                Box(farLayer, "WallBand", new Vector3(0f, y0 + h * (i + 0.5f), 0f),
                    new Vector3(BackWallHalf * 2f + 1.6f, h + 0.02f, 0.2f), c);
            }
            // Vertical panel seams + horizontal girders with rivet dots.
            for (int i = -4; i <= 4; i++)
                Box(farLayer, "WallSeam", new Vector3(i * 1.4f, 5.1f, -0.13f),
                    new Vector3(0.05f, 8.6f, 0.04f), Seam);
            foreach (float gy in new[] { 2.35f, 5.05f, BackCeilY })
            {
                Box(farLayer, "Girder", new Vector3(0f, gy, -0.16f),
                    new Vector3(BackWallHalf * 2f + 0.8f, 0.16f, 0.08f), Girder);
                Box(farLayer, "GirderLip", new Vector3(0f, gy - 0.11f, -0.18f),
                    new Vector3(BackWallHalf * 2f + 0.8f, 0.05f, 0.06f), Seam);
                for (int i = -7; i <= 7; i++)
                    Sphere(farLayer, "Rivet", new Vector3(i * 0.78f, gy, -0.22f),
                        new Vector3(0.055f, 0.055f, 0.03f), DarkMetal);
            }
            // Corner columns where back wall meets side walls (depth cue).
            foreach (float s in new[] { -1f, 1f })
            {
                Box(farLayer, "CornerColumn", new Vector3(s * BackWallHalf, 4.95f, -0.2f),
                    new Vector3(0.34f, 7.6f, 0.3f), new Color(0.14f, 0.18f, 0.25f));
                Box(farLayer, "CornerStripe", new Vector3(s * (BackWallHalf - 0.22f), 4.95f, -0.28f),
                    new Vector3(0.07f, 7.6f, 0.05f), Stripe);
            }
            // Low wall vents + conduit pipes + warning plates, both sides.
            foreach (float s in new[] { -1f, 1f })
            {
                for (int i = 0; i < 5; i++)
                    Box(farLayer, "VentSlat", new Vector3(s * 4.55f, 1.75f + i * 0.14f, -0.16f),
                        new Vector3(1.15f, 0.07f, 0.05f), Seam);
                Box(farLayer, "VentFrame", new Vector3(s * 4.55f, 2.03f, -0.12f),
                    new Vector3(1.3f, 0.85f, 0.04f), Girder);
                // Re-draw slats in front of frame centre (frame is a plate).
                for (int i = 0; i < 5; i++)
                    Box(farLayer, "VentSlatF", new Vector3(s * 4.55f, 1.75f + i * 0.14f, -0.18f),
                        new Vector3(1.15f, 0.07f, 0.05f), Seam);
                Cylinder(farLayer, "PipeH", new Vector3(s * 4.3f, 3.35f, -0.22f),
                    new Vector3(0.13f, 1.35f, 0.13f), DarkMetal, 90f);
                Cylinder(farLayer, "PipeV", new Vector3(s * 5.15f, 2.6f, -0.22f),
                    new Vector3(0.13f, 0.8f, 0.13f), DarkMetal, 0f);
                // Warning plate: yellow square, black diagonal.
                Box(farLayer, "WarnPlate", new Vector3(s * 3.55f, 3.3f, -0.18f),
                    new Vector3(0.52f, 0.52f, 0.04f), Stripe);
                Transform diag = Box(farLayer, "WarnDiag", new Vector3(s * 3.55f, 3.3f, -0.22f),
                    new Vector3(0.62f, 0.13f, 0.03f), Seam);
                diag.localRotation = Quaternion.Euler(0f, 0f, s * 45f);
            }
            // Hanging bay banners flanking the screen + mid-wall panel
            // insets + crate silhouettes along the back wall base, so the
            // wall between screen and floor is not empty.
            foreach (float s in new[] { -1f, 1f })
            {
                Box(farLayer, "Banner", new Vector3(s * 2.92f, 6.35f, -0.20f),
                    new Vector3(0.58f, 3.1f, 0.05f), new Color(0.10f, 0.28f, 0.32f));
                Box(farLayer, "BannerStripe", new Vector3(s * 2.92f, 7.72f, -0.24f),
                    new Vector3(0.58f, 0.16f, 0.04f), Stripe);
                Box(farLayer, "BannerStripeB", new Vector3(s * 2.92f, 4.98f, -0.24f),
                    new Vector3(0.58f, 0.16f, 0.04f), BeamNear);
                for (int i = 0; i < 3; i++)
                {
                    float cy = 7.05f - i * 0.62f;
                    Beam(farLayer, "BannerChev", new Vector2(s * 2.92f - 0.17f, cy + 0.14f),
                        new Vector2(s * 2.92f, cy - 0.10f), 0.09f, -0.25f,
                        BlockFallMaterials.Make(new Color(0.78f, 0.72f, 0.58f), 0.3f));
                    Beam(farLayer, "BannerChev", new Vector2(s * 2.92f, cy - 0.10f),
                        new Vector2(s * 2.92f + 0.17f, cy + 0.14f), 0.09f, -0.25f,
                        BlockFallMaterials.Make(new Color(0.78f, 0.72f, 0.58f), 0.3f));
                }
                // Panel inset frame, mid-wall.
                Box(farLayer, "PanelInset", new Vector3(s * 4.35f, 4.35f, -0.10f),
                    new Vector3(1.7f, 1.5f, 0.04f),
                    BlockFallMaterials.Shade(WallHigh, 0.82f));
                Box(farLayer, "PanelInsetInner", new Vector3(s * 4.35f, 4.35f, -0.14f),
                    new Vector3(1.45f, 1.25f, 0.04f),
                    BlockFallMaterials.Shade(WallLow, 1.25f));
                // Back-base crates (floor band occludes their feet).
                System.Random brng = new System.Random(s < 0 ? 5 : 9);
                for (int i = 0; i < 3; i++)
                {
                    float cw = 0.75f + (float)brng.NextDouble() * 0.35f;
                    float ch = 0.65f + (float)brng.NextDouble() * 0.55f;
                    float cx = s * (3.55f + i * 0.85f);
                    Color cc = Color.Lerp(new Color(0.30f, 0.26f, 0.20f),
                        new Color(0.24f, 0.30f, 0.38f), (float)brng.NextDouble());
                    Box(farLayer, "BackCrate", new Vector3(cx, BackFloorY + ch * 0.5f, -0.15f),
                        new Vector3(cw, ch, 0.4f), cc);
                    Box(farLayer, "BackCrateTop",
                        new Vector3(cx, BackFloorY + ch - 0.04f, -0.37f),
                        new Vector3(cw, 0.08f, 0.04f), BlockFallMaterials.Shade(cc, 1.3f));
                }
            }
            // Faint oversized bay chevrons flanking the screen.
            Material chevMat = BlockFallMaterials.MakeTransparent(
                new Color(0.55f, 0.68f, 0.85f, 0.07f));
            foreach (float s in new[] { -1f, 1f })
                for (int i = 0; i < 2; i++)
                {
                    float cx = s * (3.6f + i * 0.55f);
                    Beam(midLayer, "BayChevron", new Vector2(cx, 7.5f),
                        new Vector2(cx + s * 0.45f, 6.85f), 0.16f, -0.5f, chevMat);
                    Beam(midLayer, "BayChevron", new Vector2(cx + s * 0.45f, 6.85f),
                        new Vector2(cx, 6.2f), 0.16f, -0.5f, chevMat);
                }
        }

        // ---------- side walls + receding pallet racking ----------

        void BuildSideWallsAndRacking()
        {
            foreach (float s in new[] { -1f, 1f })
            {
                // Side wall panel: big quad behind the racking, its top and
                // bottom edges are the converging ceiling/floor lines.
                Box(midLayer, "SideWall", new Vector3(s * 7.0f, 4.95f, 0.55f),
                    new Vector3(3.4f, 9.2f, 0.15f), SideWall);
                Beam(midLayer, "CeilEdge", new Vector2(s * BackWallHalf, BackCeilY),
                    new Vector2(s * 8.8f, 9.85f), 0.14f, 0.35f, Girder);
                Beam(midLayer, "FloorEdge", new Vector2(s * BackWallHalf, BackFloorY),
                    new Vector2(s * 8.8f, FrontLipY - 0.05f), 0.12f, 0.35f, Girder);

                BuildRacking(s);
            }
        }

        void BuildRacking(float s)
        {
            // Four upright frames receding toward the back wall: each one
            // shorter, higher-based, thinner and hazier than the last.
            float[] ux = { 8.25f, 7.15f, 6.25f, 5.55f };
            float[] top = { 7.7f, 7.0f, 6.45f, 6.05f };
            float[] baseY = { FrontLipY, 0.52f, 0.84f, 1.08f };
            float[] thick = { 0.22f, 0.18f, 0.15f, 0.13f };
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
                            new Vector3(cw, ch, 0.5f), cc);
                        // Crate top light + label so it reads as a box, not a slab.
                        Box(midLayer, "RackCrateTop",
                            new Vector3(onBeam.x, onBeam.y + 0.08f + ch - 0.045f, -0.18f),
                            new Vector3(cw, 0.09f, 0.04f),
                            BlockFallMaterials.Shade(cc, 1.3f));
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
            Material shaftMat = BlockFallMaterials.MakeTransparent(
                new Color(0.72f, 0.83f, 0.95f, 0.045f));
            Material shaftCore = BlockFallMaterials.MakeTransparent(
                new Color(0.78f, 0.88f, 0.97f, 0.035f));
            Material poolMat = BlockFallMaterials.MakeTransparent(
                new Color(0.72f, 0.83f, 0.95f, 0.10f));

            foreach (float wx in new[] { -4.25f, -2.15f, 2.15f, 4.25f })
            {
                // Halo, frame, glass, mullions.
                Sphere(farLayer, "WindowHalo", new Vector3(wx, 8.35f, -0.05f),
                    new Vector3(2.6f, 1.7f, 0.1f),
                    BlockFallMaterials.MakeTransparent(new Color(0.6f, 0.75f, 0.9f, 0.08f)));
                Box(farLayer, "WindowFrame", new Vector3(wx, 8.35f, -0.16f),
                    new Vector3(1.85f, 1.1f, 0.08f), frameMat);
                Box(farLayer, "WindowGlass", new Vector3(wx, 8.35f, -0.22f),
                    new Vector3(1.65f, 0.9f, 0.05f), windowMat);
                Box(farLayer, "WindowBarV", new Vector3(wx, 8.35f, -0.26f),
                    new Vector3(0.07f, 0.9f, 0.04f), frameMat);
                Box(farLayer, "WindowBarH", new Vector3(wx, 8.35f, -0.26f),
                    new Vector3(1.65f, 0.07f, 0.04f), frameMat);
                // Diagonal shaft down toward the floor + light pool.
                Transform shaft = Box(midLayer, "LightShaft",
                    new Vector3(wx + 0.85f, 4.9f, -0.6f), new Vector3(1.55f, 6.6f, 0.05f), shaftMat);
                shaft.localRotation = Quaternion.Euler(0f, 0f, 13f);
                Transform core = Box(midLayer, "LightShaftCore",
                    new Vector3(wx + 0.85f, 4.9f, -0.65f), new Vector3(0.8f, 6.6f, 0.05f), shaftCore);
                core.localRotation = Quaternion.Euler(0f, 0f, 13f);
                Sphere(floorLayer, "LightPool", new Vector3(wx + 1.65f, 0.62f, -0.25f),
                    new Vector3(1.9f, 0.5f, 0.08f), poolMat);
            }
        }

        void BuildCeilingAndConveyor()
        {
            // Dark ceiling band across the front top + truss diagonals.
            Box(nearLayer, "CeilingBand", new Vector3(0f, 9.72f, 0.3f),
                new Vector3(17.6f, 0.55f, 0.3f), new Color(0.07f, 0.09f, 0.13f));
            foreach (float s in new[] { -1f, 1f })
                for (int i = 0; i < 3; i++)
                {
                    float x0 = s * (5.8f + i * 0.95f);
                    Beam(nearLayer, "Truss", new Vector2(x0, 9.45f),
                        new Vector2(x0 + s * 0.95f, 8.95f), 0.07f, 0.25f, DarkMetal);
                }

            // Conveyor rail across the drop zone: body, stripe, rollers,
            // hangers, end drums.
            Material railMat = BlockFallMaterials.Make(new Color(0.26f, 0.30f, 0.37f), 0.5f);
            float railW = dropZoneHalfWidth * 2f + 1.8f;
            Box(nearLayer, "ConveyorRail", new Vector3(0f, 9.08f, 0f),
                new Vector3(railW, 0.24f, 0.55f), railMat);
            Box(nearLayer, "ConveyorBelt", new Vector3(0f, 8.93f, -0.1f),
                new Vector3(railW, 0.09f, 0.4f), new Color(0.10f, 0.11f, 0.14f));
            Box(nearLayer, "ConveyorStripe", new Vector3(0f, 9.08f, -0.30f),
                new Vector3(railW, 0.08f, 0.04f), Stripe);
            for (int i = -4; i <= 4; i++)
            {
                Cylinder(nearLayer, "Roller", new Vector3(i * 1.2f, 8.93f, -0.32f),
                    new Vector3(0.17f, 0.05f, 0.17f), DarkMetal, 0f, 90f);
                Box(nearLayer, "RailHanger", new Vector3(i * 1.2f, 9.42f, 0f),
                    new Vector3(0.07f, 0.5f, 0.07f), railMat);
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
            Material glowMat = BlockFallMaterials.MakeTransparent(new Color(0.95f, 0.85f, 0.58f, 0.10f));
            Material glowCore = BlockFallMaterials.MakeTransparent(new Color(0.97f, 0.90f, 0.66f, 0.10f));
            Material coneMat = BlockFallMaterials.MakeTransparent(new Color(0.95f, 0.86f, 0.60f, 0.022f));
            Material poolMat = BlockFallMaterials.MakeTransparent(new Color(0.95f, 0.86f, 0.60f, 0.09f));

            foreach (float lx in new[] { -6.3f, 0f, 6.3f })
            {
                Box(nearLayer, "LampCord", new Vector3(lx, 9.15f, 0.35f),
                    new Vector3(0.045f, 0.85f, 0.045f), DarkMetal);
                // Shade: wide disc + dome; bulb peeking below.
                Cylinder(nearLayer, "LampShade", new Vector3(lx, 8.72f, 0.35f),
                    new Vector3(0.78f, 0.10f, 0.78f), shadeMat);
                Sphere(nearLayer, "LampShadeDome", new Vector3(lx, 8.80f, 0.35f),
                    new Vector3(0.52f, 0.34f, 0.52f), shadeMat);
                Sphere(nearLayer, "LampBulb", new Vector3(lx, 8.60f, 0.30f),
                    new Vector3(0.34f, 0.26f, 0.34f), lampMat);
                Sphere(nearLayer, "LampGlow", new Vector3(lx, 8.58f, 0.22f),
                    new Vector3(1.7f, 1.25f, 0.15f), glowMat);
                Sphere(nearLayer, "LampGlowCore", new Vector3(lx, 8.58f, 0.18f),
                    new Vector3(0.95f, 0.72f, 0.12f), glowCore);
                // Soft cone down to a floor pool (centre lamp pools on the
                // drop zone; side lamps pool on their delivery pads).
                Cylinder(nearLayer, "LampCone", new Vector3(lx, 5.4f, 0.55f),
                    new Vector3(2.0f, 3.1f, 0.12f), coneMat);
                Sphere(floorLayer, "LampPool", new Vector3(lx, 0.55f, -0.3f),
                    new Vector3(2.6f, 0.62f, 0.08f), poolMat);
            }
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

            // Red halo bleeding onto the wall, frame, glowing rim, screen
            // with a dark-red vertical gradient.
            Sphere(g, "ScreenHalo", new Vector3(0f, 0f, 0.25f),
                new Vector3(6.4f, 3.9f, 0.1f),
                BlockFallMaterials.MakeTransparent(new Color(0.75f, 0.16f, 0.14f, 0.10f)));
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
                    new Color(0.9f, 0.35f, 0.25f, 0.55f));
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

            // The eye: almond white, ringed iris, tracking pupil, glint.
            Sphere(g, "EyeWhite", new Vector3(0f, 0.10f, -0.18f),
                new Vector3(2.65f, 1.32f, 0.22f), eyeWhite);
            Sphere(g, "EyeShade", new Vector3(0f, -0.34f, -0.20f),
                new Vector3(2.3f, 0.5f, 0.1f),
                BlockFallMaterials.MakeTransparent(new Color(0.45f, 0.18f, 0.16f, 0.35f)));
            pupil = Group("Pupil", 0f);
            pupil.SetParent(g, false);
            pupil.localPosition = new Vector3(0f, 0.10f, -0.30f);
            eyeBaseX = 0f;
            eyeBaseY = 0.10f;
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
            lidTop = Box(g, "LidTop", new Vector3(0f, 0.65f, -0.34f),
                new Vector3(2.7f, 0.06f, 0.06f), lidMat);
            lidBottom = Box(g, "LidBottom", new Vector3(0f, -0.46f, -0.34f),
                new Vector3(2.7f, 0.04f, 0.06f), lidMat);

            // Scan lines across the whole screen + a brighter sweep line.
            Material scan = BlockFallMaterials.MakeTransparent(
                new Color(0.9f, 0.30f, 0.25f, 0.13f));
            for (int i = 0; i < 11; i++)
                Box(g, "ScanLine", new Vector3(0f, -1.05f + i * 0.21f, -0.38f),
                    new Vector3(4.3f, 0.035f, 0.02f), scan);
            Box(g, "ScanSweep", new Vector3(0f, -0.82f, -0.40f),
                new Vector3(3.4f, 0.06f, 0.02f),
                BlockFallMaterials.MakeEmissive(new Color(0.8f, 0.16f, 0.14f),
                    new Color(0.9f, 0.12f, 0.10f), 1.0f));
        }

        // ---------- floor + pads ----------

        void BuildFloor()
        {
            // Perspective floor band: gradient strips, hazy at the back,
            // dark at the front lip. Extends past the screen edges.
            int strips = 5;
            for (int i = 0; i < strips; i++)
            {
                float f = i / (float)(strips - 1); // 0 front, 1 back
                float h = (BackFloorY + 0.08f - FrontLipY) / strips;
                Color c = Color.Lerp(FloorFront, FloorBack, f);
                Box(floorLayer, "FloorStrip",
                    new Vector3(0f, FrontLipY + h * (i + 0.5f), 0.15f),
                    new Vector3(17.8f, h + 0.02f, 0.1f), c);
            }
            // Back edge line where floor meets wall.
            Box(floorLayer, "FloorBackEdge", new Vector3(0f, BackFloorY + 0.03f, 0.05f),
                new Vector3(BackWallHalf * 2f + 0.6f, 0.07f, 0.05f),
                BlockFallMaterials.Shade(FloorBack, 1.45f));
            // Converging lane lines at every column boundary + centre
            // dashes, so the 8 drop columns read as floor lanes.
            Material laneMat = BlockFallMaterials.MakeTransparent(Lane);
            Material dashMat = BlockFallMaterials.MakeTransparent(
                new Color(0.55f, 0.66f, 0.76f, 0.28f));
            for (int c = 0; c <= 8; c++)
            {
                float xf = -dropZoneHalfWidth + c * 1.2f;
                Beam(floorLayer, "LaneLine", new Vector2(xf, FrontLipY + 0.02f),
                    new Vector2(xf * 0.70f, BackFloorY), 0.045f, -0.05f, laneMat);
            }
            for (int c = 0; c < 8; c++)
            {
                float xf = -dropZoneHalfWidth + 0.6f + c * 1.2f;
                Beam(floorLayer, "LaneDash", new Vector2(xf, FrontLipY + 0.10f),
                    new Vector2(xf * 0.86f, 0.62f), 0.07f, -0.05f, dashMat);
                Beam(floorLayer, "LaneDash", new Vector2(xf * 0.80f, 0.78f),
                    new Vector2(xf * 0.72f, 1.08f), 0.055f, -0.05f, dashMat);
            }
            // Side floor edges converging to the back corners.
            foreach (float s in new[] { -1f, 1f })
                Beam(floorLayer, "FloorSideEdge", new Vector2(s * 8.8f, FrontLipY),
                    new Vector2(s * BackWallHalf, BackFloorY), 0.09f, -0.02f,
                    BlockFallMaterials.Make(BlockFallMaterials.Shade(FloorBack, 1.3f), 0.3f));

            // Front lip: dark band + diagonal hazard stripes (front-facing,
            // so the rotation is around Z where the camera can see it).
            Box(floorLayer, "FloorLip", new Vector3(0f, FrontLipY - 0.14f, -0.05f),
                new Vector3(17.8f, 0.30f, 0.12f), new Color(0.08f, 0.09f, 0.12f));
            Material stripeMat = BlockFallMaterials.Make(Stripe, 0.3f);
            for (int i = -14; i <= 14; i++)
            {
                Transform st = Box(floorLayer, "HazardStripe",
                    new Vector3(i * 0.62f, FrontLipY - 0.14f, -0.14f),
                    new Vector3(0.30f, 0.34f, 0.03f), stripeMat);
                st.localRotation = Quaternion.Euler(0f, 0f, 38f);
            }
            Box(floorLayer, "FloorLipTop", new Vector3(0f, FrontLipY + 0.015f, -0.12f),
                new Vector3(17.8f, 0.045f, 0.05f),
                BlockFallMaterials.Shade(FloorFront, 1.8f));
        }

        void BuildZonePad(float cx, Color color, string name)
        {
            // Trapezoid pad in floor perspective: wide front edge, narrow
            // back edge, glowing rim, chevrons, corner lights, light
            // column and a reflection streak on the front lip.
            float frontW = zoneWidth + 0.25f;
            float backW = zoneWidth * 0.72f;
            float yF = FrontLipY + 0.04f, yB = 1.02f;
            Material fill = BlockFallMaterials.MakeEmissive(
                BlockFallMaterials.Shade(color, 0.42f), color, 0.75f);
            Material edge = BlockFallMaterials.MakeEmissive(
                BlockFallMaterials.Shade(color, 0.92f), color, 1.05f);
            int strips = 4;
            for (int i = 0; i < strips; i++)
            {
                float f0 = i / (float)strips, f1 = (i + 1) / (float)strips;
                float w = Mathf.Lerp(frontW, backW, (f0 + f1) * 0.5f);
                float y = Mathf.Lerp(yF, yB, (f0 + f1) * 0.5f);
                float h = (yB - yF) / strips;
                Box(floorLayer, name + "Fill", new Vector3(cx, y, 0f),
                    new Vector3(w, h + 0.015f, 0.05f), fill);
            }
            Beam(floorLayer, name + "EdgeL",
                new Vector2(cx - frontW * 0.5f, yF), new Vector2(cx - backW * 0.5f, yB),
                0.09f, -0.06f, edge);
            Beam(floorLayer, name + "EdgeR",
                new Vector2(cx + frontW * 0.5f, yF), new Vector2(cx + backW * 0.5f, yB),
                0.09f, -0.06f, edge);
            Box(floorLayer, name + "EdgeFront", new Vector3(cx, yF, -0.06f),
                new Vector3(frontW, 0.09f, 0.05f), edge);
            Box(floorLayer, name + "EdgeBack", new Vector3(cx, yB, -0.06f),
                new Vector3(backW, 0.07f, 0.05f), edge);
            // Chevrons pointing into the pad (toward the back/companion).
            for (int i = 0; i < 2; i++)
            {
                float y = 0.42f + i * 0.30f;
                float w = Mathf.Lerp(frontW, backW, (y - yF) / (yB - yF)) * 0.30f;
                Beam(floorLayer, name + "Chevron",
                    new Vector2(cx - w, y - 0.11f), new Vector2(cx, y + 0.10f),
                    0.075f, -0.07f, edge);
                Beam(floorLayer, name + "Chevron",
                    new Vector2(cx, y + 0.10f), new Vector2(cx + w, y - 0.11f),
                    0.075f, -0.07f, edge);
            }
            // Corner light posts.
            foreach (Vector2 p in new[]
            {
                new Vector2(cx - frontW * 0.5f, yF), new Vector2(cx + frontW * 0.5f, yF),
                new Vector2(cx - backW * 0.5f, yB), new Vector2(cx + backW * 0.5f, yB),
            })
            {
                Box(floorLayer, name + "Post", new Vector3(p.x, p.y + 0.14f, -0.08f),
                    new Vector3(0.07f, 0.30f, 0.07f), DarkMetal);
                Sphere(floorLayer, name + "PostLight", new Vector3(p.x, p.y + 0.33f, -0.08f),
                    new Vector3(0.15f, 0.15f, 0.10f), edge);
            }
            // Soft light column + front reflection streak.
            Material beam = BlockFallMaterials.MakeTransparent(
                new Color(color.r, color.g, color.b, 0.035f));
            Box(floorLayer, name + "Beam", new Vector3(cx, 2.6f, 0.45f),
                new Vector3(zoneWidth * 0.85f, 3.6f, 0.1f), beam);
            Sphere(floorLayer, name + "Reflection", new Vector3(cx, FrontLipY - 0.10f, -0.20f),
                new Vector3(frontW * 0.9f, 0.16f, 0.04f),
                BlockFallMaterials.MakeTransparent(
                    new Color(color.r, color.g, color.b, 0.16f)));
        }

        // ---------- atmosphere: dust, foreground, vignette ----------

        void BuildDust()
        {
            Material dustMat = BlockFallMaterials.MakeTransparent(
                new Color(0.85f, 0.90f, 0.97f, 0.16f));
            System.Random rng = new System.Random(99);
            int n = 22;
            dust = new Transform[n];
            dustBase = new Vector3[n];
            dustPhase = new float[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 pos = new Vector3(
                    -6.5f + (float)rng.NextDouble() * 13f,
                    1.6f + (float)rng.NextDouble() * 6.4f,
                    -1.2f + (float)rng.NextDouble() * 0.8f);
                float sz = 0.035f + (float)rng.NextDouble() * 0.05f;
                dust[i] = Sphere(midLayer, "DustMote", pos,
                    new Vector3(sz, sz, sz), dustMat);
                dustBase[i] = pos;
                dustPhase[i] = (float)rng.NextDouble() * 6.28f;
            }
        }

        void BuildForeground()
        {
            // Near-camera silhouettes cropped by the screen edges: rack
            // uprights + a hanging hook/chain. They parallax most, which
            // is what sells the depth. Kept outside x +/-7.5 at rest so
            // they never cover the delivery zones.
            foreach (float s in new[] { -1f, 1f })
            {
                Box(foreLayer, "ForeUpright", new Vector3(s * 8.55f, 4.6f, 0f),
                    new Vector3(0.85f, 9.6f, 0.4f), Silhouette);
                Box(foreLayer, "ForeUprightEdge", new Vector3(s * 8.10f, 4.6f, -0.1f),
                    new Vector3(0.07f, 9.6f, 0.1f), new Color(0.10f, 0.13f, 0.19f));
                foreach (float by in new[] { 2.4f, 5.0f, 7.6f })
                    Box(foreLayer, "ForeBeamStub", new Vector3(s * 8.35f, by, 0f),
                        new Vector3(1.25f, 0.30f, 0.35f), Silhouette);
                // Hanging chain + hook near the top corner.
                for (int i = 0; i < 6; i++)
                    Sphere(foreLayer, "ChainLink",
                        new Vector3(s * 7.75f, 9.45f - i * 0.17f, 0f),
                        new Vector3(0.09f, 0.13f, 0.05f), Silhouette);
                Transform hook = Box(foreLayer, "Hook", new Vector3(s * 7.75f, 8.32f, 0f),
                    new Vector3(0.09f, 0.34f, 0.07f), Silhouette);
                hook.localRotation = Quaternion.Euler(0f, 0f, s * 28f);
            }
        }

        void BuildVignette()
        {
            // Gradient-ish side/top darkening in front of everything
            // (alpha kept low so edge gameplay stays readable).
            Transform vig = Group("BF_BG_Vignette", -3f);
            float[] alphas = { 0.20f, 0.12f, 0.06f };
            for (int i = 0; i < alphas.Length; i++)
            {
                Material m = BlockFallMaterials.MakeTransparent(
                    new Color(0.02f, 0.03f, 0.05f, alphas[i]));
                float x = 8.35f - i * 0.55f;
                Box(vig, "VigL", new Vector3(-x, 4.8f, 0f), new Vector3(0.95f, 10.4f, 0.05f), m);
                Box(vig, "VigR", new Vector3(x, 4.8f, 0f), new Vector3(0.95f, 10.4f, 0.05f), m);
                Box(vig, "VigTop", new Vector3(0f, 9.85f - i * 0.4f, 0f),
                    new Vector3(17.6f, 0.75f, 0.05f), m);
            }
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
