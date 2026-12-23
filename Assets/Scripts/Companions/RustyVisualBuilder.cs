using UnityEngine;
using BlockFall.Character;

namespace BlockFall.Companions
{
    /// <summary>
    /// Builds Rusty at runtime from primitives — no model asset needed.
    /// Round-bellied rusty-orange robot, same chunky family as the Sorter
    /// (big expressive features, worn workwear palette, face toward -Z):
    /// cream belly plate with a pressure gauge, rust patches and scratches
    /// for worn paint, one big amber eye under thick brows, ear discs,
    /// tilted antenna with an amber bulb, stubby legs in brown work boots
    /// that echo the Sorter's. ~1.9 units tall, origin at the feet.
    /// CompanionAnimator poses the parts exposed via Parts.
    /// </summary>
    public class RustyVisualBuilder : MonoBehaviour, ICompanionVisual
    {
        public CompanionVisualParts Parts { get; private set; }

        // Palette: Sorter vest orange gone rusty, shirt teal nowhere in
        // sight (that is Bolts), cream + browns for the worn-workshop feel.
        static readonly Color RustOrange = new Color(0.82f, 0.42f, 0.16f);
        static readonly Color RustLight  = new Color(0.92f, 0.55f, 0.24f);
        static readonly Color RustDark   = new Color(0.52f, 0.27f, 0.12f);
        static readonly Color Cream      = new Color(0.93f, 0.85f, 0.68f);
        static readonly Color BootBrown  = new Color(0.35f, 0.20f, 0.10f);
        static readonly Color GloveBrown = new Color(0.55f, 0.38f, 0.20f);
        static readonly Color Silver     = new Color(0.85f, 0.88f, 0.90f);
        static readonly Color Dark       = new Color(0.10f, 0.08f, 0.07f);
        static readonly Color Amber      = new Color(1.00f, 0.68f, 0.15f);
        static readonly Color IrisBrown  = new Color(0.55f, 0.30f, 0.08f);
        static readonly Color HurtRed    = new Color(0.85f, 0.20f, 0.15f);

        Material matBody, matLight, matDarkRust, matCream, matBoot, matGlove,
                 matSilver, matDark, matWhite, matIris, matAmber, matRed;

        void Awake()
        {
            Build();
        }

        public void Build()
        {
            if (Parts != null) return; // already built

            matBody = BlockFallMaterials.Make(RustOrange, 0.3f);
            matLight = BlockFallMaterials.Make(RustLight, 0.3f);
            matDarkRust = BlockFallMaterials.Make(RustDark, 0.15f);
            matCream = BlockFallMaterials.Make(Cream, 0.2f);
            matBoot = BlockFallMaterials.Make(BootBrown);
            matGlove = BlockFallMaterials.Make(GloveBrown);
            matSilver = BlockFallMaterials.Make(Silver, 0.7f);
            matDark = BlockFallMaterials.Make(Dark, 0.1f);
            matWhite = BlockFallMaterials.Make(Color.white, 0.2f);
            matIris = BlockFallMaterials.MakeEmissive(IrisBrown, Amber, 1.1f);
            matAmber = BlockFallMaterials.MakeEmissive(Amber, Amber, 1.6f);
            matRed = BlockFallMaterials.Make(HurtRed, 0.3f);

            Parts = new CompanionVisualParts();
            Parts.Root = CompanionPrimitives.NewGroup("RustyVisual", transform, Vector3.zero);
            Parts.Body = CompanionPrimitives.NewGroup("Body", Parts.Root, Vector3.zero);

            BuildLegs();
            BuildTorso();
            BuildArms();
            BuildHead();

            Parts.AllRenderers = Parts.Root.GetComponentsInChildren<Renderer>(true);
            // Generated sprite billboard replaces the primitive rig.
            SpriteBillboard bb = SpriteBillboard.Create(transform,
                "Rusty", "rusty", 4, 1.35f, 0.02f, -0.90f, 60);
            if (bb != null)
            {
                foreach (Renderer r in Parts.AllRenderers) r.enabled = false;
                // Whole primitive rig off: stray parts (orange/white
                // post under Bolts) leaked past renderer disabling.
                Parts.Root.gameObject.SetActive(false);
                bb.gameObject.AddComponent<CompanionSpriteIdle>();
            }
        }

        void BuildLegs()
        {
            for (int s = -1; s <= 1; s += 2)
            {
                float x = 0.24f * s;
                // Stubby rust leg.
                Part(PrimitiveType.Capsule, "Leg", Parts.Body,
                     new Vector3(x, 0.32f, 0f), new Vector3(0.27f, 0.17f, 0.27f), matDarkRust);
                // Brown work boot, same language as the Sorter's.
                Part(PrimitiveType.Cube, "Boot", Parts.Body,
                     new Vector3(x, 0.10f, -0.04f), new Vector3(0.34f, 0.17f, 0.47f), matBoot);
                Part(PrimitiveType.Cube, "BootSole", Parts.Body,
                     new Vector3(x, 0.025f, -0.04f), new Vector3(0.36f, 0.05f, 0.49f), matDark);
            }
        }

