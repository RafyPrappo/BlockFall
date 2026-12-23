using UnityEngine;
using BlockFall.Character;

namespace BlockFall.Companions
{
    /// <summary>The named parts DroneController drives.</summary>
    public class DroneVisualParts
    {
        public Transform Root;
        public Transform Body;            // tilt/bob group
        public Transform RotorL;          // spin around Y
        public Transform RotorR;
        public Transform Pupil;           // Optimizer eye look offset
        public Transform ClawL;           // pivot at body underside
        public Transform ClawR;
        public Transform CarryAnchor;     // carried box visual hangs here
        public Renderer WarningLightRenderer;
        public Renderer[] AllRenderers;
    }

    /// <summary>
    /// Builds one delivery drone from primitives. The Optimizer's
    /// little courier: gunmetal hull with a red stripe, one big red eye
    /// echoing the warehouse Optimizer eye, amber warning dome on top,
    /// twin rotors with translucent blur discs, aviation side lights
    /// (red left / green right), and a visible grip under the magnet
    /// disc: two claw arms alongside the carried box, grip pads
    /// pressed to its sides and front cables running down its front
    /// corners. ~1.5 units wide including rotors; origin at hull
    /// centre, face toward -Z. DroneController's fleet flies these in
    /// from far off-screen gripping the real next box, drops it over
    /// its column and flies away; BlockSpawner owns spawn logic.
    /// </summary>
    public class DroneVisualBuilder : MonoBehaviour
    {
        public DroneVisualParts Parts { get; private set; }

        static readonly Color Gunmetal = new Color(0.17f, 0.19f, 0.23f);
        static readonly Color GunLight = new Color(0.28f, 0.31f, 0.37f);
        static readonly Color OptimizerRed = new Color(0.85f, 0.18f, 0.13f);
        static readonly Color Silver   = new Color(0.85f, 0.88f, 0.90f);
        static readonly Color ScreenNavy = new Color(0.05f, 0.08f, 0.15f);
        static readonly Color Amber    = new Color(1.00f, 0.62f, 0.10f);
        static readonly Color Dark     = new Color(0.07f, 0.07f, 0.08f);
        static readonly Color NavGreen = new Color(0.25f, 1.00f, 0.45f);

        Material matHull, matHullLight, matRed, matSilver, matScreen,
                 matAmber, matDark, matWhite, matGreen, matBlur;

        void Awake()
        {
            Build();
        }

        public void Build()
        {
            if (Parts != null) return; // already built

            matHull = BlockFallMaterials.Make(Gunmetal, 0.45f);
            matHullLight = BlockFallMaterials.Make(GunLight, 0.45f);
            matRed = BlockFallMaterials.MakeEmissive(OptimizerRed, OptimizerRed, 1.3f);
            matSilver = BlockFallMaterials.Make(Silver, 0.7f);
            matScreen = BlockFallMaterials.Make(ScreenNavy, 0.6f);
            matAmber = BlockFallMaterials.MakeEmissive(Amber, Amber, 1.8f);
            matDark = BlockFallMaterials.Make(Dark, 0.1f);
            matWhite = BlockFallMaterials.Make(Color.white, 0.2f);
            matGreen = BlockFallMaterials.MakeEmissive(NavGreen, NavGreen, 1.5f);
            matBlur = BlockFallMaterials.MakeTransparent(new Color(0.75f, 0.78f, 0.82f, 0.16f));

            Parts = new DroneVisualParts();
            Parts.Root = CompanionPrimitives.NewGroup("DroneVisual", transform, Vector3.zero);
            Parts.Body = CompanionPrimitives.NewGroup("Body", Parts.Root, Vector3.zero);

            BuildHull();
            BuildRotors();
            BuildGripper();

            Parts.Root.localScale = Vector3.one * 0.78f; // smaller courier
            Parts.AllRenderers = Parts.Root.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer r in Parts.AllRenderers) r.sortingOrder = 90;
        }

