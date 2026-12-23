using BlockFall.Character;
using UnityEngine;

namespace BlockFall.Boxes
{

    /// <summary>
    /// Builds each box type's look from primitives + flat icon marks — no textures.
    /// Usage:
    ///   GameObject visual = BoxVisualBuilder.Build(BoxType.Fire, blockTransform);
    /// The visual is a child named "BoxVisual_*" so BoxFallAnimator can wobble/squash
    /// it without touching the block's physics/position. Front face looks toward
    /// -Z (the camera). Default size 0.88 in the 0.95 grid cell, so a box
    /// is ~0.30x the Sorter's ~2.9-unit visual height (depth pass: boxes
    /// shrank, columns went 8 -> 11, drop zone 9.6 -> 10.45 wide).
    ///
    /// Every type shares a readable shell (see Shell): extruded top and
    /// side faces (fake-isometric quads offset up-right, the depth
    /// direction), dark outline backing, gradient-shaded front with an
    /// inset panel, warm key band on top, cool rim strip on the right
    /// edge, bevelled corners and a two-layer contact shadow offset
    /// down-right — one consistent top-left key light (see
    /// BlockFallMaterials), so boxes read as solid 3D objects in the
    /// ortho view instead of flat squares.
    /// On top of the shell each type gets a BIG symbol on a contrasting
    /// plate/disc (check, chevrons, flame, snowflake, trefoil, magnet,
    /// riveted bands) plus a tight contact shadow under the box.
    /// Outlines are dark and thick, bevel contrast is wide (sharpening
    /// pass — no translucent symbol marks). Colours are
    /// unlit and capped below white via BlockFallMaterials.
    /// </summary>
    public static class BoxVisualBuilder
    {
        public const float DefaultSize = 0.88f; // columnWidth 0.95 minus small gap

        public static GameObject Build(BoxType type, Transform parent, float size = DefaultSize)
        {
            GameObject root = new GameObject("BoxVisual_" + type);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;

            float s = size;
            float front = -s * 0.5f - 0.012f; // icon marks sit just off the front face

            switch (type)
            {
                case BoxType.Useful:    BuildUseful(root.transform, s, front); break;
                case BoxType.Light:     BuildLight(root.transform, s, front); break;
                case BoxType.Medium:    BuildMedium(root.transform, s, front); break;
                case BoxType.HeavyIron: BuildHeavyIron(root.transform, s, front); break;
                case BoxType.Fire:      BuildFire(root.transform, s, front); break;
                case BoxType.Ice:       BuildIce(root.transform, s, front); break;
                case BoxType.Radiation: BuildRadiation(root.transform, s, front); break;
                case BoxType.Magnetic:  BuildMagnetic(root.transform, s, front); break;
            }
            return root;
        }

        // ---------- shared shell ----------

