using BlockFall.Character;
using BlockFall.Companions;
using UnityEngine;

namespace BlockFall.Enemies
{
    // Named-part contracts the enemy controllers animate. Same pattern as
    // DroneVisualParts / CompanionVisualParts: builders make the parts,
    // controllers only pose them. All machines face -Z (the camera),
    // chunky proportions, one big Optimizer-red eye, worn paint patches
    // and hazard stripes so they read as the same family as Rusty/Bolts
    // and the ceiling drone — but in gunmetal/red, the Optimizer's livery.

    public class SweeperParts
    {
        public Transform Root;
        public Transform Body;          // bob/tilt group, feet-anchored
        public Transform Pupil;
        public Transform EyeX;          // shown while stunned
        public Transform BrushL;        // spin around Z
        public Transform BrushR;
        public Transform WheelL;
        public Transform WheelR;
        public Renderer BeaconRenderer;
        public Renderer[] AllRenderers;
    }

    public class MagnetCraneParts
    {
        public Transform Root;
        public Transform Trolley;       // slides along the rail (local X)
        public Transform Pupil;
        public Transform EyeX;
        public Transform Cable;         // unit cylinder, scale Y = length
        public Transform Magnet;        // hangs under trolley, local Y animated
        public Transform CarryAnchor;   // stolen box visual hangs here
        public Renderer BeaconRenderer;
        public Renderer[] AllRenderers;
    }

    public class ForkliftParts
    {
        public Transform Root;
        public Transform Body;          // vibration/tilt group
        public Transform Pupil;
        public Transform EyeX;          // shown while stalled
        public Transform ForkGroup;     // fork carriage, local Y animated
        public Transform WheelFront;    // spin around Z
        public Transform WheelRear;
        public Renderer BeaconRenderer;
        public Renderer[] AllRenderers;
    }

    public class EnemyDroneParts
    {
        public Transform Root;
        public Transform Body;          // bank/bob group
        public Transform Pupil;
        public Transform RotorL;        // spin around Y
        public Transform RotorR;
        public Transform Barrel;        // sniper only (null on fast dropper)
        public Renderer BeaconRenderer;
        public Renderer[] AllRenderers;
    }

    public class BossParts
    {
        public Transform Root;
        public Transform Carriage;      // slides along gantry (local X)
        public Transform Pupil;
        public Transform EyeX;
        public Transform CoreGroup;     // hangs from carriage, local Y animated
        public Transform Core;          // the weak point itself
        public Renderer CoreRenderer;
        public Transform CageBarL;      // rotate open when core exposed
        public Transform CageBarR;
        public Transform CableL;        // unit cylinders, scale Y = length
        public Transform CableR;
        public Transform SweepPanel;    // floor pusher panel (world X animated)
        public Transform SweepCable;    // links panel to carriage
        public Renderer BeaconL;
        public Renderer BeaconR;
        public Renderer[] AllRenderers;
    }

    /// <summary>Shared palette + construction helpers for enemy builders.</summary>
    static class EnemyBuild
    {
        public static readonly Color Gunmetal = new Color(0.20f, 0.22f, 0.27f);
        public static readonly Color GunLight = new Color(0.32f, 0.35f, 0.41f);
        public static readonly Color OptimizerRed = new Color(0.85f, 0.18f, 0.13f);
        public static readonly Color Amber = new Color(1.00f, 0.62f, 0.10f);
        public static readonly Color Dark = new Color(0.08f, 0.08f, 0.09f);
        public static readonly Color Silver = new Color(0.78f, 0.81f, 0.85f);
        public static readonly Color ScreenNavy = new Color(0.05f, 0.08f, 0.15f);
        public static readonly Color WornPatch = new Color(0.16f, 0.15f, 0.14f);

        public static Material Mat(Color c, float smooth = 0.35f)
        { return BlockFallMaterials.Make(c, smooth); }

        public static Material Glow(Color c, float intensity = 1.5f)
        { return BlockFallMaterials.MakeEmissive(c, c, intensity); }

        public static Transform G(string name, Transform parent, Vector3 pos)
        { return CompanionPrimitives.NewGroup(name, parent, pos); }

        public static Transform P(PrimitiveType type, string name, Transform parent,
                                  Vector3 pos, Vector3 scale, Material mat)
        { return CompanionPrimitives.Part(type, name, parent, pos, scale, mat); }

        public static Renderer PR(PrimitiveType type, string name, Transform parent,
                                  Vector3 pos, Vector3 scale, Material mat)
        {
            return CompanionPrimitives.PartRenderer(type, name, parent, pos,
                                                    scale, mat);
        }

        /// <summary>The one big eye, Optimizer-red iris.</summary>
        public static void Eye(Transform parent, Vector3 pos, float size,
                               out Transform pupil, out Transform eyeX)
        {
            Transform spiral;
            CompanionPrimitives.BuildBigEye(parent, pos, size,
                Mat(Color.white, 0.2f), Glow(OptimizerRed, 1.35f),
                Mat(Dark, 0.1f), Glow(OptimizerRed, 1.6f),
                out pupil, out eyeX, out spiral);
            if (spiral != null) spiral.gameObject.SetActive(false);
        }

        /// <summary>Angry brow bar above the eye (the Optimizer glare).</summary>
        public static void Brow(Transform parent, Vector3 pos, float width)
        {
            Transform brow = P(PrimitiveType.Cube, "Brow", parent, pos,
                new Vector3(width, 0.09f, 0.07f), Mat(Gunmetal, 0.4f));
            brow.localRotation = Quaternion.Euler(0f, 0f, -7f);
        }