        void BuildTorso()
        {
            // Big round belly body.
            Part(PrimitiveType.Sphere, "BellyBody", Parts.Body,
                 new Vector3(0f, 0.88f, 0f), new Vector3(1.04f, 0.98f, 0.84f), matBody);
            // Cream belly plate.
            Part(PrimitiveType.Sphere, "BellyPlate", Parts.Body,
                 new Vector3(0f, 0.80f, -0.28f), new Vector3(0.68f, 0.68f, 0.34f), matCream);
            // Rivets around the plate.
            float[,] rivets = { { -0.28f, 1.05f }, { 0.28f, 1.05f }, { -0.30f, 0.58f }, { 0.30f, 0.58f } };
            for (int i = 0; i < 4; i++)
                Part(PrimitiveType.Sphere, "Rivet", Parts.Body,
                     new Vector3(rivets[i, 0], rivets[i, 1], -0.42f),
                     Vector3.one * 0.055f, matSilver);

            // Pressure gauge on the belly; needle is the animator's accent.
            Transform gauge = Part(PrimitiveType.Cylinder, "GaugeRim", Parts.Body,
                 new Vector3(0f, 1.00f, -0.44f), new Vector3(0.34f, 0.05f, 0.34f), matSilver);
            gauge.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Transform face = Part(PrimitiveType.Cylinder, "GaugeFace", Parts.Body,
                 new Vector3(0f, 1.00f, -0.465f), new Vector3(0.27f, 0.03f, 0.27f), matCream);
            face.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Parts.AccentPivot = CompanionPrimitives.NewGroup("GaugeNeedle", Parts.Body,
                 new Vector3(0f, 1.00f, -0.49f));
            Part(PrimitiveType.Cube, "Needle", Parts.AccentPivot,
                 new Vector3(0f, 0.055f, 0f), new Vector3(0.03f, 0.13f, 0.015f), matRed);
            Part(PrimitiveType.Sphere, "GaugePin", Parts.AccentPivot,
                 Vector3.zero, Vector3.one * 0.045f, matDark);
            Parts.AccentSpins = false;

            // Worn paint: rust patches proud of the surface + pale scuff.
            Transform patchA = Part(PrimitiveType.Sphere, "RustPatchA", Parts.Body,
                 new Vector3(-0.36f, 1.14f, -0.30f), new Vector3(0.32f, 0.20f, 0.12f), matDarkRust);
            patchA.localRotation = Quaternion.Euler(0f, 0f, 24f);
            Transform patchB = Part(PrimitiveType.Sphere, "RustPatchB", Parts.Body,
                 new Vector3(0.40f, 0.60f, -0.28f), new Vector3(0.26f, 0.30f, 0.12f), matDarkRust);
            patchB.localRotation = Quaternion.Euler(0f, 0f, -18f);
            Part(PrimitiveType.Sphere, "Scuff", Parts.Body,
                 new Vector3(0.32f, 1.20f, -0.30f), new Vector3(0.24f, 0.13f, 0.10f), matLight);
            // Scratches: three thin silver lines, lower left.
            for (int i = 0; i < 3; i++)
            {
                Transform scratch = Part(PrimitiveType.Cube, "Scratch", Parts.Body,
                     new Vector3(-0.38f + i * 0.05f, 0.72f - i * 0.02f, -0.36f),
                     new Vector3(0.02f, 0.20f, 0.02f), matSilver);
                scratch.localRotation = Quaternion.Euler(0f, 0f, 28f);
            }

            // Shoulder discs the arms hang from.
            for (int s = -1; s <= 1; s += 2)
            {
                Transform disc = Part(PrimitiveType.Cylinder, "ShoulderDisc", Parts.Body,
                     new Vector3(0.52f * s, 1.08f, 0f), new Vector3(0.30f, 0.09f, 0.30f), matDarkRust);
                disc.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }
        }

        void BuildArms()
        {
            Parts.ArmL = CompanionPrimitives.NewGroup("ArmL", Parts.Body, new Vector3(-0.56f, 1.08f, 0f));
            Parts.ArmR = CompanionPrimitives.NewGroup("ArmR", Parts.Body, new Vector3(0.56f, 1.08f, 0f));
            BuildOneArm(Parts.ArmL, -1f);
            BuildOneArm(Parts.ArmR, 1f);
        }

        void BuildOneArm(Transform shoulder, float side)
        {
            Part(PrimitiveType.Capsule, "UpperArm", shoulder,
                 new Vector3(0f, -0.18f, 0f), new Vector3(0.25f, 0.19f, 0.25f), matBody);
            Part(PrimitiveType.Capsule, "Forearm", shoulder,
                 new Vector3(0f, -0.42f, 0f), new Vector3(0.22f, 0.17f, 0.22f), matDarkRust);
            // Chunky glove mitt + thumb, like the Sorter's work gloves.
            Part(PrimitiveType.Sphere, "Mitt", shoulder,
                 new Vector3(0f, -0.65f, 0f), new Vector3(0.31f, 0.33f, 0.31f), matGlove);
            Part(PrimitiveType.Sphere, "Thumb", shoulder,
                 new Vector3(-0.13f * side, -0.58f, -0.08f), Vector3.one * 0.13f, matGlove);
        }

