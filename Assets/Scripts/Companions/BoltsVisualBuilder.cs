using UnityEngine;
using BlockFall.Character;

namespace BlockFall.Companions
{
    /// <summary>
    /// Builds Bolts at runtime from primitives — no model asset needed.
    /// Boxy teal recycling robot, same chunky family as the Sorter but
    /// squared-off everywhere Rusty is round: cube torso with a hazard-
    /// stripe belt, spinning chest gear, dark face screen with one big
    /// glowing cyan eye, angular metal brows, LED mouth, bolt-head ears,
    /// piston legs, wide gunmetal feet and two-prong claw hands built for
    /// grabbing hazards. Worn paint via patch plates and scratches.
    /// ~1.9 units tall, origin at the feet, face toward -Z.
    /// CompanionAnimator poses the parts exposed via Parts.
    /// </summary>
    public class BoltsVisualBuilder : MonoBehaviour, ICompanionVisual
    {
        public CompanionVisualParts Parts { get; private set; }

        // Palette: Sorter shirt teal pushed bluer (matches the Bolts pad
        // blue), gunmetal + hazard yellow for the recycling-machine read.
        static readonly Color Teal       = new Color(0.10f, 0.52f, 0.60f);
        static readonly Color TealLight  = new Color(0.16f, 0.64f, 0.70f);
        static readonly Color TealDark   = new Color(0.06f, 0.34f, 0.42f);
        static readonly Color Gunmetal   = new Color(0.20f, 0.22f, 0.26f);
        static readonly Color Silver     = new Color(0.85f, 0.88f, 0.90f);
        static readonly Color HazardYellow = new Color(1.00f, 0.78f, 0.10f);
        static readonly Color ScreenNavy = new Color(0.05f, 0.08f, 0.15f);
        static readonly Color Cyan       = new Color(0.30f, 0.90f, 1.00f);
        static readonly Color Dark       = new Color(0.08f, 0.08f, 0.09f);
        static readonly Color HurtRed    = new Color(0.85f, 0.20f, 0.15f);

        Material matBody, matLight, matDarkTeal, matGun, matSilver, matYellow,
                 matScreen, matCyan, matDark, matWhite, matRed;

        void Awake()
        {
            Build();
        }

        public void Build()
        {
            if (Parts != null) return; // already built

            matBody = BlockFallMaterials.Make(Teal, 0.35f);
            matLight = BlockFallMaterials.Make(TealLight, 0.35f);
            matDarkTeal = BlockFallMaterials.Make(TealDark, 0.25f);
            matGun = BlockFallMaterials.Make(Gunmetal, 0.4f);
            matSilver = BlockFallMaterials.Make(Silver, 0.7f);
            matYellow = BlockFallMaterials.Make(HazardYellow, 0.35f);
            matScreen = BlockFallMaterials.Make(ScreenNavy, 0.6f);
            matCyan = BlockFallMaterials.MakeEmissive(Cyan, Cyan, 1.7f);
            matDark = BlockFallMaterials.Make(Dark, 0.1f);
            matWhite = BlockFallMaterials.Make(Color.white, 0.2f);
            matRed = BlockFallMaterials.Make(HurtRed, 0.3f);

            Parts = new CompanionVisualParts();
            Parts.Root = CompanionPrimitives.NewGroup("BoltsVisual", transform, Vector3.zero);
            Parts.Body = CompanionPrimitives.NewGroup("Body", Parts.Root, Vector3.zero);

            BuildLegs();
            BuildTorso();
            BuildArms();
            BuildHead();

            Parts.AllRenderers = Parts.Root.GetComponentsInChildren<Renderer>(true);
            // Generated sprite billboard replaces the primitive rig.
            SpriteBillboard bb = SpriteBillboard.Create(transform,
                "Bolts", "bolts", 4, 1.35f, 0.02f, -0.90f, 60);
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
                float x = 0.27f * s;
                // Piston leg: silver rod inside a teal housing.
                Part(PrimitiveType.Cylinder, "PistonRod", Parts.Body,
                     new Vector3(x, 0.30f, 0f), new Vector3(0.17f, 0.24f, 0.17f), matSilver);
                Part(PrimitiveType.Cylinder, "PistonHousing", Parts.Body,
                     new Vector3(x, 0.44f, 0f), new Vector3(0.27f, 0.15f, 0.27f), matDarkTeal);
                // Wide gunmetal foot with teal toe cap.
                Part(PrimitiveType.Cube, "Foot", Parts.Body,
                     new Vector3(x, 0.09f, -0.03f), new Vector3(0.41f, 0.16f, 0.53f), matGun);
                Part(PrimitiveType.Cube, "ToeCap", Parts.Body,
                     new Vector3(x, 0.10f, -0.27f), new Vector3(0.41f, 0.13f, 0.07f), matBody);
                Part(PrimitiveType.Cube, "FootSole", Parts.Body,
                     new Vector3(x, 0.025f, -0.03f), new Vector3(0.43f, 0.05f, 0.55f), matDark);
            }
        }