        /// <summary>Amber warning dome; controller blinks the renderer.</summary>
        public static Renderer Beacon(Transform parent, Vector3 pos, float size = 0.2f)
        {
            P(PrimitiveType.Cylinder, "BeaconBase", parent,
              pos + Vector3.down * size * 0.45f,
              new Vector3(size * 1.15f, size * 0.35f, size * 1.15f), Mat(Dark));
            return PR(PrimitiveType.Sphere, "Beacon", parent, pos,
                      new Vector3(size, size * 0.8f, size), Glow(Amber, 1.8f));
        }

        /// <summary>Diagonal hazard stripes across a front face.</summary>
        public static void HazardStripes(Transform parent, Vector3 centre,
                                         float width, float height, int count)
        {
            Material yellow = Mat(new Color(0.92f, 0.72f, 0.12f), 0.3f);
            Material black = Mat(Dark, 0.3f);
            float step = width / count;
            for (int i = 0; i < count; i++)
            {
                Transform s = P(PrimitiveType.Cube, "Stripe" + i, parent,
                    centre + new Vector3(-width * 0.5f + step * (i + 0.5f), 0f, 0f),
                    new Vector3(step * 0.72f, height, 0.04f),
                    i % 2 == 0 ? yellow : black);
                s.localRotation = Quaternion.Euler(0f, 0f, 24f);
            }
        }

        /// <summary>Worn-paint scuffs: a few dark flattened patches.</summary>
        public static void Wear(Transform parent, float halfW, float y0, float y1,
                                float z, int seed)
        {
            System.Random rng = new System.Random(seed);
            Material mat = Mat(WornPatch, 0.15f);
            for (int i = 0; i < 5; i++)
            {
                float x = (float)(rng.NextDouble() * 2.0 - 1.0) * halfW;
                float y = y0 + (float)rng.NextDouble() * (y1 - y0);
                float w = 0.10f + (float)rng.NextDouble() * 0.22f;
                Transform patch = P(PrimitiveType.Cube, "Wear" + i, parent,
                    new Vector3(x, y, z), new Vector3(w, w * 0.55f, 0.03f), mat);
                patch.localRotation = Quaternion.Euler(0f, 0f,
                    (float)(rng.NextDouble() * 50.0 - 25.0));
            }
        }

        /// <summary>Wheel/disc with visible spokes; spin the returned pivot
        /// around Z. Axis points at the camera.</summary>
        public static Transform Wheel(Transform parent, Vector3 pos, float radius,
                                      Material tyre, Material hub)
        {
            Transform pivot = G("Wheel", parent, pos);
            Transform disc = P(PrimitiveType.Cylinder, "Tyre", pivot, Vector3.zero,
                new Vector3(radius * 2f, 0.16f, radius * 2f), tyre);
            disc.localRotation = Quaternion.Euler(90f, 0f, 0f);
            for (int i = 0; i < 3; i++)
            {
                Transform spoke = P(PrimitiveType.Cube, "Spoke" + i, pivot,
                    new Vector3(0f, 0f, -0.09f),
                    new Vector3(radius * 1.7f, radius * 0.28f, 0.04f), hub);
                spoke.localRotation = Quaternion.Euler(0f, 0f, i * 60f);
            }
            P(PrimitiveType.Sphere, "Hub", pivot, new Vector3(0f, 0f, -0.10f),
              Vector3.one * radius * 0.42f, hub);
            return pivot;
        }
    }