        void BuildHead()
        {
            Parts.HeadGroup = CompanionPrimitives.NewGroup("HeadGroup", Parts.Body,
                 new Vector3(0f, 1.30f, 0f));
            Transform head = Parts.HeadGroup;

            // Round dome head, lighter paint than the body.
            Part(PrimitiveType.Sphere, "Head", head,
                 new Vector3(0f, 0.24f, 0f), new Vector3(0.80f, 0.68f, 0.72f), matLight);
            // Cream face plate.
            Part(PrimitiveType.Sphere, "FacePlate", head,
                 new Vector3(0f, 0.19f, -0.24f), new Vector3(0.64f, 0.52f, 0.28f), matCream);
            // Worn cap rim echoing the Sorter's hard hat, in dark rust.
            Part(PrimitiveType.Cylinder, "CapRim", head,
                 new Vector3(0f, 0.47f, 0f), new Vector3(0.84f, 0.07f, 0.78f), matDarkRust);

            // The one big eye.
            Transform pupil, eyeX, spiral;
            Parts.EyeGroup = CompanionPrimitives.BuildBigEye(head,
                 new Vector3(0f, 0.27f, -0.38f), 0.36f,
                 matWhite, matIris, matDark, matRed,
                 out pupil, out eyeX, out spiral);
            Parts.Pupil = pupil;
            Parts.EyeX = eyeX;
            Parts.EyeSpiral = spiral;

            // Thick friendly brows (animator re-angles them per mood).
            Parts.BrowL = Part(PrimitiveType.Cube, "BrowL", head,
                 new Vector3(-0.18f, 0.50f, -0.36f), new Vector3(0.27f, 0.07f, 0.05f), matDarkRust);
            Parts.BrowL.localRotation = Quaternion.Euler(0f, 0f, -14f);
            Parts.BrowR = Part(PrimitiveType.Cube, "BrowR", head,
                 new Vector3(0.18f, 0.50f, -0.36f), new Vector3(0.27f, 0.07f, 0.05f), matDarkRust);
            Parts.BrowR.localRotation = Quaternion.Euler(0f, 0f, 14f);

            // Mouth grille with silver slats.
            Part(PrimitiveType.Cube, "MouthGrille", head,
                 new Vector3(0f, -0.02f, -0.39f), new Vector3(0.36f, 0.13f, 0.04f), matDark);
            for (int i = 0; i < 4; i++)
                Part(PrimitiveType.Cube, "GrilleSlat", head,
                     new Vector3(-0.12f + i * 0.08f, -0.02f, -0.415f),
                     new Vector3(0.025f, 0.10f, 0.015f), matSilver);
            // Cheek bolts.
            for (int s = -1; s <= 1; s += 2)
                Part(PrimitiveType.Sphere, "CheekBolt", head,
                     new Vector3(0.30f * s, 0.02f, -0.30f), Vector3.one * 0.06f, matSilver);

            // Ear discs with orange centres.
            for (int s = -1; s <= 1; s += 2)
            {
                Transform ear = Part(PrimitiveType.Cylinder, "EarDisc", head,
                     new Vector3(0.41f * s, 0.24f, 0f), new Vector3(0.28f, 0.08f, 0.28f), matSilver);
                ear.localRotation = Quaternion.Euler(0f, 0f, 90f);
                Part(PrimitiveType.Sphere, "EarCentre", head,
                     new Vector3(0.46f * s, 0.24f, 0f), Vector3.one * 0.10f, matBody);
            }

            // Tilted antenna with amber bulb (animator wobbles + dims it).
            Parts.Antenna = CompanionPrimitives.NewGroup("Antenna", head,
                 new Vector3(0.20f, 0.52f, 0f));
            Parts.Antenna.localRotation = Quaternion.Euler(0f, 0f, -12f);
            Part(PrimitiveType.Cylinder, "AntennaStem", Parts.Antenna,
                 new Vector3(0f, 0.12f, 0f), new Vector3(0.045f, 0.24f, 0.045f), matSilver);
            Parts.AntennaTipRenderer = CompanionPrimitives.PartRenderer(
                 PrimitiveType.Sphere, "AntennaBulb", Parts.Antenna,
                 new Vector3(0f, 0.30f, 0f), Vector3.one * 0.14f, matAmber);
        }

        Transform Part(PrimitiveType type, string name, Transform parent,
                       Vector3 localPos, Vector3 localScale, Material mat)
        {
            return CompanionPrimitives.Part(type, name, parent, localPos, localScale, mat);
        }
    }
}