        void BuildTorso()
        {
            // Boxy torso + recessed front panel.
            Part(PrimitiveType.Cube, "Torso", Parts.Body,
                 new Vector3(0f, 0.94f, 0f), new Vector3(0.98f, 0.84f, 0.72f), matBody);
            Part(PrimitiveType.Cube, "FrontPanel", Parts.Body,
                 new Vector3(0f, 0.96f, -0.35f), new Vector3(0.80f, 0.66f, 0.08f), matDarkTeal);
            // Corner bolts on the panel.
            float[,] bolts = { { -0.34f, 1.22f }, { 0.34f, 1.22f }, { -0.34f, 0.70f }, { 0.34f, 0.70f } };
            for (int i = 0; i < 4; i++)
                Part(PrimitiveType.Sphere, "PanelBolt", Parts.Body,
                     new Vector3(bolts[i, 0], bolts[i, 1], -0.40f),
                     Vector3.one * 0.055f, matSilver);

            // Chest gear emblem; animator spins it (faster when excited).
            Parts.AccentPivot = CompanionPrimitives.NewGroup("ChestGear", Parts.Body,
                 new Vector3(0f, 1.08f, -0.42f));
            Transform gearDisc = Part(PrimitiveType.Cylinder, "GearDisc", Parts.AccentPivot,
                 Vector3.zero, new Vector3(0.34f, 0.06f, 0.34f), matSilver);
            gearDisc.localRotation = Quaternion.Euler(90f, 0f, 0f);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4f;
                Transform tooth = Part(PrimitiveType.Cube, "GearTooth", Parts.AccentPivot,
                     new Vector3(Mathf.Cos(angle) * 0.20f, Mathf.Sin(angle) * 0.20f, 0f),
                     new Vector3(0.10f, 0.10f, 0.055f), matSilver);
                tooth.localRotation = Quaternion.Euler(0f, 0f, angle * Mathf.Rad2Deg);
            }
            Transform gearHole = Part(PrimitiveType.Cylinder, "GearHole", Parts.AccentPivot,
                 new Vector3(0f, 0f, -0.02f), new Vector3(0.13f, 0.05f, 0.13f), matDarkTeal);
            gearHole.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Parts.AccentSpins = true;

            // Recycling vent slats under the gear.
            for (int i = 0; i < 3; i++)
                Part(PrimitiveType.Cube, "VentSlat", Parts.Body,
                     new Vector3(0f, 0.80f - i * 0.09f, -0.40f),
                     new Vector3(0.44f, 0.04f, 0.03f), matDark);

