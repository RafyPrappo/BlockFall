using BlockFall.Character;
using UnityEngine;

namespace BlockFall.Boxes
{

    /// <summary>
    /// Builds each box type's look from primitives + flat icon marks — no textures.
    /// Usage:
    ///   GameObject visual = BoxVisualBuilder.Build(BoxType.Fire, blockTransform);
    /// The visual is a child named "BoxVisual" so BoxFallAnimator can wobble/squash
    /// it without touching the block's physics/position. Front face looks toward
    /// -Z (the camera). Default size 1.14 matches the 1.2 grid cell.
    /// </summary>
    public static class BoxVisualBuilder
    {
        public const float DefaultSize = 1.14f; // columnWidth 1.2 minus small gap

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
                case BoxType.Light:     BuildPlain(root.transform, s, front,
                                            new Color(1f, 0.82f, 0.20f), "L"); break;
                case BoxType.Medium:    BuildPlain(root.transform, s, front,
                                            new Color(0.10f, 0.62f, 0.62f), "M"); break;
                case BoxType.HeavyIron: BuildHeavyIron(root.transform, s, front); break;
                case BoxType.Fire:      BuildFire(root.transform, s, front); break;
                case BoxType.Ice:       BuildIce(root.transform, s, front); break;
                case BoxType.Radiation: BuildRadiation(root.transform, s, front); break;
                case BoxType.Magnetic:  BuildMagnetic(root.transform, s, front); break;
            }
            return root;
        }

        // ---------- individual box looks ----------

        static void BuildUseful(Transform root, float s, float front)
        {
            Material cardboard = BlockFallMaterials.Make(new Color(0.76f, 0.58f, 0.36f), 0.1f);
            Material tape = BlockFallMaterials.Make(new Color(0.88f, 0.80f, 0.62f), 0.3f);
            Material green = BlockFallMaterials.MakeEmissive(
                new Color(0.20f, 0.75f, 0.30f), new Color(0.1f, 0.6f, 0.2f), 0.6f);

            Cube(root, "Body", Vector3.zero, new Vector3(s, s, s), cardboard);
            // Tape cross over the top/front.
            Cube(root, "TapeV", new Vector3(0f, 0f, front), new Vector3(s * 0.18f, s, 0.02f), tape);
            Cube(root, "TapeTop", new Vector3(0f, s * 0.5f + 0.005f, 0f),
                 new Vector3(s * 0.18f, 0.02f, s), tape);
            // Green check mark (two angled bars).
            Transform shortBar = Cube(root, "CheckShort",
                new Vector3(-s * 0.16f, -s * 0.06f, front - 0.015f),
                new Vector3(s * 0.30f, s * 0.11f, 0.02f), green);
            shortBar.localRotation = Quaternion.Euler(0f, 0f, 45f);
            Transform longBar = Cube(root, "CheckLong",
                new Vector3(s * 0.10f, s * 0.05f, front - 0.015f),
                new Vector3(s * 0.52f, s * 0.11f, 0.02f), green);
            longBar.localRotation = Quaternion.Euler(0f, 0f, -50f);
        }

        static void BuildPlain(Transform root, float s, float front, Color color, string label)
        {
            Material body = BlockFallMaterials.Make(color, 0.35f);
            Material edge = BlockFallMaterials.Make(color * 0.72f, 0.35f);
            Cube(root, "Body", Vector3.zero, new Vector3(s, s, s), body);
            EdgeFrame(root, s, front, edge);
            // Weight label as simple bars: L = 1 bar, M = 2 bars.
            int bars = label == "L" ? 1 : 2;
            Material mark = BlockFallMaterials.Make(new Color(0.15f, 0.13f, 0.10f), 0.2f);
            for (int i = 0; i < bars; i++)
            {
                float y = (i - (bars - 1) * 0.5f) * s * 0.22f;
                Cube(root, "WeightBar" + i, new Vector3(0f, y, front - 0.01f),
                     new Vector3(s * 0.42f, s * 0.10f, 0.02f), mark);
            }
        }

        static void BuildHeavyIron(Transform root, float s, float front)
        {
            Material iron = BlockFallMaterials.Make(new Color(0.23f, 0.24f, 0.27f), 0.65f);
            Material band = BlockFallMaterials.Make(new Color(0.12f, 0.12f, 0.14f), 0.7f);
            Material rivet = BlockFallMaterials.Make(new Color(0.65f, 0.68f, 0.72f), 0.8f);

            Cube(root, "Body", Vector3.zero, new Vector3(s, s, s), iron);
            // Metal bands wrapping front.
            Cube(root, "BandV", new Vector3(0f, 0f, front), new Vector3(s * 0.16f, s, 0.03f), band);
            Cube(root, "BandH", new Vector3(0f, 0f, front), new Vector3(s, s * 0.16f, 0.03f), band);
            // Rivets in the corners.
            float c = s * 0.38f;
            foreach (Vector2 p in new[] { new Vector2(-c, -c), new Vector2(c, -c),
                                          new Vector2(-c, c), new Vector2(c, c) })
            {
                Sphere(root, "Rivet", new Vector3(p.x, p.y, front - 0.01f),
                       new Vector3(s * 0.11f, s * 0.11f, s * 0.06f), rivet);
            }
        }

        static void BuildFire(Transform root, float s, float front)
        {
            Material body = BlockFallMaterials.MakeEmissive(
                new Color(0.78f, 0.16f, 0.10f), new Color(0.9f, 0.25f, 0.05f), 0.9f);
            Material flameOuter = BlockFallMaterials.MakeEmissive(
                new Color(1f, 0.45f, 0.08f), new Color(1f, 0.4f, 0.05f), 1.8f);
            Material flameInner = BlockFallMaterials.MakeEmissive(
                new Color(1f, 0.85f, 0.30f), new Color(1f, 0.8f, 0.25f), 2.2f);

            Cube(root, "Body", Vector3.zero, new Vector3(s, s, s), body);
            EdgeFrame(root, s, front, BlockFallMaterials.Make(new Color(0.45f, 0.08f, 0.05f), 0.3f));
            // Flame mark: stretched spheres, outer orange, inner yellow.
            Sphere(root, "FlameOuter", new Vector3(0f, s * 0.02f, front - 0.02f),
                   new Vector3(s * 0.42f, s * 0.62f, 0.06f), flameOuter);
            Sphere(root, "FlameTip", new Vector3(s * 0.08f, s * 0.30f, front - 0.02f),
                   new Vector3(s * 0.20f, s * 0.34f, 0.05f), flameOuter);
            Sphere(root, "FlameInner", new Vector3(0f, -s * 0.08f, front - 0.045f),
                   new Vector3(s * 0.24f, s * 0.36f, 0.05f), flameInner);
        }

        static void BuildIce(Transform root, float s, float front)
        {
            Material body = BlockFallMaterials.Make(new Color(0.72f, 0.92f, 0.97f), 0.85f);
            Material crystal = BlockFallMaterials.MakeEmissive(
                new Color(0.85f, 0.97f, 1f), new Color(0.4f, 0.8f, 0.95f), 0.7f);
            Material deep = BlockFallMaterials.Make(new Color(0.30f, 0.65f, 0.85f), 0.6f);

            Cube(root, "Body", Vector3.zero, new Vector3(s, s, s), body);
            EdgeFrame(root, s, front, deep);
            // Crystal corners: small rotated cubes poking out.
            float c = s * 0.44f;
            foreach (Vector2 p in new[] { new Vector2(-c, -c), new Vector2(c, -c),
                                          new Vector2(-c, c), new Vector2(c, c) })
            {
                Transform shard = Cube(root, "Crystal",
                    new Vector3(p.x, p.y, front + 0.02f),
                    new Vector3(s * 0.20f, s * 0.20f, s * 0.20f), crystal);
                shard.localRotation = Quaternion.Euler(25f, 25f, 45f);
            }
            // Snowflake-ish centre mark: three crossed thin bars.
            for (int i = 0; i < 3; i++)
            {
                Transform bar = Cube(root, "FlakeBar" + i,
                    new Vector3(0f, 0f, front - 0.015f),
                    new Vector3(s * 0.52f, s * 0.07f, 0.02f), deep);
                bar.localRotation = Quaternion.Euler(0f, 0f, i * 60f);
            }
        }

        static void BuildRadiation(Transform root, float s, float front)
        {
            Material yellow = BlockFallMaterials.Make(new Color(0.98f, 0.80f, 0.10f), 0.3f);
            Material black = BlockFallMaterials.Make(new Color(0.08f, 0.08f, 0.08f), 0.3f);
            Material glow = BlockFallMaterials.MakeEmissive(
                new Color(0.35f, 0.95f, 0.35f), new Color(0.2f, 0.95f, 0.3f), 1.6f);

            Cube(root, "Body", Vector3.zero, new Vector3(s, s, s), yellow);
            // Black hazard stripes across the top and bottom edges of the front.
            for (int i = -2; i <= 2; i++)
            {
                foreach (float y in new[] { s * 0.40f, -s * 0.40f })
                {
                    Transform stripe = Cube(root, "HazardStripe",
                        new Vector3(i * s * 0.20f, y, front - 0.008f),
                        new Vector3(s * 0.10f, s * 0.20f, 0.02f), black);
                    stripe.localRotation = Quaternion.Euler(0f, 0f, 35f);
                }
            }
            // Glowing radiation trefoil: centre dot + three blades.
            Sphere(root, "RadCore", new Vector3(0f, 0f, front - 0.03f),
                   new Vector3(s * 0.14f, s * 0.14f, 0.05f), glow);
            for (int i = 0; i < 3; i++)
            {
                float angle = 90f + i * 120f;
                float rad = angle * Mathf.Deg2Rad;
                Vector3 pos = new Vector3(Mathf.Cos(rad), Mathf.Sin(rad), 0f) * s * 0.22f;
                pos.z = front - 0.03f;
                Transform blade = Cube(root, "RadBlade" + i, pos,
                    new Vector3(s * 0.26f, s * 0.13f, 0.03f), glow);
                blade.localRotation = Quaternion.Euler(0f, 0f, angle);
            }
        }

        static void BuildMagnetic(Transform root, float s, float front)
        {
            Material body = BlockFallMaterials.Make(new Color(0.45f, 0.25f, 0.72f), 0.45f);
            Material magnetRed = BlockFallMaterials.MakeEmissive(
                new Color(0.85f, 0.15f, 0.15f), new Color(0.7f, 0.1f, 0.1f), 0.5f);
            Material tipWhite = BlockFallMaterials.Make(Color.white, 0.4f);

            Cube(root, "Body", Vector3.zero, new Vector3(s, s, s), body);
            EdgeFrame(root, s, front, BlockFallMaterials.Make(new Color(0.28f, 0.14f, 0.48f), 0.4f));
            // Horseshoe magnet mark built from three bars (U shape, opening down).
            float w = s * 0.16f;          // bar thickness
            float armX = s * 0.20f;       // arm offset from centre
            Cube(root, "MagnetTop", new Vector3(0f, s * 0.22f, front - 0.02f),
                 new Vector3(armX * 2f + w, w, 0.04f), magnetRed);
            Cube(root, "MagnetArmL", new Vector3(-armX, -s * 0.02f, front - 0.02f),
                 new Vector3(w, s * 0.50f, 0.04f), magnetRed);
            Cube(root, "MagnetArmR", new Vector3(armX, -s * 0.02f, front - 0.02f),
                 new Vector3(w, s * 0.50f, 0.04f), magnetRed);
            // Silver/white pole tips.
            Cube(root, "MagnetTipL", new Vector3(-armX, -s * 0.30f, front - 0.02f),
                 new Vector3(w, s * 0.14f, 0.045f), tipWhite);
            Cube(root, "MagnetTipR", new Vector3(armX, -s * 0.30f, front - 0.02f),
                 new Vector3(w, s * 0.14f, 0.045f), tipWhite);
        }

        // ---------- helpers ----------

        static void EdgeFrame(Transform root, float s, float front, Material mat)
        {
            float t = s * 0.07f;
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
            return go.transform;
        }
    }
}
