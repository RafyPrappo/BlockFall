using BlockFall.Character;
using UnityEngine;

namespace BlockFall.Environment
{

    /// <summary>
    /// Layered side-view warehouse built from primitives at runtime:
    /// back wall + high windows with light shafts, shelf silhouettes with
    /// crates (two depth layers), hanging lamps, ceiling conveyor rail,
    /// floor with hazard-stripe edges + column lane markings aligned to the
    /// grid (8 cols x 1.2 = 9.6 drop zone), glowing side-zone pads
    /// (left warm orange/Rusty, right blue/Bolts at x=+/-6.3), and a big
    /// back-wall screen where The Optimizer's red eye tracks the player.
    /// Subtle parallax by player X. Toggle with `enabled` / SetVisible.
    /// Attach to an empty GameObject (BF_Background) in GameScene or MainMenu.
    /// </summary>
    public class WarehouseBackground : MonoBehaviour
    {
        [Header("Layout (match GridManager)")]
        public float dropZoneHalfWidth = 4.8f;   // 8 cols x 1.2 / 2
        public float zoneCenterX = 6.3f;
        public float zoneWidth = 2.2f;
        public bool showZonePads = true;
        public bool showOptimizerEye = true;

        Transform farLayer, midLayer, nearLayer;
        Transform pupil;
        Transform player;
        float eyeBaseX;

        static readonly Color Wall = new Color(0.13f, 0.16f, 0.22f);
        static readonly Color WallPanel = new Color(0.16f, 0.20f, 0.27f);
        static readonly Color Shelf = new Color(0.10f, 0.12f, 0.17f);
        static readonly Color ShelfFar = new Color(0.18f, 0.22f, 0.30f);
        static readonly Color Floor = new Color(0.20f, 0.22f, 0.26f);
        static readonly Color Stripe = new Color(0.95f, 0.75f, 0.15f);
        static readonly Color Lane = new Color(0.45f, 0.55f, 0.65f, 0.55f);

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
            // Gentle parallax: far layers drift least.
            if (farLayer != null) farLayer.localPosition = new Vector3(-px * 0.03f, 0f, 0f);
            if (midLayer != null) midLayer.localPosition = new Vector3(-px * 0.06f, 0f, 0f);
            // The Optimizer watches you.
            if (pupil != null)
            {
                float target = Mathf.Clamp(px * 0.16f, -0.85f, 0.85f);
                Vector3 pos = pupil.localPosition;
                pos.x = Mathf.Lerp(pos.x, eyeBaseX + target, Time.deltaTime * 3f);
                pupil.localPosition = pos;
            }
        }