    /// <summary>
    /// Sweeper bot: low wide floor bot, dome head with the big eye,
    /// spinning brush discs at both ends (it patrols both ways), amber
    /// beacon. Origin at floor centre; ~1.6 wide, ~1.55 tall.
    /// </summary>
    public static class SweeperVisualBuilder
    {
        public static SweeperParts Build(Transform parent)
        {
            var parts = new SweeperParts();
            Color paint = new Color(0.30f, 0.48f, 0.46f);   // worn teal
            Material matPaint = EnemyBuild.Mat(paint, 0.4f);
            Material matGun = EnemyBuild.Mat(EnemyBuild.Gunmetal, 0.45f);
            Material matDark = EnemyBuild.Mat(EnemyBuild.Dark, 0.2f);
            Material matRed = EnemyBuild.Glow(EnemyBuild.OptimizerRed, 1.3f);
            Material matSilver = EnemyBuild.Mat(EnemyBuild.Silver, 0.65f);
            Material matBrush = EnemyBuild.Mat(new Color(0.85f, 0.62f, 0.20f), 0.15f);

            parts.Root = EnemyBuild.G("SweeperVisual", parent, Vector3.zero);
            parts.Body = EnemyBuild.G("Body", parts.Root, Vector3.zero);
            Transform body = parts.Body;

            // Chassis + skirt + red Optimizer stripe.
            EnemyBuild.P(PrimitiveType.Cube, "Chassis", body,
                new Vector3(0f, 0.58f, 0f), new Vector3(1.35f, 0.72f, 0.85f), matPaint);
            EnemyBuild.P(PrimitiveType.Cube, "Skirt", body,
                new Vector3(0f, 0.20f, 0f), new Vector3(1.45f, 0.22f, 0.92f), matGun);
            EnemyBuild.P(PrimitiveType.Cube, "RedStripe", body,
                new Vector3(0f, 0.82f, -0.44f), new Vector3(1.36f, 0.12f, 0.04f), matRed);
            EnemyBuild.HazardStripes(body, new Vector3(0f, 0.20f, -0.48f), 1.3f, 0.20f, 7);
            EnemyBuild.Wear(body, 0.55f, 0.35f, 0.85f, -0.44f, 11);

            // Dome head with face screen + big eye.
            EnemyBuild.P(PrimitiveType.Sphere, "Dome", body,
                new Vector3(0f, 1.12f, 0f), new Vector3(0.78f, 0.62f, 0.70f), matPaint);
            EnemyBuild.P(PrimitiveType.Cube, "FaceScreen", body,
                new Vector3(0f, 1.12f, -0.30f), new Vector3(0.58f, 0.50f, 0.10f),
                EnemyBuild.Mat(EnemyBuild.ScreenNavy, 0.6f));
            EnemyBuild.Eye(body, new Vector3(0f, 1.14f, -0.38f), 0.40f,
                           out parts.Pupil, out parts.EyeX);
            EnemyBuild.Brow(body, new Vector3(0f, 1.42f, -0.38f), 0.52f);
            parts.BeaconRenderer = EnemyBuild.Beacon(body, new Vector3(0.30f, 1.52f, 0f), 0.18f);

            // Side vents + stubby arms with pusher plates.
            for (int s = -1; s <= 1; s += 2)
            {
                EnemyBuild.P(PrimitiveType.Cube, "Vent", body,
                    new Vector3(s * 0.69f, 0.62f, 0f), new Vector3(0.05f, 0.34f, 0.5f), matDark);
                Transform arm = EnemyBuild.G("Arm", body, new Vector3(s * 0.66f, 0.78f, -0.1f));
                arm.localRotation = Quaternion.Euler(0f, 0f, s * 18f);
                EnemyBuild.P(PrimitiveType.Cube, "ArmSeg", arm,
                    new Vector3(s * 0.14f, -0.16f, 0f), new Vector3(0.16f, 0.44f, 0.18f), matGun);
                EnemyBuild.P(PrimitiveType.Cube, "PusherPlate", arm,
                    new Vector3(s * 0.20f, -0.42f, 0f), new Vector3(0.10f, 0.42f, 0.55f), matSilver);
            }

            // Brush discs both ends + wheels.
            parts.BrushL = Brush(body, new Vector3(-0.78f, 0.30f, -0.05f), matBrush, matGun);
            parts.BrushR = Brush(body, new Vector3(0.78f, 0.30f, -0.05f), matBrush, matGun);
            parts.WheelL = EnemyBuild.Wheel(body, new Vector3(-0.42f, 0.24f, 0.30f),
                                            0.24f, matDark, matSilver);
            parts.WheelR = EnemyBuild.Wheel(body, new Vector3(0.42f, 0.24f, 0.30f),
                                            0.24f, matDark, matSilver);

            parts.AllRenderers = parts.Root.GetComponentsInChildren<Renderer>(true);
            return parts;
        }

