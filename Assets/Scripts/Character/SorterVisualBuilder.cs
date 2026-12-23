using UnityEngine;

namespace BlockFall.Character
{

    /// <summary>
    /// Builds "The Sorter" at runtime from Unity primitives — no model asset needed.
    /// Chunky stylized warehouse worker, ~2 heads tall, BIG yellow hard hat so the
    /// headbutt reads at small size. Teal shirt, orange hi-vis vest with silver
    /// stripes, navy work pants, brown boots, work gloves, determined face.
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

        // Palette: deepened for contrast against the blue-grey warehouse
        // (all channels capped below white by BlockFallMaterials).
        static readonly Color Skin    = new Color(0.80f, 0.53f, 0.35f);
        static readonly Color HatYellow = new Color(0.94f, 0.72f, 0.08f);
        static readonly Color ShirtTeal = new Color(0.05f, 0.38f, 0.43f);
        static readonly Color VestOrange = new Color(0.94f, 0.42f, 0.06f);
        static readonly Color Silver  = new Color(0.80f, 0.84f, 0.87f);
        static readonly Color PantsNavy = new Color(0.09f, 0.12f, 0.27f);
        static readonly Color BootBrown = new Color(0.30f, 0.17f, 0.08f);
        static readonly Color Glove   = new Color(0.48f, 0.32f, 0.16f);
        static readonly Color Dark    = new Color(0.07f, 0.06f, 0.06f);
        static readonly Color White   = new Color(0.92f, 0.92f, 0.90f);
        static readonly Color Outline = new Color(0.05f, 0.07f, 0.12f);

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

            BuildOutline();
            BuildLegs();
            BuildTorso();
            BuildArms();
            BuildHead();
            BuildShadow();

