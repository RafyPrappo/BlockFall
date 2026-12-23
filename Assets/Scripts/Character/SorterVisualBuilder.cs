using UnityEngine;

namespace BlockFall.Character
{

    /// <summary>
    /// Builds "The Sorter" at runtime from Unity primitives — no model asset needed.
    /// Chunky stylized warehouse worker, ~2 heads tall, BIG yellow hard hat so the
    /// headbutt reads at small size. Teal shirt, orange hi-vis vest with silver
    /// stripes, navy work pants, brown boots, work gloves, determined face.
    ///
    /// Attach this to the Player GameObject (next to PlayerController).
    /// It only ADDS a child visual ("SorterVisual"); it does not touch physics.
    /// Local space: origin = capsule centre, feet at y = -1, hat top at y ~= +1.05,
    /// face looks toward -Z (toward the orthographic camera).
    /// SorterAnimator drives the part references exposed here.
    /// </summary>
    public class SorterVisualBuilder : MonoBehaviour
    {
        [Tooltip("If true, hides MeshRenderers that were already on this object (e.g. the placeholder capsule). Default off so nothing changes until you ask.")]
        public bool hideExistingRenderers = false;

        [Tooltip("Overall visual scale. 1 = fills the 2-unit capsule.")]
        public float visualScale = 1f;

        // Part references (filled in Awake, used by SorterAnimator).
        public Transform VisualRoot { get; private set; }
        public Transform Body { get; private set; }        // squash/stretch group (feet-anchored)
        public Transform HeadGroup { get; private set; }   // pivot at neck
        public Transform Hat { get; private set; }
        public Renderer HatRenderer { get; private set; }
        public Transform EyeL { get; private set; }
        public Transform EyeR { get; private set; }
        public Transform ArmL { get; private set; }        // pivot at shoulder
        public Transform ArmR { get; private set; }
        public Transform LegL { get; private set; }        // pivot at hip
        public Transform LegR { get; private set; }
        public Renderer[] AllRenderers { get; private set; }

        // Palette (matches the approved preview).
        static readonly Color Skin    = new Color(0.85f, 0.58f, 0.40f);
        static readonly Color HatYellow = new Color(1.00f, 0.78f, 0.10f);
        static readonly Color ShirtTeal = new Color(0.08f, 0.48f, 0.52f);
        static readonly Color VestOrange = new Color(1.00f, 0.45f, 0.08f);
        static readonly Color Silver  = new Color(0.85f, 0.88f, 0.90f);
        static readonly Color PantsNavy = new Color(0.12f, 0.16f, 0.32f);
        static readonly Color BootBrown = new Color(0.35f, 0.20f, 0.10f);
        static readonly Color Glove   = new Color(0.55f, 0.38f, 0.20f);
        static readonly Color Dark    = new Color(0.08f, 0.07f, 0.07f);
        static readonly Color White   = Color.white;

        Material matSkin, matHat, matShirt, matVest, matSilver, matPants, matBoot, matGlove, matDark, matWhite;

        void Awake()
        {
            Build();
        }

        public void Build()
        {
            if (VisualRoot != null) return; // already built

            matSkin = BlockFallMaterials.Make(Skin, 0.15f);
            matHat = BlockFallMaterials.Make(HatYellow, 0.55f);
            matShirt = BlockFallMaterials.Make(ShirtTeal);
            matVest = BlockFallMaterials.Make(VestOrange, 0.35f);
            matSilver = BlockFallMaterials.Make(Silver, 0.7f);
            matPants = BlockFallMaterials.Make(PantsNavy);
            matBoot = BlockFallMaterials.Make(BootBrown);
            matGlove = BlockFallMaterials.Make(Glove);
            matDark = BlockFallMaterials.Make(Dark, 0.1f);
            matWhite = BlockFallMaterials.Make(White, 0.2f);

            if (hideExistingRenderers)
            {
                foreach (Renderer r in GetComponents<Renderer>()) r.enabled = false;
            }

            VisualRoot = NewGroup("SorterVisual", transform, Vector3.zero);
            VisualRoot.localScale = Vector3.one * visualScale;

            // Body group is anchored at the feet so squash/stretch keeps feet planted.
            Body = NewGroup("Body", VisualRoot, new Vector3(0f, -1f, 0f));

            BuildLegs();
            BuildTorso();
            BuildArms();
            BuildHead();

            AllRenderers = VisualRoot.GetComponentsInChildren<Renderer>();
        }