            // Hazard-stripe belt: yellow band, black diagonal stripes.
            Part(PrimitiveType.Cube, "HazardBelt", Parts.Body,
                 new Vector3(0f, 0.56f, 0f), new Vector3(1.00f, 0.17f, 0.74f), matYellow);
            for (int i = 0; i < 5; i++)
            {
                Transform stripe = Part(PrimitiveType.Cube, "BeltStripe", Parts.Body,
                     new Vector3(-0.40f + i * 0.20f, 0.56f, -0.375f),
                     new Vector3(0.09f, 0.20f, 0.02f), matDark);
                stripe.localRotation = Quaternion.Euler(0f, 0f, 35f);
            }

            // Worn paint: pale patch plate + scratches + a dented corner.
            Transform patch = Part(PrimitiveType.Cube, "PatchPlate", Parts.Body,
                 new Vector3(-0.36f, 1.24f, -0.38f), new Vector3(0.20f, 0.14f, 0.03f), matLight);
            patch.localRotation = Quaternion.Euler(0f, 0f, -8f);
            for (int i = 0; i < 3; i++)
            {
                Transform scratch = Part(PrimitiveType.Cube, "Scratch", Parts.Body,
                     new Vector3(0.34f + i * 0.045f, 0.92f - i * 0.03f, -0.40f),
                     new Vector3(0.02f, 0.18f, 0.02f), matSilver);
                scratch.localRotation = Quaternion.Euler(0f, 0f, -24f);
            }
            Transform dent = Part(PrimitiveType.Cube, "Dent", Parts.Body,
                 new Vector3(0.47f, 1.32f, -0.30f), new Vector3(0.12f, 0.12f, 0.12f), matGun);
            dent.localRotation = Quaternion.Euler(20f, 0f, 30f);