        static Transform Brush(Transform parent, Vector3 pos, Material bristle, Material hub)
        {
            Transform pivot = EnemyBuild.G("Brush", parent, pos);
            Transform disc = EnemyBuild.P(PrimitiveType.Cylinder, "BrushDisc", pivot,
                Vector3.zero, new Vector3(0.58f, 0.20f, 0.58f), bristle);
            disc.localRotation = Quaternion.Euler(90f, 0f, 0f);
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f * Mathf.Deg2Rad;
                Transform tuft = EnemyBuild.P(PrimitiveType.Cube, "Tuft" + i, pivot,
                    new Vector3(Mathf.Cos(a) * 0.30f, Mathf.Sin(a) * 0.30f, -0.06f),
                    new Vector3(0.16f, 0.09f, 0.10f), bristle);
                tuft.localRotation = Quaternion.Euler(0f, 0f, i * 60f);
            }
            EnemyBuild.P(PrimitiveType.Sphere, "BrushHub", pivot,
                new Vector3(0f, 0f, -0.12f), Vector3.one * 0.20f, hub);
            return pivot;
        }
    }

    /// <summary>
    /// Magnet crane: ceiling rail spanning the field, trolley with the
    /// big eye, cable + red/white horseshoe magnet. Origin at rail
    /// centre; controller slides the trolley and lowers the magnet.
    /// </summary>
    public static class MagnetCraneVisualBuilder
    {
        public static MagnetCraneParts Build(Transform parent)
        {
            var parts = new MagnetCraneParts();
            Material matGun = EnemyBuild.Mat(EnemyBuild.Gunmetal, 0.45f);
            Material matLight = EnemyBuild.Mat(EnemyBuild.GunLight, 0.45f);
            Material matDark = EnemyBuild.Mat(EnemyBuild.Dark, 0.2f);
            Material matRed = EnemyBuild.Glow(EnemyBuild.OptimizerRed, 1.3f);
            Material matSilver = EnemyBuild.Mat(EnemyBuild.Silver, 0.65f);

            parts.Root = EnemyBuild.G("MagnetCraneVisual", parent, Vector3.zero);

            // Rail + end stops + hanging brackets.
            EnemyBuild.P(PrimitiveType.Cube, "Rail", parts.Root,
                new Vector3(0f, 0.28f, 0.25f), new Vector3(15.4f, 0.22f, 0.30f), matGun);
            EnemyBuild.P(PrimitiveType.Cube, "RailStripe", parts.Root,
                new Vector3(0f, 0.28f, 0.08f), new Vector3(15.4f, 0.07f, 0.04f), matRed);
            for (int s = -1; s <= 1; s += 2)
            {
                EnemyBuild.P(PrimitiveType.Cube, "EndStop", parts.Root,
                    new Vector3(s * 7.55f, 0.10f, 0.25f), new Vector3(0.28f, 0.55f, 0.4f), matDark);
                EnemyBuild.P(PrimitiveType.Cube, "Bracket", parts.Root,
                    new Vector3(s * 4.8f, 0.62f, 0.25f), new Vector3(0.18f, 0.5f, 0.2f), matGun);
            }

            // Trolley (slides on rail).
            parts.Trolley = EnemyBuild.G("Trolley", parts.Root, new Vector3(0f, 0f, 0f));
            Transform trolley = parts.Trolley;
            EnemyBuild.P(PrimitiveType.Cube, "TrolleyBody", trolley,
                new Vector3(0f, -0.18f, 0.1f), new Vector3(1.15f, 0.72f, 0.80f), matLight);
            EnemyBuild.P(PrimitiveType.Cube, "TrolleyStripe", trolley,
                new Vector3(0f, -0.42f, -0.32f), new Vector3(1.16f, 0.12f, 0.04f), matRed);
            EnemyBuild.Wear(trolley, 0.45f, -0.45f, 0.05f, -0.32f, 23);
            for (int s = -1; s <= 1; s += 2)
                EnemyBuild.Wheel(trolley, new Vector3(s * 0.38f, 0.28f, 0.05f),
                                 0.17f, matDark, matSilver);
            EnemyBuild.P(PrimitiveType.Cube, "FaceScreen", trolley,
                new Vector3(0f, -0.10f, -0.32f), new Vector3(0.62f, 0.52f, 0.10f),
                EnemyBuild.Mat(EnemyBuild.ScreenNavy, 0.6f));
            EnemyBuild.Eye(trolley, new Vector3(0f, -0.08f, -0.40f), 0.42f,
                           out parts.Pupil, out parts.EyeX);
            EnemyBuild.Brow(trolley, new Vector3(0f, 0.20f, -0.40f), 0.55f);
            parts.BeaconRenderer = EnemyBuild.Beacon(trolley, new Vector3(0.42f, 0.30f, 0.1f), 0.18f);

            // Cable: unit cylinder centred, controller scales/positions it.
            parts.Cable = EnemyBuild.P(PrimitiveType.Cylinder, "Cable", trolley,
                new Vector3(0f, -0.85f, 0f), new Vector3(0.07f, 0.6f, 0.07f), matDark);

            // Horseshoe magnet: top bar + two legs with pale tips.
            parts.Magnet = EnemyBuild.G("Magnet", trolley, new Vector3(0f, -1.55f, 0f));
            Transform magnet = parts.Magnet;
            Material matMagnet = EnemyBuild.Mat(new Color(0.72f, 0.16f, 0.13f), 0.35f);
            EnemyBuild.P(PrimitiveType.Cube, "MagnetTop", magnet,
                new Vector3(0f, 0.22f, 0f), new Vector3(0.95f, 0.30f, 0.55f), matMagnet);
            for (int s = -1; s <= 1; s += 2)
            {
                EnemyBuild.P(PrimitiveType.Cube, "MagnetLeg", magnet,
                    new Vector3(s * 0.33f, -0.12f, 0f), new Vector3(0.30f, 0.55f, 0.55f), matMagnet);
                EnemyBuild.P(PrimitiveType.Cube, "MagnetTip", magnet,
                    new Vector3(s * 0.33f, -0.46f, 0f), new Vector3(0.30f, 0.16f, 0.55f), matSilver);
            }
            EnemyBuild.P(PrimitiveType.Sphere, "MagnetEye", magnet,
                new Vector3(0f, 0.22f, -0.30f), new Vector3(0.22f, 0.22f, 0.10f), matRed);
            parts.CarryAnchor = EnemyBuild.G("CarryAnchor", magnet,
                                             new Vector3(0f, -1.05f, 0f));

            parts.AllRenderers = parts.Root.GetComponentsInChildren<Renderer>(true);
            return parts;
        }
    }

    /// <summary>
    /// Rogue forklift: worn hazard-yellow body, mast + forks facing +X
    /// (controller flips Root scale.x to charge either way), overhead
    /// guard, big eye in the cab, beacon, exhaust stack. Origin at
    /// floor centre; ~2.9 long with forks, ~2.15 tall.
    /// </summary>
    public static class ForkliftVisualBuilder
    {
        public static ForkliftParts Build(Transform parent)
        {
            var parts = new ForkliftParts();
            Color paint = new Color(0.88f, 0.64f, 0.14f);   // worn hazard yellow
            Material matPaint = EnemyBuild.Mat(paint, 0.4f);
            Material matGun = EnemyBuild.Mat(EnemyBuild.Gunmetal, 0.45f);
            Material matDark = EnemyBuild.Mat(EnemyBuild.Dark, 0.2f);
            Material matRed = EnemyBuild.Glow(EnemyBuild.OptimizerRed, 1.3f);
            Material matSilver = EnemyBuild.Mat(EnemyBuild.Silver, 0.65f);

            parts.Root = EnemyBuild.G("ForkliftVisual", parent, Vector3.zero);
            parts.Body = EnemyBuild.G("Body", parts.Root, Vector3.zero);
            Transform body = parts.Body;

            // Body + rounded counterweight + stripe + wear.
            EnemyBuild.P(PrimitiveType.Cube, "BodyMain", body,
                new Vector3(-0.15f, 0.82f, 0f), new Vector3(1.85f, 0.95f, 0.95f), matPaint);
            EnemyBuild.P(PrimitiveType.Sphere, "Counterweight", body,
                new Vector3(-1.02f, 0.82f, 0f), new Vector3(0.55f, 0.95f, 0.92f), matPaint);
            EnemyBuild.P(PrimitiveType.Cube, "RedStripe", body,
                new Vector3(-0.15f, 0.52f, -0.49f), new Vector3(1.86f, 0.14f, 0.04f), matRed);
            EnemyBuild.HazardStripes(body, new Vector3(-1.05f, 1.18f, -0.40f), 0.5f, 0.22f, 4);
            EnemyBuild.Wear(body, 0.8f, 0.45f, 1.2f, -0.49f, 37);

            // Overhead guard: posts + roof.
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    EnemyBuild.P(PrimitiveType.Cube, "GuardPost", body,
                        new Vector3(-0.15f + sx * 0.62f, 1.68f, sz * 0.40f),
                        new Vector3(0.10f, 0.85f, 0.10f), matGun);
            EnemyBuild.P(PrimitiveType.Cube, "GuardRoof", body,
                new Vector3(-0.15f, 2.14f, 0f), new Vector3(1.45f, 0.12f, 0.95f), matGun);
            EnemyBuild.P(PrimitiveType.Cube, "Seat", body,
                new Vector3(-0.45f, 1.38f, 0f), new Vector3(0.55f, 0.18f, 0.6f), matDark);

            // Cab face: screen + big eye looking down the forks.
            EnemyBuild.P(PrimitiveType.Cube, "FaceScreen", body,
                new Vector3(0.28f, 1.62f, -0.42f), new Vector3(0.66f, 0.62f, 0.10f),
                EnemyBuild.Mat(EnemyBuild.ScreenNavy, 0.6f));
            EnemyBuild.Eye(body, new Vector3(0.28f, 1.64f, -0.50f), 0.46f,
                           out parts.Pupil, out parts.EyeX);
            EnemyBuild.Brow(body, new Vector3(0.28f, 1.96f, -0.50f), 0.58f);
            parts.BeaconRenderer = EnemyBuild.Beacon(body, new Vector3(-0.70f, 2.34f, 0f), 0.20f);

            // Exhaust stack with soot tip.
            EnemyBuild.P(PrimitiveType.Cylinder, "Exhaust", body,
                new Vector3(-0.92f, 1.55f, 0.30f), new Vector3(0.13f, 0.85f, 0.13f), matGun);
            EnemyBuild.P(PrimitiveType.Cylinder, "ExhaustTip", body,
                new Vector3(-0.92f, 2.00f, 0.30f), new Vector3(0.16f, 0.14f, 0.16f), matDark);

            // Mast rails + cross bars at the front (+X).
            for (int sz = -1; sz <= 1; sz += 2)
                EnemyBuild.P(PrimitiveType.Cube, "MastRail", body,
                    new Vector3(0.92f, 1.10f, sz * 0.38f),
                    new Vector3(0.14f, 2.20f, 0.14f), matGun);
            for (int i = 0; i < 3; i++)
                EnemyBuild.P(PrimitiveType.Cube, "MastBar", body,
                    new Vector3(0.92f, 0.45f + i * 0.75f, 0f),
                    new Vector3(0.10f, 0.12f, 0.85f), matGun);

            // Fork carriage (controller raises/lowers it).
            parts.ForkGroup = EnemyBuild.G("ForkGroup", body, new Vector3(0.98f, 0f, 0f));
            EnemyBuild.P(PrimitiveType.Cube, "ForkCarriage", parts.ForkGroup,
                new Vector3(0f, 0.42f, 0f), new Vector3(0.12f, 0.70f, 0.85f), matSilver);
            for (int sz = -1; sz <= 1; sz += 2)
            {
                EnemyBuild.P(PrimitiveType.Cube, "Fork", parts.ForkGroup,
                    new Vector3(0.55f, 0.10f, sz * 0.28f),
                    new Vector3(1.15f, 0.09f, 0.20f), matSilver);
                EnemyBuild.P(PrimitiveType.Cube, "ForkTip", parts.ForkGroup,
                    new Vector3(1.16f, 0.10f, sz * 0.28f),
                    new Vector3(0.14f, 0.05f, 0.20f), matRed);
            }

            parts.WheelFront = EnemyBuild.Wheel(body, new Vector3(0.58f, 0.44f, -0.30f),
                                                0.44f, matDark, matPaint);
            parts.WheelRear = EnemyBuild.Wheel(body, new Vector3(-0.72f, 0.34f, -0.30f),
                                               0.34f, matDark, matPaint);

            parts.AllRenderers = parts.Root.GetComponentsInChildren<Renderer>(true);
            return parts;
        }
    }

    /// <summary>
    /// Rogue drone variants. Fast dropper: small orange dart, twin
    /// rotors, claw gripper. Sniper: bigger dark hull, long downward
    /// lens barrel, oversized red eye. Origin at hull centre.
    /// </summary>
    public static class EnemyDroneVisualBuilder
    {
        public static EnemyDroneParts BuildFast(Transform parent)
        {
            var parts = new EnemyDroneParts();
            Material matPaint = EnemyBuild.Mat(new Color(0.85f, 0.42f, 0.14f), 0.4f);
            Material matGun = EnemyBuild.Mat(EnemyBuild.Gunmetal, 0.45f);
            Material matDark = EnemyBuild.Mat(EnemyBuild.Dark, 0.2f);
            Material matRed = EnemyBuild.Glow(EnemyBuild.OptimizerRed, 1.4f);
            Material matBlur = BlockFallMaterials.MakeTransparent(
                new Color(0.75f, 0.78f, 0.82f, 0.16f));

            parts.Root = EnemyBuild.G("FastDroneVisual", parent, Vector3.zero);
            parts.Body = EnemyBuild.G("Body", parts.Root, Vector3.zero);
            Transform body = parts.Body;

            EnemyBuild.P(PrimitiveType.Sphere, "Hull", body, Vector3.zero,
                new Vector3(0.62f, 0.40f, 0.52f), matPaint);
            EnemyBuild.P(PrimitiveType.Cube, "RedStripe", body,
                new Vector3(0f, -0.05f, 0f), new Vector3(0.60f, 0.09f, 0.50f), matRed);
            EnemyBuild.P(PrimitiveType.Cube, "FaceScreen", body,
                new Vector3(0f, 0.03f, -0.23f), new Vector3(0.44f, 0.30f, 0.08f),
                EnemyBuild.Mat(EnemyBuild.ScreenNavy, 0.6f));
            EnemyBuild.Eye(body, new Vector3(0f, 0.04f, -0.29f), 0.30f,
                           out parts.Pupil, out Transform eyeX);
            eyeX.gameObject.SetActive(false);
            parts.BeaconRenderer = EnemyBuild.Beacon(body, new Vector3(0f, 0.30f, 0f), 0.14f);

            parts.RotorL = Rotor(body, -0.42f, matGun, matBlur);
            parts.RotorR = Rotor(body, 0.42f, matGun, matBlur);

            // Claw gripper under the hull.
            EnemyBuild.P(PrimitiveType.Cylinder, "ClawStem", body,
                new Vector3(0f, -0.28f, 0f), new Vector3(0.10f, 0.22f, 0.10f), matGun);
            for (int s = -1; s <= 1; s += 2)
            {
                Transform claw = EnemyBuild.P(PrimitiveType.Cube, "Claw", body,
                    new Vector3(s * 0.16f, -0.48f, 0f),
                    new Vector3(0.08f, 0.34f, 0.12f), matDark);
                claw.localRotation = Quaternion.Euler(0f, 0f, -s * 22f);
            }

            parts.AllRenderers = parts.Root.GetComponentsInChildren<Renderer>(true);
            return parts;
        }

        public static EnemyDroneParts BuildSniper(Transform parent)
        {
            var parts = new EnemyDroneParts();
            Material matGun = EnemyBuild.Mat(EnemyBuild.Gunmetal, 0.45f);
            Material matLight = EnemyBuild.Mat(EnemyBuild.GunLight, 0.45f);
            Material matDark = EnemyBuild.Mat(EnemyBuild.Dark, 0.2f);
            Material matRed = EnemyBuild.Glow(EnemyBuild.OptimizerRed, 1.5f);
            Material matSilver = EnemyBuild.Mat(EnemyBuild.Silver, 0.65f);
            Material matBlur = BlockFallMaterials.MakeTransparent(
                new Color(0.75f, 0.78f, 0.82f, 0.16f));

            parts.Root = EnemyBuild.G("SniperDroneVisual", parent, Vector3.zero);
            parts.Body = EnemyBuild.G("Body", parts.Root, Vector3.zero);
            Transform body = parts.Body;

            EnemyBuild.P(PrimitiveType.Sphere, "Hull", body, Vector3.zero,
                new Vector3(0.92f, 0.58f, 0.72f), matGun);
            EnemyBuild.P(PrimitiveType.Sphere, "TopDome", body,
                new Vector3(0f, 0.20f, 0f), new Vector3(0.62f, 0.38f, 0.55f), matLight);
            EnemyBuild.P(PrimitiveType.Cube, "RedStripe", body,
                new Vector3(0f, -0.10f, 0f), new Vector3(0.90f, 0.11f, 0.70f), matRed);
            EnemyBuild.Wear(body, 0.35f, -0.2f, 0.25f, -0.35f, 41);
            EnemyBuild.P(PrimitiveType.Cube, "FaceScreen", body,
                new Vector3(0f, 0.05f, -0.32f), new Vector3(0.66f, 0.48f, 0.10f),
                EnemyBuild.Mat(EnemyBuild.ScreenNavy, 0.6f));
            EnemyBuild.Eye(body, new Vector3(0f, 0.06f, -0.40f), 0.46f,
                           out parts.Pupil, out Transform eyeX);
            eyeX.gameObject.SetActive(false);
            EnemyBuild.Brow(body, new Vector3(0f, 0.36f, -0.40f), 0.60f);
            parts.BeaconRenderer = EnemyBuild.Beacon(body, new Vector3(0.30f, 0.48f, 0f), 0.16f);

            parts.RotorL = Rotor(body, -0.62f, matGun, matBlur);
            parts.RotorR = Rotor(body, 0.62f, matGun, matBlur);

            // Long downward lens barrel: the telegraph made physical.
            parts.Barrel = EnemyBuild.G("Barrel", body, new Vector3(0f, -0.30f, 0f));
            EnemyBuild.P(PrimitiveType.Cylinder, "BarrelTube", parts.Barrel,
                new Vector3(0f, -0.30f, 0f), new Vector3(0.34f, 0.62f, 0.34f), matDark);
            EnemyBuild.P(PrimitiveType.Cylinder, "BarrelRing", parts.Barrel,
                new Vector3(0f, -0.58f, 0f), new Vector3(0.42f, 0.14f, 0.42f), matSilver);
            EnemyBuild.P(PrimitiveType.Sphere, "Lens", parts.Barrel,
                new Vector3(0f, -0.66f, 0f), new Vector3(0.30f, 0.16f, 0.30f), matRed);

            parts.AllRenderers = parts.Root.GetComponentsInChildren<Renderer>(true);
            return parts;
        }

        static Transform Rotor(Transform parent, float x, Material arm, Material blur)
        {
            Transform mount = EnemyBuild.G("RotorMount", parent, new Vector3(x, 0.16f, 0f));
            EnemyBuild.P(PrimitiveType.Cube, "RotorArm", mount,
                new Vector3(-x * 0.35f, -0.04f, 0f),
                new Vector3(Mathf.Abs(x) * 0.8f, 0.08f, 0.12f), arm);
            Transform rotor = EnemyBuild.G("Rotor", mount, Vector3.zero);
            EnemyBuild.P(PrimitiveType.Cylinder, "BlurDisc", rotor,
                Vector3.zero, new Vector3(0.62f, 0.02f, 0.62f), blur);
            for (int i = 0; i < 2; i++)
            {
                Transform blade = EnemyBuild.P(PrimitiveType.Cube, "Blade" + i, rotor,
                    Vector3.zero, new Vector3(0.60f, 0.03f, 0.09f), arm);
                blade.localRotation = Quaternion.Euler(0f, i * 90f, 0f);
            }
            return rotor;
        }
    }

    /// <summary>
    /// Construct Conductor (boss): gantry beam across the arena top,
    /// side towers behind the delivery pads, a carriage with the big
    /// eye sliding the beam, the glowing core hanging on cables inside
    /// a cage that opens when exposed, and a floor sweep panel.
    /// Origin at arena centre floor; controller positions the root and
    /// animates carriage/core/panel in local space.
    /// </summary>
    public static class BossVisualBuilder
    {
        public const float GantryY = 8.85f;
        public const float TowerX = 5.55f;

        public static BossParts Build(Transform parent)
        {
            var parts = new BossParts();
            Material matGun = EnemyBuild.Mat(EnemyBuild.Gunmetal, 0.45f);
            Material matLight = EnemyBuild.Mat(EnemyBuild.GunLight, 0.45f);
            Material matDark = EnemyBuild.Mat(EnemyBuild.Dark, 0.2f);
            Material matRed = EnemyBuild.Glow(EnemyBuild.OptimizerRed, 1.4f);
            Material matSilver = EnemyBuild.Mat(EnemyBuild.Silver, 0.65f);

            parts.Root = EnemyBuild.G("BossVisual", parent, Vector3.zero);
            Transform root = parts.Root;

            // Side towers (behind play plane, outside the drop zone).
            for (int s = -1; s <= 1; s += 2)
            {
                Transform tower = EnemyBuild.G("Tower", root,
                    new Vector3(s * TowerX, 0f, 0.55f));
                EnemyBuild.P(PrimitiveType.Cube, "TowerMain", tower,
                    new Vector3(0f, GantryY * 0.5f, 0f),
                    new Vector3(0.85f, GantryY, 0.85f), matGun);
                EnemyBuild.P(PrimitiveType.Cube, "TowerStripe", tower,
                    new Vector3(0f, GantryY * 0.5f, -0.44f),
                    new Vector3(0.20f, GantryY * 0.92f, 0.04f), matRed);
                EnemyBuild.P(PrimitiveType.Cube, "TowerBase", tower,
                    new Vector3(0f, 0.35f, 0f), new Vector3(1.25f, 0.7f, 1.15f), matDark);
                EnemyBuild.HazardStripes(tower, new Vector3(0f, 0.35f, -0.60f),
                                         1.15f, 0.55f, 5);
                EnemyBuild.Wear(tower, 0.3f, 1.2f, 7.5f, -0.44f, s > 0 ? 53 : 59);
                for (int i = 0; i < 4; i++)
                    EnemyBuild.P(PrimitiveType.Sphere, "TowerLamp" + i, tower,
                        new Vector3(0f, 1.8f + i * 1.7f, -0.46f),
                        Vector3.one * 0.16f, matRed);
            }
            parts.BeaconL = EnemyBuild.Beacon(root,
                new Vector3(-TowerX, GantryY + 0.35f, 0.55f), 0.24f);
            parts.BeaconR = EnemyBuild.Beacon(root,
                new Vector3(TowerX, GantryY + 0.35f, 0.55f), 0.24f);

            // Gantry beam + rail + stripe.
            EnemyBuild.P(PrimitiveType.Cube, "Gantry", root,
                new Vector3(0f, GantryY, 0.35f), new Vector3(12.4f, 0.62f, 0.80f), matGun);
            EnemyBuild.P(PrimitiveType.Cube, "GantryStripe", root,
                new Vector3(0f, GantryY - 0.18f, -0.07f),
                new Vector3(12.4f, 0.14f, 0.04f), matRed);
            EnemyBuild.P(PrimitiveType.Cube, "GantryRail", root,
                new Vector3(0f, GantryY - 0.42f, 0.20f),
                new Vector3(11.6f, 0.16f, 0.30f), matDark);
            EnemyBuild.HazardStripes(root, new Vector3(0f, GantryY + 0.18f, -0.07f),
                                     11.8f, 0.22f, 24);

            // Carriage: the conductor's head.
            parts.Carriage = EnemyBuild.G("Carriage", root,
                new Vector3(0f, GantryY - 0.95f, 0f));
            Transform carriage = parts.Carriage;
            EnemyBuild.P(PrimitiveType.Cube, "CarriageBody", carriage,
                Vector3.zero, new Vector3(1.9f, 1.15f, 1.0f), matLight);
            EnemyBuild.P(PrimitiveType.Sphere, "CarriageDome", carriage,
                new Vector3(0f, 0.55f, 0f), new Vector3(1.3f, 0.7f, 0.9f), matGun);
            EnemyBuild.P(PrimitiveType.Cube, "CarriageStripe", carriage,
                new Vector3(0f, -0.42f, -0.52f), new Vector3(1.92f, 0.16f, 0.04f), matRed);
            EnemyBuild.Wear(carriage, 0.8f, -0.4f, 0.4f, -0.52f, 61);
            for (int s = -1; s <= 1; s += 2)
                EnemyBuild.Wheel(carriage, new Vector3(s * 0.62f, 0.62f, 0.1f),
                                 0.24f, matDark, matSilver);
            EnemyBuild.P(PrimitiveType.Cube, "FaceScreen", carriage,
                new Vector3(0f, 0.05f, -0.52f), new Vector3(1.15f, 0.85f, 0.10f),
                EnemyBuild.Mat(EnemyBuild.ScreenNavy, 0.6f));
            EnemyBuild.Eye(carriage, new Vector3(0f, 0.08f, -0.62f), 0.72f,
                           out parts.Pupil, out parts.EyeX);
            EnemyBuild.Brow(carriage, new Vector3(0f, 0.52f, -0.62f), 0.95f);
            // Conductor batons: little arms that wave during attacks.
            for (int s = -1; s <= 1; s += 2)
            {
                Transform arm = EnemyBuild.G("BatonArm", carriage,
                    new Vector3(s * 1.0f, 0.25f, -0.2f));
                arm.localRotation = Quaternion.Euler(0f, 0f, s * -35f);
                EnemyBuild.P(PrimitiveType.Cube, "ArmSeg", arm,
                    new Vector3(s * 0.30f, 0f, 0f), new Vector3(0.62f, 0.16f, 0.16f), matGun);
                EnemyBuild.P(PrimitiveType.Cylinder, "Baton", arm,
                    new Vector3(s * 0.68f, 0.22f, 0f), new Vector3(0.05f, 0.55f, 0.05f),
                    matSilver);
                EnemyBuild.P(PrimitiveType.Sphere, "BatonTip", arm,
                    new Vector3(s * 0.68f, 0.52f, 0f), Vector3.one * 0.13f, matRed);
            }

            // Cables from carriage to core (unit cylinders, scaled).
            parts.CableL = EnemyBuild.P(PrimitiveType.Cylinder, "CableL", carriage,
                new Vector3(-0.45f, -1.0f, 0f), new Vector3(0.07f, 1f, 0.07f), matDark);
            parts.CableR = EnemyBuild.P(PrimitiveType.Cylinder, "CableR", carriage,
                new Vector3(0.45f, -1.0f, 0f), new Vector3(0.07f, 1f, 0.07f), matDark);

            // Core group: glowing weak point in an opening cage.
            parts.CoreGroup = EnemyBuild.G("CoreGroup", carriage,
                                           new Vector3(0f, -1.6f, 0f));
            Transform coreGroup = parts.CoreGroup;
            EnemyBuild.P(PrimitiveType.Cube, "CoreMount", coreGroup,
                new Vector3(0f, 0.62f, 0f), new Vector3(1.25f, 0.30f, 0.80f), matGun);
            parts.CoreRenderer = EnemyBuild.PR(PrimitiveType.Sphere, "Core", coreGroup,
                Vector3.zero, new Vector3(0.95f, 0.95f, 0.70f),
                EnemyBuild.Glow(new Color(1f, 0.55f, 0.15f), 1.8f));
            parts.Core = parts.CoreRenderer.transform;
            EnemyBuild.P(PrimitiveType.Sphere, "CoreInner", coreGroup,
                new Vector3(0f, 0f, -0.30f), new Vector3(0.45f, 0.45f, 0.25f),
                EnemyBuild.Glow(new Color(1f, 0.85f, 0.35f), 2.0f));
            parts.CageBarL = CageSide(coreGroup, -1, matSilver, matRed);
            parts.CageBarR = CageSide(coreGroup, 1, matSilver, matRed);

            // Sweep panel: floor pusher hanging from the carriage.
            parts.SweepPanel = EnemyBuild.G("SweepPanel", root,
                                            new Vector3(-6.2f, 0f, 0.15f));
            Transform panel = parts.SweepPanel;
            EnemyBuild.P(PrimitiveType.Cube, "PanelMain", panel,
                new Vector3(0f, 0.85f, 0f), new Vector3(0.38f, 1.55f, 0.95f), matLight);
            EnemyBuild.P(PrimitiveType.Cube, "PanelStripe", panel,
                new Vector3(0f, 1.45f, -0.50f), new Vector3(0.40f, 0.16f, 0.04f), matRed);
            EnemyBuild.HazardStripes(panel, new Vector3(0f, 0.35f, -0.50f),
                                     0.36f, 0.55f, 2);
            EnemyBuild.Eye(panel, new Vector3(0f, 1.05f, -0.52f), 0.34f,
                           out Transform panelPupil, out Transform panelX);
            panelX.gameObject.SetActive(false);
            parts.SweepCable = EnemyBuild.P(PrimitiveType.Cylinder, "SweepCable",
                panel, new Vector3(0f, 4.6f, 0.1f),
                new Vector3(0.06f, 3.0f, 0.06f), matDark);
            panel.gameObject.SetActive(false); // shown during sweep attack

            parts.AllRenderers = parts.Root.GetComponentsInChildren<Renderer>(true);
            return parts;
        }

        static Transform CageSide(Transform parent, int side, Material bar, Material tip)
        {
            Transform pivot = EnemyBuild.G(side < 0 ? "CageL" : "CageR", parent,
                                           new Vector3(side * 0.55f, 0.55f, 0f));
            for (int i = 0; i < 3; i++)
            {
                float z = -0.30f + i * 0.30f;
                EnemyBuild.P(PrimitiveType.Cube, "CageBar" + i, pivot,
                    new Vector3(0f, -0.55f, z), new Vector3(0.10f, 1.15f, 0.10f), bar);
            }
            EnemyBuild.P(PrimitiveType.Cube, "CageFoot", pivot,
                new Vector3(-side * 0.18f, -1.12f, 0f),
                new Vector3(0.45f, 0.12f, 0.75f), tip);
            return pivot;
        }
    }
}