        void BuildLegs()
        {
            // Hip pivots at y=0.62 above feet. Legs swing around Z (side view).
            LegL = NewGroup("LegL", Body, new Vector3(-0.17f, 0.62f, 0f));
            LegR = NewGroup("LegR", Body, new Vector3(0.17f, 0.62f, 0f));
            BuildOneLeg(LegL);
            BuildOneLeg(LegR);
        }

        void BuildOneLeg(Transform hip)
        {
            // Navy pant leg (chunky capsule).
            Part(PrimitiveType.Capsule, "PantLeg", hip,
                 new Vector3(0f, -0.26f, 0f), new Vector3(0.30f, 0.30f, 0.30f), matPants);
            // Brown boot: blocky, toe pointing toward camera-left/right via slight -Z offset.
            Part(PrimitiveType.Cube, "Boot", hip,
                 new Vector3(0f, -0.55f, -0.03f), new Vector3(0.30f, 0.16f, 0.42f), matBoot);
            // Boot sole stripe.
            Part(PrimitiveType.Cube, "BootSole", hip,
                 new Vector3(0f, -0.615f, -0.03f), new Vector3(0.32f, 0.05f, 0.44f), matDark);
        }

        void BuildTorso()
        {
            // Teal shirt torso (rounded box feel via scaled sphere + cube core).
            Part(PrimitiveType.Cube, "Torso", Body,
                 new Vector3(0f, 0.92f, 0f), new Vector3(0.72f, 0.62f, 0.46f), matShirt);
            // Belly roundness.
            Part(PrimitiveType.Sphere, "Belly", Body,
                 new Vector3(0f, 0.78f, -0.05f), new Vector3(0.70f, 0.55f, 0.48f), matShirt);

            // Orange hi-vis vest: two front panels + back panel, open at the chest centre.
            Part(PrimitiveType.Cube, "VestL", Body,
                 new Vector3(-0.20f, 0.94f, -0.20f), new Vector3(0.30f, 0.60f, 0.10f), matVest);
            Part(PrimitiveType.Cube, "VestR", Body,
                 new Vector3(0.20f, 0.94f, -0.20f), new Vector3(0.30f, 0.60f, 0.10f), matVest);
            Part(PrimitiveType.Cube, "VestBack", Body,
                 new Vector3(0f, 0.94f, 0.20f), new Vector3(0.74f, 0.60f, 0.08f), matVest);
            // Silver reflective stripes (horizontal, front + sides read in side view).
            Part(PrimitiveType.Cube, "StripeLow", Body,
                 new Vector3(0f, 0.76f, -0.21f), new Vector3(0.72f, 0.09f, 0.06f), matSilver);
            Part(PrimitiveType.Cube, "StripeHigh", Body,
                 new Vector3(0f, 1.06f, -0.21f), new Vector3(0.72f, 0.09f, 0.06f), matSilver);
            // Belt.
            Part(PrimitiveType.Cube, "Belt", Body,
                 new Vector3(0f, 0.62f, 0f), new Vector3(0.74f, 0.10f, 0.48f), matDark);
        }

        void BuildArms()
        {
            // Shoulder pivots; arms hang down, swing around Z.
            ArmL = NewGroup("ArmL", Body, new Vector3(-0.45f, 1.16f, 0f));
            ArmR = NewGroup("ArmR", Body, new Vector3(0.45f, 1.16f, 0f));
            BuildOneArm(ArmL);
            BuildOneArm(ArmR);
        }

        void BuildOneArm(Transform shoulder)
        {
            // Teal sleeve (upper arm).
            Part(PrimitiveType.Capsule, "Sleeve", shoulder,
                 new Vector3(0f, -0.16f, 0f), new Vector3(0.26f, 0.20f, 0.26f), matShirt);
            // Skin forearm.
            Part(PrimitiveType.Capsule, "Forearm", shoulder,
                 new Vector3(0f, -0.40f, 0f), new Vector3(0.22f, 0.18f, 0.22f), matSkin);
            // Work glove (chunky sphere).
            Part(PrimitiveType.Sphere, "Glove", shoulder,
                 new Vector3(0f, -0.60f, 0f), new Vector3(0.28f, 0.30f, 0.28f), matGlove);
        }