        void Build()
        {
            farLayer = Group("BF_BG_Far", 6f);
            midLayer = Group("BF_BG_Mid", 4f);
            nearLayer = Group("BF_BG_Near", 2.2f);

            // Back wall (design rect 16 x 9.6, focus y 4.8 -> wall -0.5..9.8)
            Box(farLayer, "Wall", new Vector3(0f, 4.65f, 0f), new Vector3(17f, 10.3f, 0.2f), Wall);
            for (int i = -3; i <= 3; i++)
                Box(farLayer, "WallPanel", new Vector3(i * 2.4f, 4.65f, -0.12f),
                    new Vector3(0.08f, 10.3f, 0.05f), WallPanel);

            // High windows + light shafts
            Material windowMat = BlockFallMaterials.MakeEmissive(
                new Color(0.55f, 0.75f, 0.90f), new Color(0.45f, 0.65f, 0.85f), 0.9f);
            Material shaftMat = BlockFallMaterials.MakeTransparent(new Color(0.75f, 0.85f, 1f, 0.05f));
            foreach (float wx in new[] { -6.4f, -3.2f, 3.2f, 6.4f })
            {
                Box(farLayer, "Window", new Vector3(wx, 8.55f, -0.15f),
                    new Vector3(2.2f, 1.15f, 0.06f), windowMat);
                Box(farLayer, "WindowBarV", new Vector3(wx, 8.55f, -0.20f),
                    new Vector3(0.07f, 1.15f, 0.05f), Wall);
                Box(farLayer, "WindowBarH", new Vector3(wx, 8.55f, -0.20f),
                    new Vector3(2.2f, 0.07f, 0.05f), Wall);
                Transform shaft = Box(midLayer, "LightShaft",
                    new Vector3(wx + 0.7f, 5.2f, 0f), new Vector3(1.7f, 6.4f, 0.05f), shaftMat);
                shaft.localRotation = Quaternion.Euler(0f, 0f, 12f);
            }

            if (showOptimizerEye) BuildOptimizerScreen();

            // Shelf silhouettes, far (lighter) + mid (darker), both sides.
            BuildShelves(farLayer, -7.6f, ShelfFar, 11);
            BuildShelves(farLayer, 7.6f, ShelfFar, 23);
            BuildShelves(midLayer, -7.9f, Shelf, 37);
            BuildShelves(midLayer, 7.9f, Shelf, 41);

            // Ceiling conveyor rail across the drop zone + hangers.
            Material railMat = BlockFallMaterials.Make(new Color(0.30f, 0.34f, 0.40f), 0.6f);
            Box(nearLayer, "ConveyorRail", new Vector3(0f, 9.05f, 0f),
                new Vector3(dropZoneHalfWidth * 2f + 1.6f, 0.22f, 0.5f), railMat);
            Box(nearLayer, "ConveyorStripe", new Vector3(0f, 8.90f, -0.26f),
                new Vector3(dropZoneHalfWidth * 2f + 1.6f, 0.08f, 0.04f), Stripe);
            for (int i = -4; i <= 4; i++)
                Box(nearLayer, "RailHanger", new Vector3(i * 1.2f, 9.45f, 0f),
                    new Vector3(0.08f, 0.6f, 0.08f), railMat);

            // Hanging lamps with glow discs.
            Material lampMat = BlockFallMaterials.MakeEmissive(
                new Color(1f, 0.9f, 0.65f), new Color(1f, 0.85f, 0.55f), 1.6f);
            Material glowMat = BlockFallMaterials.MakeTransparent(new Color(1f, 0.9f, 0.6f, 0.13f));
            foreach (float lx in new[] { -6.3f, 0f, 6.3f })
            {
                Box(nearLayer, "LampCord", new Vector3(lx, 9.35f, 0.4f),
                    new Vector3(0.05f, 0.7f, 0.05f), railMat);
                Sphere(nearLayer, "Lamp", new Vector3(lx, 8.95f, 0.4f),
                    new Vector3(0.42f, 0.30f, 0.42f), lampMat);
                Sphere(nearLayer, "LampGlow", new Vector3(lx, 8.95f, 0.35f),
                    new Vector3(1.5f, 1.1f, 0.2f), glowMat);
            }

            // Floor slab + hazard-stripe edges + lane markings per column.
            Box(nearLayer, "Floor", new Vector3(0f, -0.05f, 0.6f),
                new Vector3(16.4f, 0.4f, 2.6f), Floor);
            for (int i = -13; i <= 13; i++)
            {
                if (i % 2 != 0) continue;
                Transform s = Box(nearLayer, "HazardStripe",
                    new Vector3(i * 0.6f, 0.16f, -0.55f), new Vector3(0.34f, 0.03f, 0.34f), Stripe);
                s.localRotation = Quaternion.Euler(0f, 45f, 0f);
            }
            Material laneMat = BlockFallMaterials.MakeTransparent(Lane);
            for (int c = 0; c < 8; c++)
            {
                float x = -dropZoneHalfWidth + 0.6f + c * 1.2f;
                Box(nearLayer, "LaneMark", new Vector3(x, 0.16f, 0.55f),
                    new Vector3(1.05f, 0.025f, 1.5f), laneMat);
            }

            if (showZonePads)
            {
                BuildZonePad(-zoneCenterX, new Color(1f, 0.55f, 0.20f), "RustyPad");
                BuildZonePad(zoneCenterX, new Color(0.30f, 0.65f, 1f), "BoltsPad");
            }
        }