        void BuildHull()
        {
            Transform body = Parts.Body;
            // Flattened hull + top dome.
            Part(PrimitiveType.Sphere, "Hull", body,
                 Vector3.zero, new Vector3(0.74f, 0.44f, 0.60f), matHull);
            Part(PrimitiveType.Sphere, "TopDome", body,
                 new Vector3(0f, 0.15f, 0f), new Vector3(0.52f, 0.32f, 0.46f), matHullLight);
            // Red Optimizer stripe band around the hull.
            Part(PrimitiveType.Cube, "RedStripe", body,
                 new Vector3(0f, -0.04f, 0f), new Vector3(0.72f, 0.09f, 0.58f), matRed);
            // Face screen with the one big red eye.
            Part(PrimitiveType.Cube, "FaceScreen", body,
                 new Vector3(0f, 0.03f, -0.26f), new Vector3(0.54f, 0.32f, 0.08f), matScreen);
            Part(PrimitiveType.Sphere, "EyeWhite", body,
                 new Vector3(0f, 0.04f, -0.31f), new Vector3(0.27f, 0.27f, 0.11f), matWhite);
            Parts.Pupil = CompanionPrimitives.NewGroup("Pupil", body,
                 new Vector3(0f, 0.04f, -0.36f));
            Part(PrimitiveType.Sphere, "Iris", Parts.Pupil,
                 Vector3.zero, new Vector3(0.16f, 0.16f, 0.07f), matRed);
            Part(PrimitiveType.Sphere, "PupilBall", Parts.Pupil,
                 new Vector3(0f, 0f, -0.04f), new Vector3(0.08f, 0.08f, 0.04f), matDark);
            Part(PrimitiveType.Sphere, "Highlight", Parts.Pupil,
                 new Vector3(0.045f, 0.05f, -0.06f), Vector3.one * 0.04f, matWhite);

            // Warning dome on top (controller blinks it with the telegraph).
            Part(PrimitiveType.Cylinder, "WarningBase", body,
                 new Vector3(0f, 0.30f, 0f), new Vector3(0.20f, 0.06f, 0.20f), matDark);
            Parts.WarningLightRenderer = CompanionPrimitives.PartRenderer(
                 PrimitiveType.Sphere, "WarningLight", body,
                 new Vector3(0f, 0.38f, 0f), new Vector3(0.19f, 0.15f, 0.19f), matAmber);

            // Aviation side lights: red left, green right.
            Part(PrimitiveType.Sphere, "NavLightL", body,
                 new Vector3(-0.38f, 0.02f, -0.10f), Vector3.one * 0.09f, matRed);
            Part(PrimitiveType.Sphere, "NavLightR", body,
                 new Vector3(0.38f, 0.02f, -0.10f), Vector3.one * 0.09f, matGreen);

            // Rear antenna with red tip.
            Transform antenna = CompanionPrimitives.NewGroup("Antenna", body,
                 new Vector3(0.22f, 0.24f, 0.14f));
            antenna.localRotation = Quaternion.Euler(-18f, 0f, -14f);
            Part(PrimitiveType.Cylinder, "AntennaStem", antenna,
                 new Vector3(0f, 0.10f, 0f), new Vector3(0.03f, 0.20f, 0.03f), matSilver);
            Part(PrimitiveType.Sphere, "AntennaTip", antenna,
                 new Vector3(0f, 0.23f, 0f), Vector3.one * 0.07f, matRed);

            // Underside magnet disc the box hangs from, aligned over
            // the carry anchor (local z = -0.30 cancels the drone
            // root's z so the box sits in the play plane).
            Part(PrimitiveType.Cylinder, "MagnetDisc", body,
                 new Vector3(0f, -0.23f, -0.30f), new Vector3(0.42f, 0.06f, 0.42f), matSilver);
            Part(PrimitiveType.Cylinder, "MagnetRing", body,
                 new Vector3(0f, -0.27f, -0.30f), new Vector3(0.30f, 0.04f, 0.30f), matRed);
        }

        void BuildRotors()
        {
            Parts.RotorL = BuildOneRotor(-1f);
            Parts.RotorR = BuildOneRotor(1f);
        }

