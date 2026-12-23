using UnityEngine;

namespace BlockFall.Character
{

    /// <summary>
    /// Builds "The Sorter" at runtime from Unity primitives — no model asset needed.
    /// Stylised-real warehouse worker (AAA direction: 3D bevelled model on a
    /// limited movement plane): longer limbs, smaller head, narrower torso
    /// than the old chunky build, still with a BIG yellow hard hat so the
    /// headbutt reads at small size. Teal shirt, orange hi-vis vest with silver
    /// stripes, navy work pants, brown boots, work gloves, determined face.
    /// Surfaces carry generated textures (Assets/Resources/Textures/
    /// sorter_*: vest weave, shirt fabric, denim, skin, hat, leather, plus
    /// a transparent face-detail overlay with stubble/cheek shading);
    /// flat palette colours remain the no-texture fallback. Proportions
    /// sit around the animator's hard-coded pivots (HeadGroup y=1.24,
    /// Hat y=0.46, feet-anchored Body). Legs are 2-bone (hip y=0.74,
    /// thigh 0.36, knee child at y=-0.36, shin + boot with toe +X) and
    /// arms have elbow joints, so the run cycle bends instead of
    /// swinging stiff limbs. The primitive rig is the procedural fallback visual;
    /// a real Animator + .fbx model replaces it when assigned
    /// (SorterAnimator drives standard Animator parameters then).
    /// A slightly larger dark backing silhouette behind the body gives an
    /// outline read against the busy warehouse.
    ///
    /// Attach this to the Player GameObject (next to PlayerController).
    /// It only ADDS a child visual ("SorterVisual"); it does not touch physics.
    /// The visual is scaled 1.18x over the 2-unit capsule (visual only:
    /// collider, jump and headbutt reach are unchanged) and lifted so the
    /// feet stay planted at capsule y = -1. Hat top lands at y ~= +1.53.
    /// Spacious-framing pass: 1.35 -> 1.18 so the Sorter reads smaller
    /// against the stage (~25% of screen height on the 18.0 x 10.125
    /// arena rect, was ~30% pre-spacious); collider/jump/headbutt
    /// reach are untouched.
    /// Face looks toward -Z (toward the orthographic camera).
    /// Depth pass: same fake light rig as the boxes (BlockFallMaterials
    /// key top-left warm / rim right cool) — key highlights on the hat
    /// dome, shoulder and boot toes, cool rim strips down the right
    /// silhouette (hat, cheek, arm, leg), AO under the brim/chin/belt,
    /// and a two-layer contact shadow offset down-right.
    /// Also owns a ground blob shadow (raycast down, shrinks/fades with
    /// height) kept OUTSIDE VisualRoot so squash/flips/flashes skip it.
    /// SorterAnimator drives the part references exposed here.
    /// </summary>
    public class SorterVisualBuilder : MonoBehaviour
    {
        [Tooltip("If true, hides MeshRenderers that were already on this object (e.g. the placeholder capsule). Default off so nothing changes until you ask.")]
        public bool hideExistingRenderers = false;

        [Tooltip("Overall visual scale. 1 = fills the 2-unit capsule; 1.18 = smaller against the arena stage, feet stay planted.")]
        public float visualScale = 1.18f;

        [Tooltip("OFF by default: bold-outline sprite Sorter is the shipped visual. Enable only with a production Humanoid FBX; the Kenney placeholder model is not used.")]
        public bool useFbxModel = false;

        [Tooltip("Humanoid FBX prefab (Assets/_Project/Models/Sorter/). Only used when useFbxModel is enabled.")]
        public GameObject characterModelPrefab;
        public bool UsingModel { get; private set; }
        public Animator ModelAnimator { get; private set; }
        public SpriteBillboard Billboard { get; private set; }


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
        public Transform ElbowL { get; private set; }      // child of ArmL
        public Transform ElbowR { get; private set; }      // child of ArmR
        public Transform LegL { get; private set; }        // pivot at hip (y=0.74)
        public Transform LegR { get; private set; }
        public Transform KneeL { get; private set; }       // child of LegL at (0,-0.36,0)
        public Transform KneeR { get; private set; }       // child of LegR at (0,-0.36,0)
        public Renderer[] AllRenderers { get; private set; }

        // Palette: deepened for contrast against the blue-grey warehouse
        // (all channels capped below white by BlockFallMaterials).
        static readonly Color Skin    = new Color(0.80f, 0.53f, 0.35f);
        static readonly Color HatYellow = new Color(0.94f, 0.72f, 0.08f);
        static readonly Color ShirtTeal = new Color(0.05f, 0.38f, 0.43f);
        static readonly Color VestOrange = new Color(0.94f, 0.62f, 0.11f); // #FF9F1C safety amber (capped 0.94)
        static readonly Color Silver  = new Color(0.80f, 0.84f, 0.87f);
        static readonly Color PantsNavy = new Color(0.09f, 0.12f, 0.27f);
        static readonly Color BootBrown = new Color(0.30f, 0.17f, 0.08f);
        static readonly Color Glove   = new Color(0.48f, 0.32f, 0.16f);
        static readonly Color Dark    = new Color(0.07f, 0.06f, 0.06f);
        static readonly Color White   = new Color(0.92f, 0.92f, 0.90f);
        static readonly Color Outline = new Color(0.078f, 0.094f, 0.141f); // #141824 ink