        void BuildOptimizerScreen()
        {
            Material frame = BlockFallMaterials.Make(new Color(0.08f, 0.09f, 0.12f), 0.5f);
            Material screen = BlockFallMaterials.MakeEmissive(
                new Color(0.10f, 0.05f, 0.08f), new Color(0.35f, 0.04f, 0.06f), 0.7f);
            Material eyeWhite = BlockFallMaterials.MakeEmissive(
                new Color(0.95f, 0.92f, 0.90f), new Color(0.9f, 0.85f, 0.8f), 0.55f);
            Material iris = BlockFallMaterials.MakeEmissive(
                new Color(0.90f, 0.12f, 0.12f), new Color(1f, 0.08f, 0.08f), 2.0f);
            Material pupilMat = BlockFallMaterials.Make(new Color(0.05f, 0.02f, 0.02f), 0.4f);

            Transform g = Group("BF_OptimizerScreen", 0f);
            g.SetParent(farLayer, false);
            g.localPosition = new Vector3(0f, 6.9f, -0.35f);
            Box(g, "ScreenFrame", Vector3.zero, new Vector3(4.6f, 2.5f, 0.12f), frame);
            Box(g, "Screen", new Vector3(0f, 0f, -0.08f), new Vector3(4.3f, 2.2f, 0.06f), screen);
            Sphere(g, "EyeWhite", new Vector3(0f, 0.1f, -0.16f),
                new Vector3(2.5f, 1.25f, 0.25f), eyeWhite);
            pupil = Group("Pupil", 0f);
            pupil.SetParent(g, false);
            pupil.localPosition = new Vector3(0f, 0.1f, -0.30f);
            eyeBaseX = 0f;
            Sphere(pupil, "Iris", Vector3.zero, new Vector3(0.72f, 0.72f, 0.2f), iris);
            Sphere(pupil, "PupilCore", new Vector3(0f, 0f, -0.10f),
                new Vector3(0.34f, 0.34f, 0.15f), pupilMat);
            // Scan lines under the eye.
            for (int i = 0; i < 3; i++)
                Box(g, "ScanLine", new Vector3(0f, -0.78f - i * 0.16f, -0.12f),
                    new Vector3(3.6f - i * 0.7f, 0.05f, 0.04f),
                    BlockFallMaterials.MakeEmissive(new Color(0.8f, 0.15f, 0.15f),
                        new Color(0.9f, 0.1f, 0.1f), 1.1f));
        }

        void BuildZonePad(float cx, Color color, string name)
        {
            Material pad = BlockFallMaterials.MakeEmissive(color * 0.55f, color, 0.85f);
            Material edge = BlockFallMaterials.MakeEmissive(color, color, 1.5f);
            Box(nearLayer, name, new Vector3(cx, 0.17f, 0.35f),
                new Vector3(zoneWidth, 0.05f, 1.9f), pad);
            Box(nearLayer, name + "EdgeL", new Vector3(cx - zoneWidth * 0.5f, 0.20f, 0.35f),
                new Vector3(0.09f, 0.06f, 1.9f), edge);
            Box(nearLayer, name + "EdgeR", new Vector3(cx + zoneWidth * 0.5f, 0.20f, 0.35f),
                new Vector3(0.09f, 0.06f, 1.9f), edge);
            // Soft light column so the delivery spot reads from across the floor.
            Material beam = BlockFallMaterials.MakeTransparent(
                new Color(color.r, color.g, color.b, 0.04f));
            Box(nearLayer, name + "Beam", new Vector3(cx, 2.2f, 0.7f),
                new Vector3(zoneWidth * 0.9f, 4.2f, 0.1f), beam);
        }

        void BuildShelves(Transform parent, float cx, Color color, int seed)
        {
            System.Random rng = new System.Random(seed);
            Material shelfMat = BlockFallMaterials.Make(color, 0.3f);
            Color[] crateColors =
            {
                new Color(0.45f, 0.36f, 0.24f), new Color(0.30f, 0.42f, 0.48f),
                new Color(0.50f, 0.32f, 0.22f), new Color(0.35f, 0.45f, 0.32f),
            };
            for (int level = 0; level < 4; level++)
            {
                float y = 0.9f + level * 1.85f;
                Box(parent, "ShelfBoard", new Vector3(cx, y, 0f),
                    new Vector3(2.6f, 0.12f, 0.7f), shelfMat);
                int crates = 2 + rng.Next(2);
                for (int i = 0; i < crates; i++)
                {
                    float w = 0.55f + (float)rng.NextDouble() * 0.45f;
                    float h = 0.55f + (float)rng.NextDouble() * 0.6f;
                    float x = cx - 0.95f + i * 0.85f + (float)rng.NextDouble() * 0.15f;
                    Color cc = crateColors[rng.Next(crateColors.Length)];
                    Box(parent, "ShelfCrate", new Vector3(x, y + 0.06f + h * 0.5f, 0f),
                        new Vector3(w, h, 0.6f), BlockFallMaterials.Make(cc, 0.25f));
                }
            }
            foreach (float ux in new[] { cx - 1.28f, cx + 1.28f })
                Box(parent, "ShelfUpright", new Vector3(ux, 3.6f, 0f),
                    new Vector3(0.12f, 7.4f, 0.7f), shelfMat);
        }

        // ---------- primitive helpers ----------

        Transform Group(string name, float z)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, z);
            return go.transform;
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