            // Shoulder pads.
            for (int s = -1; s <= 1; s += 2)
                Part(PrimitiveType.Cube, "ShoulderPad", Parts.Body,
                     new Vector3(0.58f * s, 1.24f, 0f), new Vector3(0.30f, 0.23f, 0.36f), matGun);
        }

        void BuildArms()
        {
            Parts.ArmL = CompanionPrimitives.NewGroup("ArmL", Parts.Body, new Vector3(-0.61f, 1.18f, 0f));
            Parts.ArmR = CompanionPrimitives.NewGroup("ArmR", Parts.Body, new Vector3(0.61f, 1.18f, 0f));
            BuildOneArm(Parts.ArmL);
            BuildOneArm(Parts.ArmR);
        }

        void BuildOneArm(Transform shoulder)
        {
            Part(PrimitiveType.Cube, "UpperArm", shoulder,
                 new Vector3(0f, -0.20f, 0f), new Vector3(0.25f, 0.38f, 0.27f), matDarkTeal);
            Part(PrimitiveType.Sphere, "Elbow", shoulder,
                 new Vector3(0f, -0.44f, 0f), Vector3.one * 0.20f, matSilver);
            Part(PrimitiveType.Cube, "Forearm", shoulder,
                 new Vector3(0f, -0.60f, 0f), new Vector3(0.23f, 0.30f, 0.25f), matBody);
            // Two-prong recycling claw.
            Part(PrimitiveType.Cube, "ClawPalm", shoulder,
                 new Vector3(0f, -0.79f, 0f), new Vector3(0.24f, 0.10f, 0.24f), matGun);
            for (int s = -1; s <= 1; s += 2)
            {
                Transform prong = Part(PrimitiveType.Cube, "ClawProng", shoulder,
                     new Vector3(0.09f * s, -0.93f, 0f), new Vector3(0.07f, 0.22f, 0.09f), matSilver);
                prong.localRotation = Quaternion.Euler(0f, 0f, -22f * s);
            }
        }

        void BuildHead()
        {
            Parts.HeadGroup = CompanionPrimitives.NewGroup("HeadGroup", Parts.Body,
                 new Vector3(0f, 1.38f, 0f));
            Transform head = Parts.HeadGroup;

            // Boxy head with a dark face screen.
            Part(PrimitiveType.Cube, "Head", head,
                 new Vector3(0f, 0.24f, 0f), new Vector3(0.82f, 0.62f, 0.68f), matLight);
            Part(PrimitiveType.Cube, "FaceScreen", head,
                 new Vector3(0f, 0.22f, -0.33f), new Vector3(0.66f, 0.46f, 0.07f), matScreen);
            // Head top vent fins.
            for (int i = 0; i < 3; i++)
                Part(PrimitiveType.Cube, "HeadFin", head,
                     new Vector3(0.22f, 0.58f, -0.16f + i * 0.16f),
                     new Vector3(0.30f, 0.07f, 0.06f), matDarkTeal);

            // Silver eye ring behind the big glowing eye.
            Transform ring = Part(PrimitiveType.Cylinder, "EyeRing", head,
                 new Vector3(0f, 0.28f, -0.37f), new Vector3(0.46f, 0.05f, 0.46f), matSilver);
            ring.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Transform pupil, eyeX, spiral;
            Parts.EyeGroup = CompanionPrimitives.BuildBigEye(head,
                 new Vector3(0f, 0.28f, -0.39f), 0.34f,
                 matScreen, matCyan, matDark, matRed,
                 out pupil, out eyeX, out spiral);
            Parts.Pupil = pupil;
            Parts.EyeX = eyeX;
            Parts.EyeSpiral = spiral;

            // Angular metal brows (animator re-angles them per mood).
            Parts.BrowL = Part(PrimitiveType.Cube, "BrowL", head,
                 new Vector3(-0.19f, 0.52f, -0.35f), new Vector3(0.28f, 0.06f, 0.05f), matGun);
            Parts.BrowL.localRotation = Quaternion.Euler(0f, 0f, -18f);
            Parts.BrowR = Part(PrimitiveType.Cube, "BrowR", head,
                 new Vector3(0.19f, 0.52f, -0.35f), new Vector3(0.28f, 0.06f, 0.05f), matGun);
            Parts.BrowR.localRotation = Quaternion.Euler(0f, 0f, 18f);

            // LED mouth: row of glowing dots on the screen.
            for (int i = 0; i < 5; i++)
                Part(PrimitiveType.Cube, "MouthLed", head,
                     new Vector3(-0.16f + i * 0.08f, 0.03f, -0.375f),
                     new Vector3(0.045f, 0.045f, 0.02f), matCyan);

            // Bolt-head ears: rotated cubes with a slot.
            for (int s = -1; s <= 1; s += 2)
            {
                Transform ear = Part(PrimitiveType.Cube, "BoltEar", head,
                     new Vector3(0.45f * s, 0.24f, 0f), new Vector3(0.10f, 0.27f, 0.27f), matSilver);
                ear.localRotation = Quaternion.Euler(45f, 0f, 0f);
                Part(PrimitiveType.Cube, "BoltSlot", head,
                     new Vector3(0.51f * s, 0.24f, 0f), new Vector3(0.03f, 0.20f, 0.05f), matDark);
            }

            // Offset antenna with cyan bulb (animator wobbles + dims it).
            Parts.Antenna = CompanionPrimitives.NewGroup("Antenna", head,
                 new Vector3(-0.26f, 0.55f, 0f));
            Parts.Antenna.localRotation = Quaternion.Euler(0f, 0f, 10f);
            Part(PrimitiveType.Cylinder, "AntennaStem", Parts.Antenna,
                 new Vector3(0f, 0.11f, 0f), new Vector3(0.04f, 0.22f, 0.04f), matSilver);
            Parts.AntennaTipRenderer = CompanionPrimitives.PartRenderer(
                 PrimitiveType.Sphere, "AntennaBulb", Parts.Antenna,
                 new Vector3(0f, 0.27f, 0f), Vector3.one * 0.13f, matCyan);
        }

        Transform Part(PrimitiveType type, string name, Transform parent,
                       Vector3 localPos, Vector3 localScale, Material mat)
        {
            return CompanionPrimitives.Part(type, name, parent, localPos, localScale, mat);
        }
    }
}