        Material matSkin, matHat, matShirt, matVest, matSilver, matPants, matBoot, matGlove, matDark, matWhite, matOutline;
        Transform shadowBlob;
        Transform shadowSoft;
        Material shadowMat;
        Material shadowSoftMat;

        void Awake()
        {
            Build();
        }

        public void Build()
        {
            if (VisualRoot != null) return; // already built

            // Textured surfaces: full-colour maps get a white tint,
            // neutral fabric/leather maps are tinted by the palette.
            matSkin = BlockFallMaterials.MakeTextured(
                "sorter_skin", Color.white, Skin, 0.15f);
            matHat = BlockFallMaterials.MakeTextured(
                "sorter_hat", Color.white, HatYellow, 0.55f);
            matShirt = BlockFallMaterials.MakeTextured(
                "sorter_shirt", ShirtTeal, ShirtTeal, 0.25f);
            matVest = BlockFallMaterials.MakeTextured(
                "sorter_vest", Color.white, VestOrange, 0.35f);
            matSilver = BlockFallMaterials.Make(Silver, 0.7f);
            matPants = BlockFallMaterials.MakeTextured(
                "sorter_pants", PantsNavy, PantsNavy, 0.25f);
            matBoot = BlockFallMaterials.MakeTextured(
                "sorter_leather", BootBrown, BootBrown, 0.3f);
            matGlove = BlockFallMaterials.MakeTextured(
                "sorter_leather", Glove, Glove, 0.3f);
            matDark = BlockFallMaterials.Make(Dark, 0.1f);
            matWhite = BlockFallMaterials.Make(White, 0.2f);
            matOutline = BlockFallMaterials.Make(Outline, 0.1f);

            if (hideExistingRenderers)
            {
                foreach (Renderer r in GetComponents<Renderer>()) r.enabled = false;
            }

            // Scale about a lifted root so the feet (local y=-1) stay at
            // capsule y=-1: rootY - visualScale = -1. SorterAnimator
            // overwrites root rotation/scale each frame but never its
            // position, so this offset survives; the backflip pivot sits
            // a little high, which reads fine.
            VisualRoot = NewGroup("SorterVisual", transform,
                new Vector3(0f, visualScale - 1f, -1.15f)); // always in front of boxes (z=0)
            VisualRoot.localScale = Vector3.one * visualScale;

            // Body group is anchored at the feet so squash/stretch keeps feet planted.
            Body = NewGroup("Body", VisualRoot, new Vector3(0f, -1f, 0f));

            // Real Humanoid FBX if present: skip ALL primitives.
            GameObject modelPrefab = !useFbxModel ? null
                : characterModelPrefab != null
                ? characterModelPrefab
                : Resources.Load<GameObject>("Models/Sorter");
            if (modelPrefab != null)
            {
                GameObject model = Instantiate(modelPrefab, Body);
                model.name = "SorterModel";
                model.transform.localPosition = Vector3.zero; // feet at Body y=-1 anchor
                model.transform.localRotation = Quaternion.Euler(0f, 90f, 0f); // face +X
                model.transform.localScale = Vector3.one;
                // Kenney FBX ships tiny + untextured in Unity (its
                // colormap.png is not beside the Resources copy, so
                // materials import white). Fix both at runtime:
                // assign colormap material, normalize height to
                // 2.1 local units (x visualScale 1.18 = ~2.48 world,
                // matching the sprite Sorter), feet planted at Body.
                Texture2D cmap = Resources.Load<Texture2D>("Textures/sorter_colormap");
                if (cmap != null)
                {
                    Shader sh = Shader.Find("Universal Render Pipeline/Lit")
                        ?? Shader.Find("Standard");
                    var mat = new Material(sh);
                    mat.mainTexture = cmap;
                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", cmap);
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
                    mat.color = Color.white;
                    foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
                    {
                        var mats = new Material[r.sharedMaterials.Length];
                        for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                        r.sharedMaterials = mats;
                        r.sortingOrder = 100;
                    }
                }
                Bounds b = default; bool hasB = false;
                foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
                {
                    if (!hasB) { b = r.bounds; hasB = true; }
                    else b.Encapsulate(r.bounds);
                }
                if (hasB && b.size.y > 0.001f)
                {
                    float s = 2.1f / (b.size.y / visualScale);
                    model.transform.localScale = Vector3.one * s;
                    // Re-measure, plant feet at Body origin, centre X/Z.
                    Bounds b2 = default; bool has2 = false;
                    foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
                    {
                        if (!has2) { b2 = r.bounds; has2 = true; }
                        else b2.Encapsulate(r.bounds);
                    }
                    Vector3 feet = Body.InverseTransformPoint(
                        new Vector3(b2.center.x, b2.min.y, b2.center.z));
                    model.transform.localPosition -= feet;
                }
                UsingModel = true;
                ModelAnimator = model.GetComponentInChildren<Animator>();
                if (ModelAnimator == null) ModelAnimator = model.AddComponent<Animator>();
                var ctrl = Resources.Load<RuntimeAnimatorController>("Animations/Sorter");
                if (ctrl != null) ModelAnimator.runtimeAnimatorController = ctrl;
                ModelAnimator.applyRootMotion = false;
                BuildShadow();
                AllRenderers = VisualRoot.GetComponentsInChildren<Renderer>();
                return;
            }

            BuildLegs();
            BuildOutline();
            BuildTorso();
            BuildArms();
            BuildHead();
            BuildShadow();

            AllRenderers = VisualRoot.GetComponentsInChildren<Renderer>();
            foreach (Renderer r in AllRenderers) r.sortingOrder = 100;

            // Default visual until a Humanoid FBX is assigned: the
            // bold-outline side-profile sprite (33 frames). The
            // front-facing primitive rig is only a fallback if the
            // sprite textures fail to load.
            Billboard = SpriteBillboard.Create(transform, "Sorter", "sorter",
                33, 3.15f, -1f, -1.15f, 101);
            if (Billboard != null)
                foreach (Renderer r in AllRenderers) r.enabled = false;
        }

