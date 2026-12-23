using UnityEngine;

namespace BlockFall.Companions
{
    /// <summary>
    /// The named parts CompanionAnimator poses. Rusty and Bolts are built
    /// differently (round vs boxy) but expose the same part contract, the
    /// same way SorterAnimator poses SorterVisualBuilder's parts.
    /// Local space for both companions: origin at the feet (ground top),
    /// face toward -Z (the orthographic camera), total height ~1.9.
    /// </summary>
    public class CompanionVisualParts
    {
        public Transform Root;          // whole visual (facing yaw lives on the GameObject)
        public Transform Body;          // feet-anchored squash/stretch + hop group
        public Transform HeadGroup;     // pivot at the neck
        public Transform EyeGroup;      // the one big eye; scaled Y to blink
        public Transform Pupil;         // offset inside the eye to look around
        public Transform EyeX;          // crossed bars, shown while hurt/offline
        public Transform EyeSpiral;     // dotted spiral, shown while rebooting
        public Transform BrowL;
        public Transform BrowR;
        public Transform ArmL;          // pivot at shoulder, hangs down
        public Transform ArmR;
        public Transform Antenna;       // pivot at base, wobbles
        public Renderer AntennaTipRenderer;
        public Transform AccentPivot;   // Rusty: gauge needle. Bolts: chest gear.
        public bool AccentSpins;        // true = continuous spin, false = needle wiggle
        public Renderer[] AllRenderers;
    }

    /// <summary>Implemented by RustyVisualBuilder and BoltsVisualBuilder so
    /// CompanionAnimator can pose either without knowing which it is.</summary>
    public interface ICompanionVisual
    {
        CompanionVisualParts Parts { get; }
    }

    /// <summary>
    /// Primitive-construction helpers shared by the companion and drone
    /// builders. Same approach as SorterVisualBuilder: code-built parts,
    /// colliders stripped, shadows off, materials via BlockFallMaterials
    /// (2D-renderer-safe shaders).
    /// </summary>
    public static class CompanionPrimitives
    {
        public static Transform NewGroup(string name, Transform parent, Vector3 localPos)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        public static Transform Part(PrimitiveType type, string name, Transform parent,
                                     Vector3 localPos, Vector3 localScale, Material mat)
        {
            return PartRenderer(type, name, parent, localPos, localScale, mat).transform;
        }

        public static Renderer PartRenderer(PrimitiveType type, string name, Transform parent,
                                            Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            // Visual only: never collide with blocks/player physics.
            Collider col = go.GetComponent<Collider>();
            if (col != null) { col.enabled = false; Object.Destroy(col); }
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        /// <summary>
        /// Builds the shared big expressive eye: white, coloured iris,
        /// pupil with highlight, plus the hidden X and spiral overlays the
        /// animator toggles for hurt/reboot. Returns the eye group; pupil,
        /// X and spiral come back through the out parameters.
        /// eyeSize is the white's diameter; iris/pupil scale from it.
        /// </summary>
        public static Transform BuildBigEye(Transform parent, Vector3 localPos, float eyeSize,
                                            Material matWhite, Material matIris, Material matDark,
                                            Material matX,
                                            out Transform pupil, out Transform eyeX,
                                            out Transform eyeSpiral)
        {
            Transform eye = NewGroup("Eye", parent, localPos);
            Part(PrimitiveType.Sphere, "EyeWhite", eye, Vector3.zero,
                 new Vector3(eyeSize, eyeSize * 1.12f, eyeSize * 0.45f), matWhite);
            Part(PrimitiveType.Sphere, "Iris", eye, new Vector3(0f, 0f, -eyeSize * 0.16f),
                 new Vector3(eyeSize * 0.58f, eyeSize * 0.68f, eyeSize * 0.24f), matIris);
            pupil = NewGroup("Pupil", eye, new Vector3(0f, 0f, -eyeSize * 0.26f));
            Part(PrimitiveType.Sphere, "PupilBall", pupil, Vector3.zero,
                 new Vector3(eyeSize * 0.30f, eyeSize * 0.40f, eyeSize * 0.16f), matDark);
            Part(PrimitiveType.Sphere, "Highlight", pupil,
                 new Vector3(eyeSize * 0.10f, eyeSize * 0.14f, -eyeSize * 0.07f),
                 new Vector3(eyeSize * 0.13f, eyeSize * 0.13f, eyeSize * 0.06f), matWhite);

            // Hurt/offline X: two crossed bars in front of the eye.
            eyeX = NewGroup("EyeX", eye, new Vector3(0f, 0f, -eyeSize * 0.34f));
            Transform barA = Part(PrimitiveType.Cube, "XBarA", eyeX, Vector3.zero,
                 new Vector3(eyeSize * 0.85f, eyeSize * 0.16f, eyeSize * 0.08f), matX);
            barA.localRotation = Quaternion.Euler(0f, 0f, 45f);
            Transform barB = Part(PrimitiveType.Cube, "XBarB", eyeX, Vector3.zero,
                 new Vector3(eyeSize * 0.85f, eyeSize * 0.16f, eyeSize * 0.08f), matX);
            barB.localRotation = Quaternion.Euler(0f, 0f, -45f);
            eyeX.gameObject.SetActive(false);

            // Reboot spiral: dots winding outward, animator spins the group.
            eyeSpiral = NewGroup("EyeSpiral", eye, new Vector3(0f, 0f, -eyeSize * 0.34f));
            for (int i = 0; i < 9; i++)
            {
                float t = i / 8f;
                float angle = t * Mathf.PI * 3.2f;
                float radius = eyeSize * 0.38f * t;
                Part(PrimitiveType.Sphere, "SpiralDot" + i, eyeSpiral,
                     new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f),
                     Vector3.one * eyeSize * 0.13f, matDark);
            }
            eyeSpiral.gameObject.SetActive(false);
            return eye;
        }
    }
}