        /// <summary>Outline + body + bevel bands + blob shadow. Returns
        /// nothing; icon marks are drawn by the caller at `front`.</summary>
        static void Shell(Transform root, float s, float front, Color bodyColor,
                          Material bodyMat = null)
        {
            if (bodyMat == null) bodyMat = BlockFallMaterials.Make(bodyColor, 0.3f);
            Material outline = BlockFallMaterials.Make(
                BlockFallMaterials.Shade(bodyColor, 0.28f), 0.2f);
            Material topFace = BlockFallMaterials.MakeFace(
                BlockFallMaterials.KeyTint(bodyColor, 1.34f), 0.3f);
            Material sideFace = BlockFallMaterials.MakeFace(
                BlockFallMaterials.RimTint(bodyColor, 0.58f), 0.3f);
            Material bottom = BlockFallMaterials.Make(
                BlockFallMaterials.Shade(bodyColor, 0.50f), 0.3f);
            Material rim = BlockFallMaterials.Make(
                BlockFallMaterials.RimTint(bodyColor, 1.22f), 0.35f);
            Material keyEdge = BlockFallMaterials.Make(
                BlockFallMaterials.KeyTint(bodyColor, 1.42f), 0.35f);

            // Two-layer contact shadow, offset down-right away from the
            // top-left key: tight dark core + wider soft halo. Still
            // small/flat — a big soft blob reads as blur under a fall.
            Sphere(root, "BlobShadowSoft", new Vector3(s * 0.07f, -s * 0.545f, front + s * 0.12f),
                   new Vector3(s * 1.02f, s * 0.13f, 0.04f),
                   BlockFallMaterials.MakeTransparent(new Color(0.02f, 0.03f, 0.05f, 0.13f)));
            Sphere(root, "BlobShadow", new Vector3(s * 0.05f, -s * 0.53f, front + s * 0.10f),
                   new Vector3(s * 0.80f, s * 0.10f, 0.04f),
                   BlockFallMaterials.MakeTransparent(new Color(0.02f, 0.03f, 0.05f, 0.27f)));
            // Extruded depth: top + side face quads stepping up-right
            // (0.13s) behind the front face. In a stack/row the neighbour
            // in front occludes them, which is exactly how real boxes in
            // a row hide each other's sides.
            Face(root, "TopFace", TopFaceMesh, s, topFace);
            Face(root, "SideFace", SideFaceMesh, s, sideFace);
            // Dark outline backing, offset with the extrusion so the
            // silhouette bevels instead of framing flat.
            Cube(root, "Outline", new Vector3(s * 0.035f, s * 0.035f, s * 0.07f),
                 new Vector3(s * 1.06f, s * 1.06f, s * 0.9f), outline);
            Cube(root, "Body", new Vector3(0f, 0f, -s * 0.03f),
                 new Vector3(s, s, s * 0.94f), bodyMat);
            // Inset front panel: one step lighter, so the symbol plate
            // sits in a recessed field instead of on a flat square.
            Cube(root, "FrontPanel", new Vector3(0f, 0f, front + 0.006f),
                 new Vector3(s * 0.84f, s * 0.84f, 0.015f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(bodyColor, 1.07f), 0.3f));
            // Painted vertical gradient over the front: warm key wash on
            // the top third, AO shade on the bottom third. Transparent
            // strips behind the opaque symbol plate (depth-tested out
            // where the plate is), so the symbol stays crisp.
            Cube(root, "KeyWash", new Vector3(0f, s * 0.30f, front + 0.002f),
                 new Vector3(s * 0.96f, s * 0.38f, 0.01f),
                 BlockFallMaterials.MakeTransparent(new Color(0.94f, 0.85f, 0.62f, 0.09f)));
            Cube(root, "FrontAO", new Vector3(0f, -s * 0.31f, front + 0.002f),
                 new Vector3(s * 0.96f, s * 0.36f, 0.01f),
                 BlockFallMaterials.MakeTransparent(new Color(0.02f, 0.03f, 0.06f, 0.16f)));
            // Bevel bands: warm key band on top, dark AO band at the
            // bottom, cool rim strip down the right edge, key strip on
            // the left edge.
            Cube(root, "TopBand", new Vector3(0f, s * 0.44f, front),
                 new Vector3(s, s * 0.12f, 0.02f), keyEdge);
            Cube(root, "BottomBand", new Vector3(0f, -s * 0.44f, front),
                 new Vector3(s, s * 0.12f, 0.02f), bottom);
            Cube(root, "RimStrip", new Vector3(s * 0.465f, 0f, front),
                 new Vector3(s * 0.07f, s, 0.02f), rim);
            Cube(root, "KeyStrip", new Vector3(-s * 0.465f, 0f, front),
                 new Vector3(s * 0.07f, s, 0.02f),
                 BlockFallMaterials.Make(BlockFallMaterials.KeyTint(bodyColor, 1.18f), 0.3f));
            // Bevelled corners: 45-degree chamfer ticks, brightest at the
            // key corner (top-left), darkest opposite (bottom-right).
            CornerBevel(root, s, front, -1f, 1f, keyEdge);
            CornerBevel(root, s, front, 1f, 1f, rim);
            CornerBevel(root, s, front, -1f, -1f,
                        BlockFallMaterials.Make(BlockFallMaterials.Shade(bodyColor, 0.72f), 0.3f));
            CornerBevel(root, s, front, 1f, -1f, bottom);
            EdgeFrame(root, s, front - 0.004f, outline);
        }

        static void CornerBevel(Transform root, float s, float front,
                                float sx, float sy, Material mat)
        {
            Transform tick = Cube(root, "CornerBevel",
                new Vector3(sx * s * 0.455f, sy * s * 0.455f, front - 0.005f),
                new Vector3(s * 0.17f, s * 0.055f, 0.02f), mat);
            tick.localRotation = Quaternion.Euler(0f, 0f, sx * sy * 45f);
        }