        // Dark backing silhouette: same body plan, ~10% larger, pushed
        // behind (z+). In ortho this reads as a bold outline.
        void BuildOutline()
        {
            Transform o = NewGroup("Outline", Body, new Vector3(0f, 0f, 0.10f));
            // Outline legs split at the knee and parented to the
            // thigh/shin bones (z +0.10 behind), not the static
            // outline group, so the outline bends with the leg:
            // frozen outline legs were the 3D-fallback leg-split.
            Part(PrimitiveType.Capsule, "OutlineThighL", LegL,
                 new Vector3(0f, -0.18f, 0.10f), new Vector3(0.34f, 0.21f, 0.30f), matOutline);
            Part(PrimitiveType.Capsule, "OutlineThighR", LegR,
                 new Vector3(0f, -0.18f, 0.10f), new Vector3(0.34f, 0.21f, 0.30f), matOutline);
            Part(PrimitiveType.Capsule, "OutlineShinL", KneeL,
                 new Vector3(0f, -0.16f, 0.10f), new Vector3(0.31f, 0.20f, 0.30f), matOutline);
            Part(PrimitiveType.Capsule, "OutlineShinR", KneeR,
                 new Vector3(0f, -0.16f, 0.10f), new Vector3(0.31f, 0.20f, 0.30f), matOutline);
            // Boot outline follows the shin so the +X toe keeps its ink edge.
            Part(PrimitiveType.Cube, "OutlineBootL", KneeL,
                 new Vector3(0.06f, -0.31f, 0.10f), new Vector3(0.50f, 0.22f, 0.30f), matOutline);
            Part(PrimitiveType.Cube, "OutlineBootR", KneeR,
                 new Vector3(0.06f, -0.31f, 0.10f), new Vector3(0.50f, 0.22f, 0.30f), matOutline);
            Part(PrimitiveType.Cube, "OutlineTorso", o,
                 new Vector3(0f, 0.99f, 0f), new Vector3(0.74f, 0.70f, 0.30f), matOutline);
            Part(PrimitiveType.Capsule, "OutlineArmL", o,
                 new Vector3(-0.40f, 0.80f, 0f), new Vector3(0.31f, 0.50f, 0.28f), matOutline);
            Part(PrimitiveType.Capsule, "OutlineArmR", o,
                 new Vector3(0.40f, 0.80f, 0f), new Vector3(0.31f, 0.50f, 0.28f), matOutline);
            Part(PrimitiveType.Sphere, "OutlineHead", o,
                 new Vector3(0f, 1.52f, 0f), new Vector3(0.62f, 0.62f, 0.30f), matOutline);
            Part(PrimitiveType.Sphere, "OutlineHat", o,
                 new Vector3(0f, 1.82f, 0f), new Vector3(0.76f, 0.54f, 0.30f), matOutline);
            Part(PrimitiveType.Cylinder, "OutlineBrim", o,
                 new Vector3(0f, 1.68f, 0f), new Vector3(0.94f, 0.05f, 0.60f), matOutline);
        }