        Transform BuildOneRotor(float side)
        {
            Transform body = Parts.Body;
            // Arm out to the motor pod.
            Part(PrimitiveType.Cube, "RotorArm", body,
                 new Vector3(0.47f * side, 0.14f, 0f), new Vector3(0.56f, 0.07f, 0.13f), matHull);
            Part(PrimitiveType.Cylinder, "MotorPod", body,
                 new Vector3(0.74f * side, 0.16f, 0f), new Vector3(0.17f, 0.15f, 0.17f), matHullLight);
            Part(PrimitiveType.Sphere, "MotorCap", body,
                 new Vector3(0.74f * side, 0.25f, 0f), Vector3.one * 0.10f, matRed);

            Transform rotor = CompanionPrimitives.NewGroup(
                 side < 0f ? "RotorL" : "RotorR", body, new Vector3(0.74f * side, 0.27f, 0f));
            // Four blades + hub; blur disc sells the spin at any frame rate.
            for (int i = 0; i < 2; i++)
            {
                Transform blade = Part(PrimitiveType.Cube, "Blade", rotor,
                     Vector3.zero, new Vector3(0.80f, 0.018f, 0.10f), matDark);
                blade.localRotation = Quaternion.Euler(0f, i * 90f, 0f);
            }
            Part(PrimitiveType.Sphere, "RotorHub", rotor,
                 Vector3.zero, Vector3.one * 0.09f, matSilver);
            Part(PrimitiveType.Cylinder, "BlurDisc", rotor,
                 new Vector3(0f, -0.012f, 0f), new Vector3(0.84f, 0.008f, 0.84f), matBlur);
            return rotor;
        }

        void BuildGripper()
        {
            // Two claw arms under the hull, pivoting to open/close.
            // Closed, the arms run alongside the carried box (half
            // width 0.44, centre 0.80 under the hull), grip pads press
            // its sides and front cables strap its front corners, so
            // the grip reads clearly while the drone flies in.
            Parts.ClawL = BuildOneClaw(-1f);
            Parts.ClawR = BuildOneClaw(1f);
            // Carried box centre hangs here. Local z = -0.30 cancels
            // the drone root's z so the box sits in the play plane.
            Parts.CarryAnchor = CompanionPrimitives.NewGroup("CarryAnchor", Parts.Body,
                 new Vector3(0f, -0.80f, -0.30f));
        }

        Transform BuildOneClaw(float side)
        {
            Transform claw = CompanionPrimitives.NewGroup(
                 side < 0f ? "ClawL" : "ClawR", Parts.Body,
                 new Vector3(0.52f * side, -0.18f, -0.30f));
            // Arm alongside the box, from hull to below its centre.
            Part(PrimitiveType.Cube, "ClawArm", claw,
                 new Vector3(0f, -0.50f, 0f), new Vector3(0.09f, 1.00f, 0.09f), matHullLight);
            // Grip pad pressed to the box side.
            Part(PrimitiveType.Cube, "GripPad", claw,
                 new Vector3(-0.045f * side, -0.62f, 0f),
                 new Vector3(0.10f, 0.36f, 0.34f), matDark);
            // Finger curling in under the box's lower edge.
            Transform prong = Part(PrimitiveType.Cube, "ClawProng", claw,
                 new Vector3(-0.14f * side, -1.08f, 0f),
                 new Vector3(0.34f, 0.08f, 0.09f), matSilver);
            prong.localRotation = Quaternion.Euler(0f, 0f, 14f * side);
            Part(PrimitiveType.Sphere, "ClawJoint", claw,
                 Vector3.zero, Vector3.one * 0.11f, matRed);
            // Front cable: from the claw pivot down the box's front
            // corner (in front of its front face), swinging out with
            // the claw when the grip opens.
            // Local z reaches in front of the box's front face
            // (world z -0.44) from the claw plane, so the cables
            // strap visibly over its front corners.
            Cable(claw, "GripCable",
                  new Vector3(0f, -0.02f, -0.05f),
                  new Vector3(-0.12f * side, -1.12f, -0.90f), matDark);
            Cable(claw, "GripCableBrace",
                  new Vector3(0f, -0.55f, -0.05f),
                  new Vector3(-0.12f * side, -1.12f, -0.90f), matSilver);
            return claw;
        }

        /// <summary>Thin cylinder stretched between two local points.</summary>
        void Cable(Transform parent, string name,
                   Vector3 from, Vector3 to, Material mat)
        {
            Vector3 delta = to - from;
            Transform cable = Part(PrimitiveType.Cylinder, name, parent,
                 (from + to) * 0.5f,
                 new Vector3(0.035f, delta.magnitude * 0.5f, 0.035f), mat);
            cable.localRotation = Quaternion.FromToRotation(
                Vector3.up, delta.normalized);
        }

        Transform Part(PrimitiveType type, string name, Transform parent,
                       Vector3 localPos, Vector3 localScale, Material mat)
        {
            return CompanionPrimitives.Part(type, name, parent, localPos, localScale, mat);
        }
    }
}