        // Unit top/side face quads (scaled by box size at build). Cached
        // statically and shared by every box: runtime meshes are not
        // freed with their GameObject, so per-box meshes would leak.
        static Mesh topFaceMesh, sideFaceMesh;
        static Mesh TopFaceMesh
        {
            get
            {
                if (topFaceMesh == null)
                    topFaceMesh = QuadMesh(new[]
                    {
                        new Vector3(-0.50f, 0.50f, 0.02f),
                        new Vector3( 0.50f, 0.50f, 0.02f),
                        new Vector3( 0.63f, 0.63f, 0.10f),
                        new Vector3(-0.37f, 0.63f, 0.10f),
                    });
                return topFaceMesh;
            }
        }
        static Mesh SideFaceMesh
        {
            get
            {
                if (sideFaceMesh == null)
                    sideFaceMesh = QuadMesh(new[]
                    {
                        new Vector3(0.50f, -0.50f, 0.02f),
                        new Vector3(0.50f,  0.50f, 0.02f),
                        new Vector3(0.63f,  0.63f, 0.10f),
                        new Vector3(0.63f, -0.37f, 0.10f),
                    });
                return sideFaceMesh;
            }
        }

        static Mesh QuadMesh(Vector3[] verts)
        {
            Mesh mesh = new Mesh();
            mesh.name = "BF_BoxFaceQuad";
            mesh.vertices = verts;
            mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static void Face(Transform root, string name, Mesh mesh, float s, Material mat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.localScale = Vector3.one * s;
            MeshFilter filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        /// <summary>Contrasting rounded plate behind the symbol.</summary>
        static void Plate(Transform root, float s, float front, Color color, float scale = 0.66f)
        {
            Sphere(root, "SymbolPlate", new Vector3(0f, 0f, front - 0.008f),
                   new Vector3(s * scale, s * scale, 0.035f),
                   BlockFallMaterials.Make(color, 0.25f));
            Sphere(root, "SymbolPlateRing", new Vector3(0f, 0f, front - 0.004f),
                   new Vector3(s * (scale + 0.09f), s * (scale + 0.09f), 0.025f),
                   BlockFallMaterials.Make(BlockFallMaterials.Shade(color, 0.42f), 0.25f));
        }

        // ---------- individual box looks ----------

        static void BuildUseful(Transform root, float s, float front)
        {
            Color cardboard = new Color(0.70f, 0.52f, 0.32f);
            Material tape = BlockFallMaterials.Make(new Color(0.84f, 0.75f, 0.56f), 0.3f);
            Material green = BlockFallMaterials.MakeEmissive(
                new Color(0.16f, 0.68f, 0.26f), new Color(0.10f, 0.55f, 0.18f), 0.7f);

            Shell(root, s, front, cardboard);
            // Tape cross over the front + flap seam lines.
            Cube(root, "TapeV", new Vector3(0f, 0f, front - 0.006f),
                 new Vector3(s * 0.17f, s, 0.02f), tape);
            Cube(root, "FlapSeamL", new Vector3(-s * 0.25f, s * 0.36f, front - 0.006f),
                 new Vector3(s * 0.48f, s * 0.035f, 0.02f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(cardboard, 0.7f), 0.2f));
            Cube(root, "FlapSeamR", new Vector3(s * 0.25f, s * 0.36f, front - 0.006f),
                 new Vector3(s * 0.48f, s * 0.035f, 0.02f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(cardboard, 0.7f), 0.2f));
            // Shipping label plate + big green check.
            Cube(root, "Label", new Vector3(0f, -s * 0.05f, front - 0.014f),
                 new Vector3(s * 0.62f, s * 0.52f, 0.025f),
                 BlockFallMaterials.Make(new Color(0.88f, 0.85f, 0.76f), 0.2f));
            Transform shortBar = Cube(root, "CheckShort",
                new Vector3(-s * 0.15f, -s * 0.13f, front - 0.03f),
                new Vector3(s * 0.30f, s * 0.12f, 0.025f), green);
            shortBar.localRotation = Quaternion.Euler(0f, 0f, 45f);
            Transform longBar = Cube(root, "CheckLong",
                new Vector3(s * 0.09f, -s * 0.02f, front - 0.03f),
                new Vector3(s * 0.52f, s * 0.12f, 0.025f), green);
            longBar.localRotation = Quaternion.Euler(0f, 0f, -50f);
            // Label text lines (fake print) under the check.
            for (int i = 0; i < 2; i++)
                Cube(root, "LabelLine", new Vector3(0f, -s * (0.24f + i * 0.09f), front - 0.028f),
                     new Vector3(s * (0.42f - i * 0.12f), s * 0.04f, 0.02f),
                     BlockFallMaterials.Make(new Color(0.35f, 0.30f, 0.24f), 0.2f));
        }

        static void BuildLight(Transform root, float s, float front)
        {
            Color yellow = new Color(0.90f, 0.74f, 0.16f);
            Shell(root, s, front, yellow);
            Plate(root, s, front, new Color(0.30f, 0.24f, 0.08f), 0.62f);
            // Feather-ish mark: central quill + angled barbs, pale cream.
            Material cream = BlockFallMaterials.Make(new Color(0.92f, 0.88f, 0.72f), 0.25f);
            Transform quill = Cube(root, "Quill", new Vector3(0f, 0f, front - 0.03f),
                new Vector3(s * 0.07f, s * 0.52f, 0.025f), cream);
            quill.localRotation = Quaternion.Euler(0f, 0f, 18f);
            for (int i = 0; i < 3; i++)
            {
                float y = -s * 0.14f + i * s * 0.15f;
                Transform barbL = Cube(root, "BarbL",
                    new Vector3(-s * 0.11f + i * s * 0.02f, y, front - 0.028f),
                    new Vector3(s * 0.24f, s * 0.055f, 0.02f), cream);
                barbL.localRotation = Quaternion.Euler(0f, 0f, 38f);
                Transform barbR = Cube(root, "BarbR",
                    new Vector3(s * 0.11f + i * s * 0.02f, y + s * 0.03f, front - 0.028f),
                    new Vector3(s * 0.24f, s * 0.055f, 0.02f), cream);
                barbR.localRotation = Quaternion.Euler(0f, 0f, -38f);
            }
            // One weight bar under the plate = lightest tier.
            Cube(root, "WeightBar", new Vector3(0f, -s * 0.40f, front - 0.02f),
                 new Vector3(s * 0.34f, s * 0.07f, 0.02f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(yellow, 0.45f), 0.2f));
        }

        static void BuildMedium(Transform root, float s, float front)
        {
            Color teal = new Color(0.09f, 0.55f, 0.56f);
            Shell(root, s, front, teal);
            Plate(root, s, front, new Color(0.05f, 0.30f, 0.32f), 0.62f);
            // Kettlebell weight mark: bell + handle arc (three bars).
            Material iron = BlockFallMaterials.Make(new Color(0.16f, 0.17f, 0.20f), 0.55f);
            Material rim = BlockFallMaterials.Make(new Color(0.62f, 0.66f, 0.70f), 0.6f);
            Sphere(root, "Bell", new Vector3(0f, -s * 0.10f, front - 0.03f),
                   new Vector3(s * 0.40f, s * 0.40f, 0.05f), iron);
            Sphere(root, "BellShine", new Vector3(-s * 0.08f, -s * 0.02f, front - 0.055f),
                   new Vector3(s * 0.13f, s * 0.13f, 0.03f), rim);
            Cube(root, "HandleTop", new Vector3(0f, s * 0.20f, front - 0.03f),
                 new Vector3(s * 0.34f, s * 0.08f, 0.04f), iron);
            Cube(root, "HandleL", new Vector3(-s * 0.15f, s * 0.10f, front - 0.03f),
                 new Vector3(s * 0.08f, s * 0.20f, 0.04f), iron);
            Cube(root, "HandleR", new Vector3(s * 0.15f, s * 0.10f, front - 0.03f),
                 new Vector3(s * 0.08f, s * 0.20f, 0.04f), iron);
            // Two weight bars = middle tier.
            for (int i = 0; i < 2; i++)
                Cube(root, "WeightBar" + i,
                     new Vector3((i - 0.5f) * s * 0.24f, -s * 0.40f, front - 0.02f),
                     new Vector3(s * 0.18f, s * 0.07f, 0.02f),
                     BlockFallMaterials.Make(BlockFallMaterials.Shade(teal, 0.45f), 0.2f));
        }

        static void BuildHeavyIron(Transform root, float s, float front)
        {
            Color ironColor = new Color(0.21f, 0.22f, 0.26f);
            Material band = BlockFallMaterials.Make(new Color(0.10f, 0.10f, 0.12f), 0.6f);
            Material rivet = BlockFallMaterials.Make(new Color(0.60f, 0.64f, 0.68f), 0.7f);
            Material warn = BlockFallMaterials.MakeEmissive(
                new Color(0.88f, 0.62f, 0.10f), new Color(0.85f, 0.55f, 0.08f), 0.8f);

            Shell(root, s, front, ironColor,
                  BlockFallMaterials.Make(ironColor, 0.6f));
            // Metal bands wrapping the front + corner plates with rivets.
            Cube(root, "BandV", new Vector3(0f, 0f, front - 0.01f),
                 new Vector3(s * 0.15f, s, 0.03f), band);
            Cube(root, "BandH", new Vector3(0f, 0f, front - 0.012f),
                 new Vector3(s, s * 0.15f, 0.03f), band);
            float c = s * 0.38f;
            foreach (Vector2 p in new[] { new Vector2(-c, -c), new Vector2(c, -c),
                                          new Vector2(-c, c), new Vector2(c, c) })
            {
                Cube(root, "CornerPlate", new Vector3(p.x, p.y, front - 0.016f),
                     new Vector3(s * 0.20f, s * 0.20f, 0.025f), band);
                Sphere(root, "Rivet", new Vector3(p.x, p.y, front - 0.035f),
                       new Vector3(s * 0.10f, s * 0.10f, s * 0.05f), rivet);
            }
            // Down chevrons: this thing is HEAVY, do not headbutt.
            for (int i = 0; i < 2; i++)
            {
                float y = s * 0.16f - i * s * 0.30f;
                Transform l = Cube(root, "DownChevL",
                    new Vector3(-s * 0.13f, y, front - 0.04f),
                    new Vector3(s * 0.32f, s * 0.10f, 0.03f), warn);
                l.localRotation = Quaternion.Euler(0f, 0f, -38f);
                Transform r = Cube(root, "DownChevR",
                    new Vector3(s * 0.13f, y, front - 0.04f),
                    new Vector3(s * 0.32f, s * 0.10f, 0.03f), warn);
                r.localRotation = Quaternion.Euler(0f, 0f, 38f);
            }
        }

        static void BuildFire(Transform root, float s, float front)
        {
            Color red = new Color(0.72f, 0.15f, 0.09f);
            Material flameOuter = BlockFallMaterials.MakeEmissive(
                new Color(0.92f, 0.40f, 0.07f), new Color(0.95f, 0.36f, 0.05f), 1.15f);
            Material flameInner = BlockFallMaterials.MakeEmissive(
                new Color(0.94f, 0.78f, 0.26f), new Color(0.94f, 0.72f, 0.20f), 1.15f);
            Material ember = BlockFallMaterials.MakeEmissive(
                new Color(0.94f, 0.55f, 0.14f), new Color(0.94f, 0.45f, 0.08f), 1.1f);

            Shell(root, s, front, red,
                  BlockFallMaterials.MakeEmissive(red, new Color(0.80f, 0.20f, 0.04f), 0.8f));
            Plate(root, s, front, new Color(0.34f, 0.07f, 0.05f), 0.68f);
            // Big flame: outer teardrop + side lick + inner core.
            Sphere(root, "FlameOuter", new Vector3(0f, -s * 0.02f, front - 0.03f),
                   new Vector3(s * 0.44f, s * 0.60f, 0.06f), flameOuter);
            Transform tip = Sphere(root, "FlameTip",
                new Vector3(s * 0.10f, s * 0.28f, front - 0.03f),
                new Vector3(s * 0.20f, s * 0.36f, 0.05f), flameOuter);
            tip.localRotation = Quaternion.Euler(0f, 0f, -18f);
            Transform lick = Sphere(root, "FlameLick",
                new Vector3(-s * 0.20f, s * 0.08f, front - 0.028f),
                new Vector3(s * 0.16f, s * 0.30f, 0.05f), flameOuter);
            lick.localRotation = Quaternion.Euler(0f, 0f, 22f);
            Sphere(root, "FlameInner", new Vector3(0f, -s * 0.12f, front - 0.055f),
                   new Vector3(s * 0.25f, s * 0.36f, 0.05f), flameInner);
            // Ember dots + scorched bottom edge.
            foreach (Vector2 p in new[] { new Vector2(-0.36f, 0.30f), new Vector2(0.38f, 0.18f),
                                          new Vector2(0.33f, -0.34f), new Vector2(-0.38f, -0.26f) })
                Sphere(root, "Ember", new Vector3(p.x * s, p.y * s, front - 0.03f),
                       new Vector3(s * 0.07f, s * 0.07f, 0.03f), ember);
            Cube(root, "Scorch", new Vector3(0f, -s * 0.47f, front - 0.01f),
                 new Vector3(s, s * 0.07f, 0.02f),
                 BlockFallMaterials.Make(new Color(0.08f, 0.04f, 0.03f), 0.2f));
        }

        static void BuildIce(Transform root, float s, float front)
        {
            Color ice = new Color(0.52f, 0.78f, 0.88f);
            Material crystal = BlockFallMaterials.MakeEmissive(
                new Color(0.78f, 0.90f, 0.94f), new Color(0.40f, 0.75f, 0.90f), 0.75f);
            Material deep = BlockFallMaterials.Make(new Color(0.16f, 0.45f, 0.68f), 0.5f);

            Shell(root, s, front, ice, BlockFallMaterials.Make(ice, 0.7f));
            Plate(root, s, front, new Color(0.72f, 0.88f, 0.93f), 0.66f);
            // Crystal shards poking out of the corners.
            float c = s * 0.44f;
            foreach (Vector2 p in new[] { new Vector2(-c, -c), new Vector2(c, -c),
                                          new Vector2(-c, c), new Vector2(c, c) })
            {
                Transform shard = Cube(root, "Crystal",
                    new Vector3(p.x, p.y, front + 0.02f),
                    new Vector3(s * 0.20f, s * 0.20f, s * 0.20f), crystal);
                shard.localRotation = Quaternion.Euler(25f, 25f, 45f);
            }
            // Big snowflake: three crossed bars + branch ticks + centre.
            for (int i = 0; i < 3; i++)
            {
                Transform bar = Cube(root, "FlakeBar" + i,
                    new Vector3(0f, 0f, front - 0.035f),
                    new Vector3(s * 0.56f, s * 0.075f, 0.025f), deep);
                bar.localRotation = Quaternion.Euler(0f, 0f, i * 60f);
                for (int e = -1; e <= 1; e += 2)
                {
                    float rad = i * 60f * Mathf.Deg2Rad;
                    Vector3 pos = new Vector3(Mathf.Cos(rad), Mathf.Sin(rad), 0f)
                                  * (e * s * 0.20f);
                    pos.z = front - 0.035f;
                    Transform tick = Cube(root, "FlakeTick", pos,
                        new Vector3(s * 0.16f, s * 0.05f, 0.02f), deep);
                    tick.localRotation = Quaternion.Euler(0f, 0f, i * 60f + 55f);
                }
            }
            Sphere(root, "FlakeCore", new Vector3(0f, 0f, front - 0.05f),
                   new Vector3(s * 0.14f, s * 0.14f, 0.04f), crystal);
            // Frost drip along the bottom edge.
            for (int i = -2; i <= 2; i++)
                Sphere(root, "FrostDrip",
                       new Vector3(i * s * 0.20f, -s * 0.48f, front - 0.02f),
                       new Vector3(s * 0.09f, s * 0.13f, 0.03f), crystal);
        }

        static void BuildRadiation(Transform root, float s, float front)
        {
            Color yellow = new Color(0.90f, 0.72f, 0.08f);
            Material black = BlockFallMaterials.Make(new Color(0.07f, 0.07f, 0.07f), 0.3f);
            Material glow = BlockFallMaterials.MakeEmissive(
                new Color(0.30f, 0.88f, 0.30f), new Color(0.18f, 0.90f, 0.26f), 1.1f);

            Shell(root, s, front, yellow);
            // Black hazard stripes across top and bottom front edges.
            for (int i = -2; i <= 2; i++)
                foreach (float y in new[] { s * 0.40f, -s * 0.40f })
                {
                    Transform stripe = Cube(root, "HazardStripe",
                        new Vector3(i * s * 0.20f, y, front - 0.018f),
                        new Vector3(s * 0.10f, s * 0.19f, 0.02f), black);
                    stripe.localRotation = Quaternion.Euler(0f, 0f, 35f);
                }
            // Dark disc + glowing trefoil (centre dot + three blades).
            Plate(root, s, front, new Color(0.10f, 0.10f, 0.09f), 0.64f);
            Sphere(root, "RadCore", new Vector3(0f, 0f, front - 0.045f),
                   new Vector3(s * 0.15f, s * 0.15f, 0.05f), glow);
            for (int i = 0; i < 3; i++)
            {
                float angle = 90f + i * 120f;
                float rad = angle * Mathf.Deg2Rad;
                Vector3 pos = new Vector3(Mathf.Cos(rad), Mathf.Sin(rad), 0f) * s * 0.23f;
                pos.z = front - 0.045f;
                Transform blade = Cube(root, "RadBlade" + i, pos,
                    new Vector3(s * 0.27f, s * 0.14f, 0.03f), glow);
                blade.localRotation = Quaternion.Euler(0f, 0f, angle);
            }
        }

        static void BuildMagnetic(Transform root, float s, float front)
        {
            Color purple = new Color(0.42f, 0.23f, 0.68f);
            Material magnetRed = BlockFallMaterials.MakeEmissive(
                new Color(0.82f, 0.14f, 0.14f), new Color(0.68f, 0.10f, 0.10f), 0.7f);
            Material tipWhite = BlockFallMaterials.Make(new Color(0.88f, 0.88f, 0.86f), 0.4f);
            Material field = BlockFallMaterials.Make(
                new Color(0.78f, 0.64f, 0.94f), 0.3f);

            Shell(root, s, front, purple);
            Plate(root, s, front, new Color(0.24f, 0.12f, 0.42f), 0.68f);
            // Horseshoe magnet (U opening down) with white pole tips.
            float w = s * 0.17f;
            float armX = s * 0.21f;
            Cube(root, "MagnetTop", new Vector3(0f, s * 0.23f, front - 0.035f),
                 new Vector3(armX * 2f + w, w, 0.045f), magnetRed);
            Cube(root, "MagnetArmL", new Vector3(-armX, -s * 0.01f, front - 0.035f),
                 new Vector3(w, s * 0.52f, 0.045f), magnetRed);
            Cube(root, "MagnetArmR", new Vector3(armX, -s * 0.01f, front - 0.035f),
                 new Vector3(w, s * 0.52f, 0.045f), magnetRed);
            Cube(root, "MagnetTipL", new Vector3(-armX, -s * 0.31f, front - 0.035f),
                 new Vector3(w, s * 0.15f, 0.05f), tipWhite);
            Cube(root, "MagnetTipR", new Vector3(armX, -s * 0.31f, front - 0.035f),
                 new Vector3(w, s * 0.15f, 0.05f), tipWhite);
            // Field arcs: short angled ticks radiating from the poles.
            foreach (float sx in new[] { -1f, 1f })
                for (int i = 0; i < 3; i++)
                {
                    Transform tick = Cube(root, "FieldTick",
                        new Vector3(sx * s * (0.34f + i * 0.02f),
                                    -s * (0.18f + i * 0.14f), front - 0.025f),
                        new Vector3(s * 0.13f, s * 0.04f, 0.02f), field);
                    tick.localRotation = Quaternion.Euler(0f, 0f, sx * (30f - i * 28f));
                }
        }

        // ---------- helpers ----------

        static void EdgeFrame(Transform root, float s, float front, Material mat)
        {
            float t = s * 0.085f;
            Cube(root, "EdgeTop", new Vector3(0f, s * 0.5f - t * 0.5f, front),
                 new Vector3(s, t, 0.02f), mat);
            Cube(root, "EdgeBottom", new Vector3(0f, -s * 0.5f + t * 0.5f, front),
                 new Vector3(s, t, 0.02f), mat);
            Cube(root, "EdgeLeft", new Vector3(-s * 0.5f + t * 0.5f, 0f, front),
                 new Vector3(t, s, 0.02f), mat);
            Cube(root, "EdgeRight", new Vector3(s * 0.5f - t * 0.5f, 0f, front),
                 new Vector3(t, s, 0.02f), mat);
        }

        static Transform Cube(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            return Prim(PrimitiveType.Cube, parent, name, pos, scale, mat);
        }

        static Transform Sphere(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            return Prim(PrimitiveType.Sphere, parent, name, pos, scale, mat);
        }

        static Transform Prim(PrimitiveType type, Transform parent, string name,
                              Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            Collider col = go.GetComponent<Collider>();
            if (col != null) { col.enabled = false; Object.Destroy(col); }
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }
    }
}