            AllRenderers = VisualRoot.GetComponentsInChildren<Renderer>();
            foreach (Renderer r in AllRenderers) r.sortingOrder = 100;
        }

        // Dark backing silhouette: same body plan, ~10% larger, pushed
        // behind (z+). In ortho this reads as a bold outline.
        void BuildOutline()
        {
            Transform o = NewGroup("Outline", Body, new Vector3(0f, 0f, 0.10f));
            Part(PrimitiveType.Capsule, "OutlineLegL", o,
                 new Vector3(-0.17f, 0.34f, 0f), new Vector3(0.40f, 0.36f, 0.30f), matOutline);
            Part(PrimitiveType.Capsule, "OutlineLegR", o,
                 new Vector3(0.17f, 0.34f, 0f), new Vector3(0.40f, 0.36f, 0.30f), matOutline);
            Part(PrimitiveType.Cube, "OutlineTorso", o,
                 new Vector3(0f, 0.92f, 0f), new Vector3(0.86f, 0.74f, 0.30f), matOutline);
            Part(PrimitiveType.Capsule, "OutlineArmL", o,
                 new Vector3(-0.47f, 0.82f, 0f), new Vector3(0.36f, 0.42f, 0.28f), matOutline);
            Part(PrimitiveType.Capsule, "OutlineArmR", o,
                 new Vector3(0.47f, 0.82f, 0f), new Vector3(0.36f, 0.42f, 0.28f), matOutline);
            Part(PrimitiveType.Sphere, "OutlineHead", o,
                 new Vector3(0f, 1.50f, 0f), new Vector3(0.74f, 0.70f, 0.30f), matOutline);
            Part(PrimitiveType.Sphere, "OutlineHat", o,
                 new Vector3(0f, 1.82f, 0f), new Vector3(0.90f, 0.58f, 0.30f), matOutline);
            Part(PrimitiveType.Cylinder, "OutlineBrim", o,
                 new Vector3(0f, 1.68f, 0f), new Vector3(1.06f, 0.05f, 0.60f), matOutline);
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
            // Hip pivots at y=0.62 above feet. Legs swing around Z (side view).
            LegL = NewGroup("LegL", Body, new Vector3(-0.17f, 0.62f, 0f));
            LegR = NewGroup("LegR", Body, new Vector3(0.17f, 0.62f, 0f));
            BuildOneLeg(LegL);
            BuildOneLeg(LegR);
        }

        void BuildOneLeg(Transform hip)
        {
            // Navy pant leg (chunky capsule) + darker inner shading strip.
            Part(PrimitiveType.Capsule, "PantLeg", hip,
                 new Vector3(0f, -0.26f, 0f), new Vector3(0.33f, 0.30f, 0.32f), matPants);
            Part(PrimitiveType.Cube, "PantShade", hip,
                 new Vector3(0.10f, -0.28f, -0.13f), new Vector3(0.10f, 0.44f, 0.06f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(PantsNavy, 0.6f)));
            // Knee pad.
            Part(PrimitiveType.Sphere, "KneePad", hip,
                 new Vector3(0f, -0.34f, -0.15f), new Vector3(0.24f, 0.22f, 0.12f), matDark);
            // Brown boot: blocky, toe toward camera, lighter toe cap.
            Part(PrimitiveType.Cube, "Boot", hip,
                 new Vector3(0f, -0.55f, -0.03f), new Vector3(0.33f, 0.17f, 0.46f), matBoot);
            Part(PrimitiveType.Cube, "BootToe", hip,
                 new Vector3(0f, -0.565f, -0.24f), new Vector3(0.33f, 0.13f, 0.08f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(BootBrown, 1.45f)));
            // Cool rim down the right edge of the leg + warm key tick on
            // the boot top (same rig as the boxes).
            Part(PrimitiveType.Cube, "PantRim", hip,
                 new Vector3(0.155f, -0.28f, -0.10f), new Vector3(0.045f, 0.44f, 0.05f),
                 BlockFallMaterials.Make(BlockFallMaterials.RimTint(PantsNavy, 1.9f)));
            Part(PrimitiveType.Cube, "BootKey", hip,
                 new Vector3(-0.08f, -0.465f, -0.16f), new Vector3(0.16f, 0.035f, 0.20f),
                 BlockFallMaterials.Make(BlockFallMaterials.KeyTint(BootBrown, 1.5f)));
            // Boot sole stripe.
            Part(PrimitiveType.Cube, "BootSole", hip,
                 new Vector3(0f, -0.62f, -0.03f), new Vector3(0.35f, 0.05f, 0.48f), matDark);
        }

        void BuildTorso()
        {
            // Teal shirt torso (rounded box feel via scaled sphere + cube core).
            Part(PrimitiveType.Cube, "Torso", Body,
                 new Vector3(0f, 0.92f, 0f), new Vector3(0.72f, 0.62f, 0.46f), matShirt);
            // Belly roundness.
            Part(PrimitiveType.Sphere, "Belly", Body,
                 new Vector3(0f, 0.78f, -0.05f), new Vector3(0.70f, 0.55f, 0.48f), matShirt);

            // Orange hi-vis vest: two wide front panels + back panel, open
            // at the chest centre, darker side shade for form.
            Part(PrimitiveType.Cube, "VestL", Body,
                 new Vector3(-0.21f, 0.94f, -0.20f), new Vector3(0.34f, 0.62f, 0.11f), matVest);
            Part(PrimitiveType.Cube, "VestR", Body,
                 new Vector3(0.21f, 0.94f, -0.20f), new Vector3(0.34f, 0.62f, 0.11f), matVest);
            Part(PrimitiveType.Cube, "VestShadeR", Body,
                 new Vector3(0.34f, 0.94f, -0.21f), new Vector3(0.09f, 0.62f, 0.06f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(VestOrange, 0.68f)));
            Part(PrimitiveType.Cube, "VestBack", Body,
                 new Vector3(0f, 0.94f, 0.20f), new Vector3(0.76f, 0.62f, 0.08f), matVest);
            // Silver reflective stripes: two horizontal + verticals over
            // the shoulders (the classic hi-vis read at small size).
            Part(PrimitiveType.Cube, "StripeLow", Body,
                 new Vector3(0f, 0.76f, -0.26f), new Vector3(0.76f, 0.10f, 0.05f), matSilver);
            Part(PrimitiveType.Cube, "StripeHigh", Body,
                 new Vector3(0f, 1.07f, -0.26f), new Vector3(0.76f, 0.10f, 0.05f), matSilver);
            Part(PrimitiveType.Cube, "StripeVertL", Body,
                 new Vector3(-0.21f, 0.94f, -0.26f), new Vector3(0.09f, 0.62f, 0.05f), matSilver);
            Part(PrimitiveType.Cube, "StripeVertR", Body,
                 new Vector3(0.21f, 0.94f, -0.26f), new Vector3(0.09f, 0.62f, 0.05f), matSilver);
            // Zipper line + chest pocket.
            Part(PrimitiveType.Cube, "Zipper", Body,
                 new Vector3(0f, 0.94f, -0.24f), new Vector3(0.045f, 0.58f, 0.04f), matDark);
            Part(PrimitiveType.Cube, "Pocket", Body,
                 new Vector3(-0.21f, 0.90f, -0.27f), new Vector3(0.16f, 0.13f, 0.03f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(VestOrange, 0.78f)));
            // Key highlight on the left shoulder, cool rim down the
            // right silhouette, AO strip under the belt line.
            Part(PrimitiveType.Sphere, "ShoulderKey", Body,
                 new Vector3(-0.30f, 1.20f, -0.14f), new Vector3(0.30f, 0.13f, 0.20f),
                 BlockFallMaterials.Make(BlockFallMaterials.KeyTint(ShirtTeal, 1.55f)));
            Part(PrimitiveType.Cube, "TorsoRim", Body,
                 new Vector3(0.375f, 0.94f, -0.12f), new Vector3(0.045f, 0.58f, 0.10f),
                 BlockFallMaterials.Make(BlockFallMaterials.RimTint(VestOrange, 1.25f)));
            Part(PrimitiveType.Cube, "BeltAO", Body,
                 new Vector3(0f, 0.545f, -0.20f), new Vector3(0.70f, 0.05f, 0.06f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(PantsNavy, 0.55f)));
            // Belt + buckle.
            Part(PrimitiveType.Cube, "Belt", Body,
                 new Vector3(0f, 0.62f, 0f), new Vector3(0.76f, 0.11f, 0.50f), matDark);
            Part(PrimitiveType.Cube, "Buckle", Body,
                 new Vector3(0f, 0.62f, -0.26f), new Vector3(0.16f, 0.09f, 0.04f), matSilver);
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
            // Teal sleeve (upper arm) + orange cuff stripe.
            Part(PrimitiveType.Capsule, "Sleeve", shoulder,
                 new Vector3(0f, -0.16f, 0f), new Vector3(0.29f, 0.20f, 0.29f), matShirt);
            Part(PrimitiveType.Cylinder, "Cuff", shoulder,
                 new Vector3(0f, -0.30f, 0f), new Vector3(0.27f, 0.05f, 0.27f), matVest);
            // Skin forearm, slightly darker than face (shadow side).
            Part(PrimitiveType.Capsule, "Forearm", shoulder,
                 new Vector3(0f, -0.43f, 0f), new Vector3(0.24f, 0.18f, 0.24f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(Skin, 0.88f)));
            // Work glove (chunky sphere) + thumb nub.
            Part(PrimitiveType.Sphere, "Glove", shoulder,
                 new Vector3(0f, -0.64f, 0f), new Vector3(0.31f, 0.33f, 0.31f), matGlove);
            Part(PrimitiveType.Cube, "ArmRim", shoulder,
                 new Vector3(0.135f, -0.34f, -0.08f), new Vector3(0.04f, 0.52f, 0.05f),
                 BlockFallMaterials.Make(BlockFallMaterials.RimTint(ShirtTeal, 1.8f)));
            Part(PrimitiveType.Sphere, "GloveKey", shoulder,
                 new Vector3(-0.08f, -0.55f, -0.12f), new Vector3(0.15f, 0.13f, 0.10f),
                 BlockFallMaterials.Make(BlockFallMaterials.KeyTint(Glove, 1.45f)));
            Part(PrimitiveType.Sphere, "GloveThumb", shoulder,
                 new Vector3(0.13f, -0.60f, -0.08f), new Vector3(0.13f, 0.16f, 0.13f), matGlove);
        }

        void BuildHead()
        {
            // Neck pivot at top of torso.
            HeadGroup = NewGroup("HeadGroup", Body, new Vector3(0f, 1.24f, 0f));

            // Big head (chunky proportions) + cheek shade on one side.
            Part(PrimitiveType.Sphere, "Head", HeadGroup,
                 new Vector3(0f, 0.26f, 0f), new Vector3(0.66f, 0.60f, 0.58f), matSkin);
            Part(PrimitiveType.Sphere, "CheekShade", HeadGroup,
                 new Vector3(0.20f, 0.16f, -0.20f), new Vector3(0.30f, 0.36f, 0.22f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(Skin, 0.82f)));
            // Forehead key wash, cool rim on the right cheek, AO band
            // where the brim shadows the face.
            Part(PrimitiveType.Sphere, "ForeheadKey", HeadGroup,
                 new Vector3(-0.13f, 0.42f, -0.22f), new Vector3(0.34f, 0.20f, 0.16f),
                 BlockFallMaterials.Make(BlockFallMaterials.KeyTint(Skin, 1.18f), 0.15f));
            Part(PrimitiveType.Sphere, "CheekRim", HeadGroup,
                 new Vector3(0.295f, 0.24f, -0.14f), new Vector3(0.07f, 0.34f, 0.16f),
                 BlockFallMaterials.Make(BlockFallMaterials.RimTint(Skin, 1.12f), 0.15f));
            Part(PrimitiveType.Cube, "BrimAO", HeadGroup,
                 new Vector3(0f, 0.405f, -0.24f), new Vector3(0.56f, 0.055f, 0.08f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(Skin, 0.62f), 0.15f));
            // Jaw/chin block for a determined, square jaw.
            Part(PrimitiveType.Cube, "Jaw", HeadGroup,
                 new Vector3(0f, 0.05f, -0.10f), new Vector3(0.44f, 0.22f, 0.38f), matSkin);
            // Nose.
            Part(PrimitiveType.Sphere, "Nose", HeadGroup,
                 new Vector3(0f, 0.21f, -0.32f), new Vector3(0.15f, 0.15f, 0.14f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(Skin, 0.92f)));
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
                 new Vector3(-0.16f, 0.43f, -0.29f), new Vector3(0.23f, 0.065f, 0.04f), matDark);
            browL.localRotation = Quaternion.Euler(0f, 0f, -24f);
            Transform browR = Part(PrimitiveType.Cube, "BrowR", HeadGroup,
                 new Vector3(0.16f, 0.43f, -0.29f), new Vector3(0.23f, 0.065f, 0.04f), matDark);
            browR.localRotation = Quaternion.Euler(0f, 0f, 24f);

            // Gritted mouth: flat dark line with a white teeth strip.
            Part(PrimitiveType.Cube, "Mouth", HeadGroup,
                 new Vector3(0f, 0.02f, -0.30f), new Vector3(0.28f, 0.085f, 0.03f), matDark);
            Part(PrimitiveType.Cube, "Teeth", HeadGroup,
                 new Vector3(0f, 0.038f, -0.315f), new Vector3(0.23f, 0.04f, 0.02f), matWhite);
            // Chin strap from the hard hat.
            Part(PrimitiveType.Cube, "ChinStrap", HeadGroup,
                 new Vector3(0f, -0.04f, -0.16f), new Vector3(0.46f, 0.05f, 0.30f), matDark);

            BuildHat();
        }

        Transform BuildEye(string name, float x)
        {
            Transform eye = NewGroup(name, HeadGroup, new Vector3(x, 0.30f, -0.27f));
            Part(PrimitiveType.Sphere, "EyeWhite", eye,
                 Vector3.zero, new Vector3(0.17f, 0.19f, 0.08f), matWhite);
            Part(PrimitiveType.Sphere, "Pupil", eye,
                 new Vector3(0f, -0.01f, -0.045f), new Vector3(0.085f, 0.105f, 0.04f), matDark);
            Part(PrimitiveType.Sphere, "EyeGlint", eye,
                 new Vector3(-0.03f, 0.04f, -0.075f), new Vector3(0.035f, 0.035f, 0.02f), matWhite);
            return eye;
        }

        void BuildHat()
        {
            // BIG hard hat: dome + wide brim + centre ridge. This is the headbutt read.
            Hat = NewGroup("Hat", HeadGroup, new Vector3(0f, 0.46f, 0f));

            Renderer dome = PartRenderer(PrimitiveType.Sphere, "HatDome", Hat,
                 new Vector3(0f, 0.10f, 0f), new Vector3(0.82f, 0.54f, 0.76f), matHat);
            HatRenderer = dome;
            // Dome shade crescent on the shadow side.
            Part(PrimitiveType.Sphere, "HatShade", Hat,
                 new Vector3(0.22f, 0.08f, -0.14f), new Vector3(0.44f, 0.44f, 0.5f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(HatYellow, 0.78f)));

            // Key crescent top-left of the dome + cool rim crescent on
            // the right edge: the hat is the headbutt read, it gets the
            // strongest lighting on the character.
            Part(PrimitiveType.Sphere, "HatKey", Hat,
                 new Vector3(-0.20f, 0.26f, -0.20f), new Vector3(0.42f, 0.26f, 0.30f),
                 BlockFallMaterials.Make(BlockFallMaterials.KeyTint(HatYellow, 1.22f), 0.55f));
            Part(PrimitiveType.Sphere, "HatRim", Hat,
                 new Vector3(0.385f, 0.10f, -0.10f), new Vector3(0.08f, 0.42f, 0.34f),
                 BlockFallMaterials.Make(BlockFallMaterials.RimTint(HatYellow, 1.10f), 0.55f));
            // Wide brim (flattened cylinder) + dark underside line.
            Part(PrimitiveType.Cylinder, "HatBrim", Hat,
                 new Vector3(0f, -0.02f, 0f), new Vector3(1.0f, 0.045f, 0.94f), matHat);
            Part(PrimitiveType.Cylinder, "HatBrimUnder", Hat,
                 new Vector3(0f, -0.055f, 0f), new Vector3(0.96f, 0.025f, 0.90f),
                 BlockFallMaterials.Make(BlockFallMaterials.Shade(HatYellow, 0.62f)));
            // Centre ridge running front-to-back + orange stripe on it.
            Part(PrimitiveType.Cube, "HatRidge", Hat,
                 new Vector3(0f, 0.35f, 0f), new Vector3(0.17f, 0.13f, 0.64f), matHat);
            Part(PrimitiveType.Cube, "HatRidgeStripe", Hat,
                 new Vector3(0f, 0.42f, 0f), new Vector3(0.09f, 0.05f, 0.58f), matVest);
            // Headlamp on the front so the hat front reads in side view.
            Part(PrimitiveType.Cube, "HatLampBox", Hat,
                 new Vector3(0f, 0.14f, -0.38f), new Vector3(0.20f, 0.16f, 0.07f), matDark);
            Part(PrimitiveType.Sphere, "HatLampLens", Hat,
                 new Vector3(0f, 0.14f, -0.43f), new Vector3(0.12f, 0.12f, 0.05f),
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