        void BuildHead()
        {
            // Neck pivot at top of torso.
            HeadGroup = NewGroup("HeadGroup", Body, new Vector3(0f, 1.24f, 0f));

            // Big head (chunky proportions).
            Part(PrimitiveType.Sphere, "Head", HeadGroup,
                 new Vector3(0f, 0.26f, 0f), new Vector3(0.62f, 0.58f, 0.56f), matSkin);
            // Jaw/chin block for a determined, square jaw.
            Part(PrimitiveType.Cube, "Jaw", HeadGroup,
                 new Vector3(0f, 0.05f, -0.10f), new Vector3(0.42f, 0.22f, 0.36f), matSkin);
            // Nose.
            Part(PrimitiveType.Sphere, "Nose", HeadGroup,
                 new Vector3(0f, 0.22f, -0.30f), new Vector3(0.13f, 0.13f, 0.13f), matSkin);
            // Ears.
            Part(PrimitiveType.Sphere, "EarL", HeadGroup,
                 new Vector3(-0.31f, 0.24f, 0f), new Vector3(0.10f, 0.14f, 0.10f), matSkin);
            Part(PrimitiveType.Sphere, "EarR", HeadGroup,
                 new Vector3(0.31f, 0.24f, 0f), new Vector3(0.10f, 0.14f, 0.10f), matSkin);

            // Eyes (white + pupil), blinked by scaling EyeL/EyeR.
            EyeL = BuildEye("EyeL", -0.14f);
            EyeR = BuildEye("EyeR", 0.14f);

            // Determined brows: angled down toward the centre.
            Transform browL = Part(PrimitiveType.Cube, "BrowL", HeadGroup,
                 new Vector3(-0.15f, 0.42f, -0.28f), new Vector3(0.20f, 0.05f, 0.04f), matDark);
            browL.localRotation = Quaternion.Euler(0f, 0f, -22f);
            Transform browR = Part(PrimitiveType.Cube, "BrowR", HeadGroup,
                 new Vector3(0.15f, 0.42f, -0.28f), new Vector3(0.20f, 0.05f, 0.04f), matDark);
            browR.localRotation = Quaternion.Euler(0f, 0f, 22f);

            // Gritted mouth: flat dark line with a white teeth strip.
            Part(PrimitiveType.Cube, "Mouth", HeadGroup,
                 new Vector3(0f, 0.02f, -0.29f), new Vector3(0.24f, 0.07f, 0.03f), matDark);
            Part(PrimitiveType.Cube, "Teeth", HeadGroup,
                 new Vector3(0f, 0.035f, -0.30f), new Vector3(0.20f, 0.035f, 0.02f), matWhite);

            BuildHat();
        }

        Transform BuildEye(string name, float x)
        {
            Transform eye = NewGroup(name, HeadGroup, new Vector3(x, 0.30f, -0.26f));
            Part(PrimitiveType.Sphere, "EyeWhite", eye,
                 Vector3.zero, new Vector3(0.15f, 0.17f, 0.08f), matWhite);
            Part(PrimitiveType.Sphere, "Pupil", eye,
                 new Vector3(0f, 0f, -0.045f), new Vector3(0.07f, 0.09f, 0.04f), matDark);
            return eye;
        }

        void BuildHat()
        {
            // BIG hard hat: dome + wide brim + centre ridge. This is the headbutt read.
            Hat = NewGroup("Hat", HeadGroup, new Vector3(0f, 0.46f, 0f));

            Renderer dome = PartRenderer(PrimitiveType.Sphere, "HatDome", Hat,
                 new Vector3(0f, 0.10f, 0f), new Vector3(0.78f, 0.52f, 0.74f), matHat);
            HatRenderer = dome;

            // Wide brim (flattened cylinder).
            Part(PrimitiveType.Cylinder, "HatBrim", Hat,
                 new Vector3(0f, -0.02f, 0f), new Vector3(0.95f, 0.045f, 0.90f), matHat);
            // Centre ridge running front-to-back.
            Part(PrimitiveType.Cube, "HatRidge", Hat,
                 new Vector3(0f, 0.34f, 0f), new Vector3(0.16f, 0.12f, 0.62f), matHat);
            // Front lamp/badge so the hat front reads in side view.
            Part(PrimitiveType.Cube, "HatBadge", Hat,
                 new Vector3(0f, 0.12f, -0.37f), new Vector3(0.18f, 0.14f, 0.05f), matSilver);
        }

        // ---- small construction helpers ----

        static Transform NewGroup(string name, Transform parent, Vector3 localPos)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        Transform Part(PrimitiveType type, string name, Transform parent,
                       Vector3 localPos, Vector3 localScale, Material mat)
        {
            return PartRenderer(type, name, parent, localPos, localScale, mat).transform;
        }

        Renderer PartRenderer(PrimitiveType type, string name, Transform parent,
                              Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            // Visual only: never collide with blocks/player physics.
            Collider col = go.GetComponent<Collider>();
            if (col != null) { col.enabled = false; Destroy(col); }
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }
    }
}