        void BuildShadow()
        {
            // Contact blob on the ground/stack below. Child of the Player
            // (not VisualRoot): no squash, flip or flash. Unique material
            // because alpha animates with height.
            // Two layers, offset down-right away from the key light:
            // soft wide halo under a tight dark core.
            shadowSoftMat = BlockFallMaterials.MakeTransparentUnique(
                new Color(0.02f, 0.03f, 0.05f, 0.15f));
            shadowSoft = MakeShadowBlob("SorterShadowSoft", shadowSoftMat,
                new Vector3(0.10f, -0.99f, 0.20f), new Vector3(1.55f, 0.13f, 0.34f));
            shadowMat = BlockFallMaterials.MakeTransparentUnique(
                new Color(0.02f, 0.03f, 0.05f, 0.34f));
            shadowBlob = MakeShadowBlob("SorterShadow", shadowMat,
                new Vector3(0.06f, -0.98f, 0.18f), new Vector3(1.02f, 0.12f, 0.30f));
        }

        Transform MakeShadowBlob(string name, Material mat, Vector3 pos, Vector3 scale)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(transform, false);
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

        void LateUpdate()
        {
            if (shadowBlob == null) return;
            // Cast down from the capsule centre; land the blob on the
            // first solid surface (floor or stack top), shrinking and
            // fading as the Sorter rises. Triggers (zones, falling
            // boxes) are ignored so it does not ride a falling box.
            Vector3 origin = transform.position + Vector3.up * 0.4f;
            RaycastHit hit;
            bool found = Physics.Raycast(origin, Vector3.down, out hit, 7f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            shadowBlob.gameObject.SetActive(found);
            if (shadowSoft != null) shadowSoft.gameObject.SetActive(found);
            if (!found) return;
            float height = Mathf.Max(0f, transform.position.y - 1f - hit.point.y);
            float f = Mathf.Clamp01(height / 3.2f);
            shadowBlob.position = new Vector3(transform.position.x,
                hit.point.y + 0.04f, transform.position.z + 0.18f);
            float w = Mathf.Lerp(1.05f, 0.55f, f);
            shadowBlob.localScale = new Vector3(w, 0.12f * (1f - f * 0.4f), 0.30f);
            shadowBlob.position += Vector3.right * 0.06f; // away from key
            Color c = shadowMat.color;
            c.a = Mathf.Lerp(0.36f, 0.13f, f);
            shadowMat.color = c;
            if (shadowMat.HasProperty("_BaseColor")) shadowMat.SetColor("_BaseColor", c);
            if (shadowSoft != null)
            {
                shadowSoft.position = new Vector3(transform.position.x + 0.11f,
                    hit.point.y + 0.03f, transform.position.z + 0.20f);
                shadowSoft.localScale = new Vector3(w * 1.55f,
                    0.13f * (1f - f * 0.4f), 0.34f);
                Color sc = shadowSoftMat.color;
                sc.a = Mathf.Lerp(0.16f, 0.06f, f);
                shadowSoftMat.color = sc;
                if (shadowSoftMat.HasProperty("_BaseColor"))
                    shadowSoftMat.SetColor("_BaseColor", sc);
            }
        }

        void BuildLegs()
        {
            // Hip pivots at y=0.74 above feet (longer legs, stylised-real
            // proportions). Legs swing around Z (side view).
            LegL = NewGroup("LegL", Body, new Vector3(-0.15f, 0.74f, 0f));
            LegR = NewGroup("LegR", Body, new Vector3(0.15f, 0.74f, 0f));
            KneeL = BuildOneLeg(LegL, "KneeL");
            KneeR = BuildOneLeg(LegR, "KneeR");
        }

        // 2-bone leg: thigh (0.36, hip -> knee) parented to the hip,
        // shin + boot parented to the knee child at (0,-0.36,0), so
        // SorterAnimator can bend the knee. Boot toe points +X (the
        // facing/run direction; root scale flips it when facing left).
        // Sole bottom: hip 0.74 - 0.36 (knee) - 0.38 = Body y=0.
        Transform BuildOneLeg(Transform hip, string kneeName)
        {
            // Thigh: navy pant capsule + darker inner shading strip +
            // cool rim down the right edge (same rig as the boxes).
            Part(PrimitiveType.Capsule, "PantThigh", hip,
                 new Vector3(0f, -0.18f, 0f), new Vector3(0.27f, 0.18f, 0.27f), matPants);
            Part(PrimitiveType.Cube, "ThighShade", hip,
                 new Vector3(0.085f, -0.18f, -0.11f), new Vector3(0.09f, 0.30f, 0.06f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(PantsNavy, 0.6f)));
            Part(PrimitiveType.Cube, "ThighRim", hip,
                 new Vector3(0.13f, -0.18f, -0.09f), new Vector3(0.04f, 0.30f, 0.05f),
                 BlockFallMaterials.Make(BlockFallMaterials.RimTint(PantsNavy, 1.9f)));

            Transform knee = NewGroup(kneeName, hip, new Vector3(0f, -0.36f, 0f));

            // Knee pad on the leading (+X) face of the joint.
            Part(PrimitiveType.Sphere, "KneePad", knee,
                 new Vector3(0.10f, 0f, -0.07f), new Vector3(0.12f, 0.20f, 0.20f), matDark);
            // Shin: slightly narrower pant capsule into the boot.
            Part(PrimitiveType.Capsule, "PantShin", knee,
                 new Vector3(0f, -0.16f, 0f), new Vector3(0.24f, 0.16f, 0.24f), matPants);
            Part(PrimitiveType.Cube, "ShinShade", knee,
                 new Vector3(0.075f, -0.16f, -0.10f), new Vector3(0.08f, 0.26f, 0.06f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(PantsNavy, 0.6f)));
            Part(PrimitiveType.Cube, "ShinRim", knee,
                 new Vector3(0.115f, -0.16f, -0.08f), new Vector3(0.04f, 0.26f, 0.05f),
                 BlockFallMaterials.Make(BlockFallMaterials.RimTint(PantsNavy, 1.9f)));
            // Brown boot: blocky, toe toward +X, lighter toe cap,
            // warm key tick on the boot top.
            Part(PrimitiveType.Cube, "Boot", knee,
                 new Vector3(0.06f, -0.30f, 0f), new Vector3(0.42f, 0.16f, 0.29f), matBoot);
            Part(PrimitiveType.Cube, "BootToe", knee,
                 new Vector3(0.25f, -0.315f, 0f), new Vector3(0.08f, 0.12f, 0.29f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(BootBrown, 1.45f)));
            Part(PrimitiveType.Cube, "BootKey", knee,
                 new Vector3(0.14f, -0.215f, 0f), new Vector3(0.20f, 0.035f, 0.14f),
                 BlockFallMaterials.Make(BlockFallMaterials.KeyTint(BootBrown, 1.5f)));
            // Boot sole stripe (sole bottom lands on Body y=0).
            Part(PrimitiveType.Cube, "BootSole", knee,
                 new Vector3(0.06f, -0.355f, 0f), new Vector3(0.44f, 0.05f, 0.31f), matDark);
            return knee;
        }

        void BuildTorso()
        {
            // Teal shirt torso (rounded box feel via scaled sphere + cube core).
            Part(PrimitiveType.Cube, "Torso", Body,
                 new Vector3(0f, 0.99f, 0f), new Vector3(0.62f, 0.58f, 0.42f), matShirt);
            // Belly roundness (flatter: stylised-real, not chunky).
            Part(PrimitiveType.Sphere, "Belly", Body,
                 new Vector3(0f, 0.87f, -0.04f), new Vector3(0.60f, 0.48f, 0.44f), matShirt);
            // Neck: fills the gap under the smaller head when it tilts.
            Part(PrimitiveType.Cylinder, "Neck", Body,
                 new Vector3(0f, 1.27f, 0f), new Vector3(0.20f, 0.09f, 0.20f), matSkin);

            // Orange hi-vis vest: two wide front panels + back panel, open
            // at the chest centre, darker side shade for form.
            Part(PrimitiveType.Cube, "VestL", Body,
                 new Vector3(-0.18f, 1.00f, -0.185f), new Vector3(0.30f, 0.58f, 0.11f), matVest);
            Part(PrimitiveType.Cube, "VestR", Body,
                 new Vector3(0.18f, 1.00f, -0.185f), new Vector3(0.30f, 0.58f, 0.11f), matVest);
            Part(PrimitiveType.Cube, "VestShadeR", Body,
                 new Vector3(0.30f, 1.00f, -0.195f), new Vector3(0.08f, 0.58f, 0.06f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(VestOrange, 0.68f)));
            Part(PrimitiveType.Cube, "VestBack", Body,
                 new Vector3(0f, 1.00f, 0.185f), new Vector3(0.66f, 0.58f, 0.08f), matVest);
            // Silver reflective stripes: two horizontal + verticals over
            // the shoulders (the classic hi-vis read at small size).
            Part(PrimitiveType.Cube, "StripeLow", Body,
                 new Vector3(0f, 0.84f, -0.245f), new Vector3(0.66f, 0.09f, 0.05f), matSilver);
            Part(PrimitiveType.Cube, "StripeHigh", Body,
                 new Vector3(0f, 1.13f, -0.245f), new Vector3(0.66f, 0.09f, 0.05f), matSilver);
            Part(PrimitiveType.Cube, "StripeVertL", Body,
                 new Vector3(-0.18f, 1.00f, -0.245f), new Vector3(0.08f, 0.58f, 0.05f), matSilver);
            Part(PrimitiveType.Cube, "StripeVertR", Body,
                 new Vector3(0.18f, 1.00f, -0.245f), new Vector3(0.08f, 0.58f, 0.05f), matSilver);
            // Zipper line + chest pocket.
            Part(PrimitiveType.Cube, "Zipper", Body,
                 new Vector3(0f, 1.00f, -0.225f), new Vector3(0.04f, 0.54f, 0.04f), matDark);
            Part(PrimitiveType.Cube, "Pocket", Body,
                 new Vector3(-0.18f, 0.97f, -0.255f), new Vector3(0.15f, 0.12f, 0.03f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(VestOrange, 0.78f)));
            // Key highlight on the left shoulder, cool rim down the
            // right silhouette, AO strip under the belt line.
            Part(PrimitiveType.Sphere, "ShoulderKey", Body,
                 new Vector3(-0.26f, 1.25f, -0.13f), new Vector3(0.27f, 0.12f, 0.19f),
                 BlockFallMaterials.Make(BlockFallMaterials.KeyTint(ShirtTeal, 1.55f)));
            Part(PrimitiveType.Cube, "TorsoRim", Body,
                 new Vector3(0.325f, 1.00f, -0.11f), new Vector3(0.04f, 0.54f, 0.10f),
                 BlockFallMaterials.Make(BlockFallMaterials.RimTint(VestOrange, 1.25f)));
            Part(PrimitiveType.Cube, "BeltAO", Body,
                 new Vector3(0f, 0.645f, -0.18f), new Vector3(0.62f, 0.05f, 0.06f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(PantsNavy, 0.55f)));
            // Belt + buckle (at the raised hips).
            Part(PrimitiveType.Cube, "Belt", Body,
                 new Vector3(0f, 0.72f, 0f), new Vector3(0.66f, 0.10f, 0.46f), matDark);
            Part(PrimitiveType.Cube, "Buckle", Body,
                 new Vector3(0f, 0.72f, -0.24f), new Vector3(0.15f, 0.085f, 0.04f), matSilver);
        }

        void BuildArms()
        {
            // Shoulder pivots; arms hang down, swing around Z.
            ArmL = NewGroup("ArmL", Body, new Vector3(-0.39f, 1.20f, 0f));
            ArmR = NewGroup("ArmR", Body, new Vector3(0.39f, 1.20f, 0f));
            ElbowL = BuildOneArm(ArmL, "ElbowL");
            ElbowR = BuildOneArm(ArmR, "ElbowR");
        }

        // Upper arm on the shoulder, forearm + glove on the elbow
        // child at (0,-0.42,0) so the run cycle can flex the elbow.
        Transform BuildOneArm(Transform shoulder, string elbowName)
        {
            // Teal sleeve (upper arm) + orange cuff stripe.
            Part(PrimitiveType.Capsule, "Sleeve", shoulder,
                 new Vector3(0f, -0.20f, 0f), new Vector3(0.24f, 0.24f, 0.24f), matShirt);
            Part(PrimitiveType.Cylinder, "Cuff", shoulder,
                 new Vector3(0f, -0.40f, 0f), new Vector3(0.23f, 0.05f, 0.23f), matVest);
            Part(PrimitiveType.Cube, "ArmRim", shoulder,
                 new Vector3(0.115f, -0.21f, -0.07f), new Vector3(0.035f, 0.36f, 0.05f),
                 BlockFallMaterials.Make(BlockFallMaterials.RimTint(ShirtTeal, 1.8f)));

            Transform elbow = NewGroup(elbowName, shoulder, new Vector3(0f, -0.42f, 0f));

            // Skin forearm, slightly darker than face (shadow side):
            // same skin texture under a grey tint.
            Part(PrimitiveType.Capsule, "Forearm", elbow,
                 new Vector3(0f, -0.13f, 0f), new Vector3(0.20f, 0.22f, 0.20f),
                 BlockFallMaterials.MakeTextured("sorter_skin",
                     new Color(0.88f, 0.88f, 0.88f),
                     BlockFallMaterials.Shade(Skin, 0.88f), 0.15f));
            Part(PrimitiveType.Cube, "ForearmRim", elbow,
                 new Vector3(0.095f, -0.16f, -0.06f), new Vector3(0.035f, 0.30f, 0.05f),
                 BlockFallMaterials.Make(BlockFallMaterials.RimTint(ShirtTeal, 1.8f)));
            // Work glove + thumb nub (hand now reaches mid-thigh).
            Part(PrimitiveType.Sphere, "Glove", elbow,
                 new Vector3(0f, -0.38f, 0f), new Vector3(0.26f, 0.30f, 0.26f), matGlove);
            Part(PrimitiveType.Sphere, "GloveKey", elbow,
                 new Vector3(-0.07f, -0.29f, -0.10f), new Vector3(0.13f, 0.12f, 0.09f),
                 BlockFallMaterials.Make(BlockFallMaterials.KeyTint(Glove, 1.45f)));
            Part(PrimitiveType.Sphere, "GloveThumb", elbow,
                 new Vector3(0.11f, -0.34f, -0.07f), new Vector3(0.11f, 0.15f, 0.11f), matGlove);
            return elbow;
        }

        void BuildHead()
        {
            // Neck pivot at top of torso.
            HeadGroup = NewGroup("HeadGroup", Body, new Vector3(0f, 1.24f, 0f));

            // Smaller head (stylised-real proportions) + cheek shade.
            Part(PrimitiveType.Sphere, "Head", HeadGroup,
                 new Vector3(0f, 0.28f, 0f), new Vector3(0.54f, 0.54f, 0.50f), matSkin);
            Part(PrimitiveType.Sphere, "CheekShade", HeadGroup,
                 new Vector3(0.16f, 0.18f, -0.17f), new Vector3(0.25f, 0.32f, 0.20f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(Skin, 0.82f)));
            // Face-detail overlay: stubble, cheek shading, forehead
            // creases (transparent sorter_face texture on a quad just
            // off the face; eyes/brows/nose/mouth geometry sits in
            // front of it). Double-sided material, so quad winding
            // toward the camera does not matter.
            Part(PrimitiveType.Quad, "FaceDetail", HeadGroup,
                 new Vector3(0f, 0.24f, -0.252f), new Vector3(0.46f, 0.50f, 1f),
                 BlockFallMaterials.MakeTexturedTransparent(
                     "sorter_face", Color.white));
            // Sideburns under the hat brim.
            Part(PrimitiveType.Cube, "SideburnL", HeadGroup,
                 new Vector3(-0.245f, 0.34f, -0.06f), new Vector3(0.055f, 0.20f, 0.16f), matDark);
            Part(PrimitiveType.Cube, "SideburnR", HeadGroup,
                 new Vector3(0.245f, 0.34f, -0.06f), new Vector3(0.055f, 0.20f, 0.16f), matDark);
            // Forehead key wash, cool rim on the right cheek, AO band
            // where the brim shadows the face.
            Part(PrimitiveType.Sphere, "ForeheadKey", HeadGroup,
                 new Vector3(-0.11f, 0.43f, -0.19f), new Vector3(0.29f, 0.18f, 0.15f),
                 BlockFallMaterials.Make(BlockFallMaterials.KeyTint(Skin, 1.18f), 0.15f));
            Part(PrimitiveType.Sphere, "CheekRim", HeadGroup,
                 new Vector3(0.24f, 0.26f, -0.12f), new Vector3(0.06f, 0.31f, 0.15f),
                 BlockFallMaterials.Make(BlockFallMaterials.RimTint(Skin, 1.12f), 0.15f));
            Part(PrimitiveType.Cube, "BrimAO", HeadGroup,
                 new Vector3(0f, 0.42f, -0.21f), new Vector3(0.47f, 0.05f, 0.08f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(Skin, 0.62f), 0.15f));
            // Jaw/chin block for a determined, square jaw.
            Part(PrimitiveType.Cube, "Jaw", HeadGroup,
                 new Vector3(0f, 0.07f, -0.09f), new Vector3(0.37f, 0.20f, 0.34f), matSkin);
            // Nose.
            Part(PrimitiveType.Sphere, "Nose", HeadGroup,
                 new Vector3(0f, 0.23f, -0.27f), new Vector3(0.13f, 0.14f, 0.13f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(Skin, 0.92f)));
            // Ears + darker inner ear.
            Part(PrimitiveType.Sphere, "EarL", HeadGroup,
                 new Vector3(-0.26f, 0.26f, 0f), new Vector3(0.09f, 0.13f, 0.09f), matSkin);
            Part(PrimitiveType.Sphere, "EarR", HeadGroup,
                 new Vector3(0.26f, 0.26f, 0f), new Vector3(0.09f, 0.13f, 0.09f), matSkin);
            Part(PrimitiveType.Sphere, "EarInnerL", HeadGroup,
                 new Vector3(-0.285f, 0.26f, -0.03f), new Vector3(0.04f, 0.08f, 0.05f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(Skin, 0.72f), 0.15f));
            Part(PrimitiveType.Sphere, "EarInnerR", HeadGroup,
                 new Vector3(0.285f, 0.26f, -0.03f), new Vector3(0.04f, 0.08f, 0.05f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(Skin, 0.72f), 0.15f));

            // Eyes (white + pupil), blinked by scaling EyeL/EyeR.
            EyeL = BuildEye("EyeL", -0.115f);
            EyeR = BuildEye("EyeR", 0.115f);

            // Determined brows: angled down toward the centre.
            Transform browL = Part(PrimitiveType.Cube, "BrowL", HeadGroup,
                 new Vector3(-0.13f, 0.43f, -0.245f), new Vector3(0.19f, 0.055f, 0.04f), matDark);
            browL.localRotation = Quaternion.Euler(0f, 0f, -24f);
            Transform browR = Part(PrimitiveType.Cube, "BrowR", HeadGroup,
                 new Vector3(0.13f, 0.43f, -0.245f), new Vector3(0.19f, 0.055f, 0.04f), matDark);
            browR.localRotation = Quaternion.Euler(0f, 0f, 24f);

            // Gritted mouth: flat dark line with a white teeth strip.
            Part(PrimitiveType.Cube, "Mouth", HeadGroup,
                 new Vector3(0f, 0.04f, -0.26f), new Vector3(0.23f, 0.075f, 0.03f), matDark);
            Part(PrimitiveType.Cube, "Teeth", HeadGroup,
                 new Vector3(0f, 0.056f, -0.275f), new Vector3(0.19f, 0.035f, 0.02f), matWhite);
            // Chin strap from the hard hat.
            Part(PrimitiveType.Cube, "ChinStrap", HeadGroup,
                 new Vector3(0f, -0.02f, -0.14f), new Vector3(0.39f, 0.045f, 0.27f), matDark);

            BuildHat();
        }

        Transform BuildEye(string name, float x)
        {
            Transform eye = NewGroup(name, HeadGroup, new Vector3(x, 0.32f, -0.225f));
            Part(PrimitiveType.Sphere, "EyeWhite", eye,
                 Vector3.zero, new Vector3(0.14f, 0.16f, 0.07f), matWhite);
            Part(PrimitiveType.Sphere, "Pupil", eye,
                 new Vector3(0f, -0.01f, -0.04f), new Vector3(0.07f, 0.09f, 0.035f), matDark);
            Part(PrimitiveType.Sphere, "EyeGlint", eye,
                 new Vector3(-0.025f, 0.035f, -0.065f), new Vector3(0.03f, 0.03f, 0.02f), matWhite);
            return eye;
        }

        void BuildHat()
        {
            // BIG hard hat: dome + wide brim + centre ridge. This is the headbutt read.
            Hat = NewGroup("Hat", HeadGroup, new Vector3(0f, 0.46f, 0f));

            Renderer dome = PartRenderer(PrimitiveType.Sphere, "HatDome", Hat,
                 new Vector3(0f, 0.10f, 0f), new Vector3(0.68f, 0.48f, 0.64f), matHat);
            HatRenderer = dome;
            // Dome shade crescent on the shadow side.
            Part(PrimitiveType.Sphere, "HatShade", Hat,
                 new Vector3(0.18f, 0.08f, -0.12f), new Vector3(0.38f, 0.40f, 0.44f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(HatYellow, 0.78f)));

            // Key crescent top-left of the dome + cool rim crescent on
            // the right edge: the hat is the headbutt read, it gets the
            // strongest lighting on the character.
            Part(PrimitiveType.Sphere, "HatKey", Hat,
                 new Vector3(-0.17f, 0.24f, -0.17f), new Vector3(0.36f, 0.24f, 0.27f),
                 BlockFallMaterials.Make(BlockFallMaterials.KeyTint(HatYellow, 1.22f), 0.55f));
            Part(PrimitiveType.Sphere, "HatRim", Hat,
                 new Vector3(0.32f, 0.10f, -0.09f), new Vector3(0.07f, 0.38f, 0.30f),
                 BlockFallMaterials.Make(BlockFallMaterials.RimTint(HatYellow, 1.10f), 0.55f));
            // Wide brim (flattened cylinder) + dark underside line.
            Part(PrimitiveType.Cylinder, "HatBrim", Hat,
                 new Vector3(0f, -0.02f, 0f), new Vector3(0.86f, 0.04f, 0.80f), matHat);
            Part(PrimitiveType.Cylinder, "HatBrimUnder", Hat,
                 new Vector3(0f, -0.05f, 0f), new Vector3(0.82f, 0.025f, 0.76f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(HatYellow, 0.62f)));
            // Centre ridge running front-to-back + orange stripe on it.
            Part(PrimitiveType.Cube, "HatRidge", Hat,
                 new Vector3(0f, 0.33f, 0f), new Vector3(0.15f, 0.12f, 0.56f), matHat);
            Part(PrimitiveType.Cube, "HatRidgeStripe", Hat,
                 new Vector3(0f, 0.40f, 0f), new Vector3(0.08f, 0.05f, 0.50f), matVest);
            // Headlamp on the front so the hat front reads in side view.
            Part(PrimitiveType.Cube, "HatLampBox", Hat,
                 new Vector3(0f, 0.13f, -0.32f), new Vector3(0.18f, 0.15f, 0.07f), matDark);
            Part(PrimitiveType.Sphere, "HatLampLens", Hat,
                 new Vector3(0f, 0.13f, -0.37f), new Vector3(0.11f, 0.11f, 0.05f),
                 BlockFallMaterials.MakeEmissive(new Color(0.92f, 0.84f, 0.58f),
                     new Color(0.95f, 0.85f, 0.5f), 1.1f));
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
