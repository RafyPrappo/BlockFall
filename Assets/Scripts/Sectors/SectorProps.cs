using System.Collections.Generic;
using BlockFall.Character;
using UnityEngine;

namespace BlockFall.Sectors
{
    /// <summary>One furnace floor vent's visuals (SectorRuntime drives it).</summary>
    public class VentVisual
    {
        public float x;
        public Renderer grate;
        public Transform flame;
    }

    /// <summary>
    /// Code-built sector dressing: a palette tint washed over the
    /// warehouse background (its colours are private, so sectors tint
    /// via a transparent layer in front of the background and behind
    /// gameplay), plus primitive props per sector — icicles and frost
    /// for Cold Storage, pipes/belts/vents for the Furnace Line,
    /// U-magnets for the Magnetic Bay, emergency lights, darkness
    /// overlay and sweeping spotlight cones for Blackout Depot.
    ///
    /// Drop zone stays 11 x 0.95 = 10.45 in every sector; props dress
    /// edges and ceiling, never the columns. All colliders removed.
    /// </summary>
    public class SectorProps : MonoBehaviour
    {
        public readonly List<VentVisual> Vents = new List<VentVisual>();
        public Vector3[] MagnetPoints = new Vector3[0];

        Transform player;
        Transform playerGlow;
        Transform telegraph;
        Material blackoutMaterial; // unique: alpha is equipment-driven

        /// <summary>Blackout darkness alpha, bare vs Headlamp.</summary>
        public const float BlackoutOverlayAlpha = 0.58f;
        public const float HeadlampOverlayAlpha = 0.30f;
        readonly List<Transform> spotCones = new List<Transform>();
        readonly List<Transform> emergencyLights = new List<Transform>();
        readonly List<Transform> magnetRings = new List<Transform>();
        readonly List<Transform> beltChevrons = new List<Transform>();
        float telegraphUntil;

        public static SectorProps Build(SectorDefinition def)
        {
            var go = new GameObject("BF_SectorProps");
            SectorProps props = go.AddComponent<SectorProps>();
            props.BuildAll(def);
            return props;
        }

        public void SetPlayer(Transform playerTransform)
        {
            player = playerTransform;
        }

        /// <summary>
        /// Headlamp counter for Blackout Depot: thins the darkness
        /// overlay so the depot is dim instead of near-blind. Called
        /// by SectorRuntime at run start (equipment only changes
        /// between sectors). No-op outside the blackout sector.
        /// </summary>
        public void SetHeadlampEquipped(bool equipped)
        {
            if (blackoutMaterial == null) return;
            Color c = blackoutMaterial.color;
            c.a = equipped ? HeadlampOverlayAlpha : BlackoutOverlayAlpha;
            blackoutMaterial.color = c;
            if (blackoutMaterial.HasProperty("_BaseColor"))
                blackoutMaterial.SetColor("_BaseColor", c);
        }

        void OnDestroy()
        {
            if (blackoutMaterial != null) Destroy(blackoutMaterial);
        }

        // ---- blackout telegraph boost ----

        /// <summary>Bright column glow at the warned drop column.</summary>
        public void ShowTelegraph(float worldX)
        {
            if (telegraph == null) return;
            Vector3 pos = telegraph.position;
            pos.x = worldX;
            telegraph.position = pos;
            telegraph.gameObject.SetActive(true);
            telegraphUntil = Time.time + 1.2f;
        }

        public void HideTelegraph()
        {
            if (telegraph != null) telegraph.gameObject.SetActive(false);
        }

        void Update()
        {
            float t = Time.time;
            // Spotlight cones sweep the dark floor.
            for (int i = 0; i < spotCones.Count; i++)
            {
                Transform cone = spotCones[i];
                if (cone == null) continue;
                float x = Mathf.Sin(t * 0.45f + i * 2.4f) * 4.6f;
                cone.position = new Vector3(x, 5.6f, -0.6f);
                cone.rotation = Quaternion.Euler(0f, 0f,
                    Mathf.Sin(t * 0.45f + i * 2.4f) * -16f);
            }
            if (playerGlow != null && player != null)
                playerGlow.position = new Vector3(
                    player.position.x, 1.3f, -0.55f);
            // Emergency lights pulse by scale (shared materials must
            // not be mutated, per BlockFallMaterials' contract).
            for (int i = 0; i < emergencyLights.Count; i++)
            {
                Transform light = emergencyLights[i];
                if (light == null) continue;
                float pulse = 1f + 0.35f * Mathf.Sin(t * 4f + i * 1.7f);
                light.localScale = new Vector3(0.55f * pulse, 0.28f, 0.2f);
            }
            for (int i = 0; i < magnetRings.Count; i++)
            {
                Transform ring = magnetRings[i];
                if (ring == null) continue;
                float pulse = 1f + 0.18f * Mathf.Sin(t * 3f + i * 2.1f);
                ring.localScale = new Vector3(2.6f * pulse, 2.6f * pulse, 0.15f);
            }
            // Belt chevrons crawl outward, wrapping inside their segment.
            foreach (Transform chevron in beltChevrons)
            {
                if (chevron == null) continue;
                float dir = Mathf.Sign(chevron.position.x);
                float x = chevron.position.x + dir * 1.7f * Time.deltaTime;
                if (Mathf.Abs(x) > 4.75f) x = dir * 1.65f;
                chevron.position = new Vector3(x, chevron.position.y,
                                               chevron.position.z);
            }
            if (telegraph != null && telegraph.gameObject.activeSelf
                && Time.time > telegraphUntil)
                telegraph.gameObject.SetActive(false);
        }

        // ---- construction ----

        void BuildAll(SectorDefinition def)
        {
            if (def == null) def = SectorCatalog.Get(1);
            Transform root = transform;

            // Palette tint: in front of background layers (z 2.2..6),
            // behind gameplay (z 0), so only the warehouse re-colours.
            Prim(PrimitiveType.Cube, root, "SectorTint",
                new Vector3(0f, 4.65f, 1.0f), new Vector3(17f, 10.3f, 0.05f),
                BlockFallMaterials.MakeTransparent(def.paletteTint));

            switch (def.hazard)
            {
                case SectorHazardKind.IceFloor: BuildCold(root); break;
                case SectorHazardKind.Furnace: BuildFurnace(root); break;
                case SectorHazardKind.Magnetic: BuildMagnetic(root); break;
                case SectorHazardKind.Blackout: BuildBlackout(root); break;
                default: BuildWarehouse(root, def); break;
            }
        }

        void BuildWarehouse(Transform root, SectorDefinition def)
        {
            // Accent banner + crate stacks + safety cones at the edges.
            Material banner = BlockFallMaterials.MakeEmissive(
                def.accent * 0.7f, def.accent, 0.8f);
            Prim(PrimitiveType.Cube, root, "SectorBanner",
                new Vector3(0f, 9.55f, 1.4f), new Vector3(5.2f, 0.5f, 0.1f),
                banner);
            foreach (float side in new[] { -7.6f, 7.6f })
            {
                Prim(PrimitiveType.Cube, root, "CrateStack",
                    new Vector3(side, 0.75f, 1.2f), new Vector3(1.2f, 1.2f, 1f),
                    BlockFallMaterials.Make(new Color(0.55f, 0.42f, 0.28f), 0.2f));
                Prim(PrimitiveType.Cube, root, "CrateStackTop",
                    new Vector3(side + 0.15f, 1.8f, 1.2f),
                    new Vector3(0.9f, 0.9f, 0.9f),
                    BlockFallMaterials.Make(new Color(0.45f, 0.35f, 0.24f), 0.2f));
                // Safety cone: stacked shrinking boxes, orange/white.
                Prim(PrimitiveType.Cube, root, "ConeBase",
                    new Vector3(side * 0.88f, 0.32f, -0.4f),
                    new Vector3(0.5f, 0.35f, 0.5f),
                    BlockFallMaterials.Make(new Color(1f, 0.5f, 0.15f), 0.3f));
                Prim(PrimitiveType.Cube, root, "ConeTip",
                    new Vector3(side * 0.88f, 0.68f, -0.4f),
                    new Vector3(0.26f, 0.4f, 0.26f),
                    BlockFallMaterials.Make(new Color(0.95f, 0.93f, 0.9f), 0.3f));
            }
        }

        void BuildCold(Transform root)
        {
            Material ice = BlockFallMaterials.MakeEmissive(
                new Color(0.75f, 0.92f, 1f), new Color(0.5f, 0.8f, 1f), 0.7f);
            Material frost = BlockFallMaterials.MakeTransparent(
                new Color(0.70f, 0.90f, 1f, 0.30f));
            // Frost sheet over the whole 10.45-wide drop zone floor.
            Prim(PrimitiveType.Cube, root, "FrostFloor",
                new Vector3(0f, 0.19f, -0.15f), new Vector3(10.45f, 0.06f, 1.7f),
                frost);
            Prim(PrimitiveType.Cube, root, "FrostFloorWide",
                new Vector3(0f, 0.18f, 0.9f), new Vector3(20.8f, 0.05f, 0.8f),
                frost);
            // Icicles along the ceiling rail (rotated thin diamonds).
            var rng = new System.Random(42);
            for (int i = 0; i < 16; i++)
            {
                float x = -8.5f + i * 1.13f + (float)rng.NextDouble() * 0.4f;
                float len = 0.5f + (float)rng.NextDouble() * 0.9f;
                Transform icicle = Prim(PrimitiveType.Cube, root, "Icicle",
                    new Vector3(x, 10.3f - len * 0.5f, 1.1f), // hang from the raised soffit/skylight frame
                    new Vector3(0.16f, len, 0.16f), ice);
                icicle.rotation = Quaternion.Euler(0f, 0f, 45f);
            }
            // Snow piles + freezer door frames at the sides.
            foreach (float side in new[] { -7.4f, -5.9f, 5.9f, 7.4f })
                Prim(PrimitiveType.Sphere, root, "SnowPile",
                    new Vector3(side, 0.15f, 0.9f),
                    new Vector3(1.5f, 0.55f, 1f),
                    BlockFallMaterials.Make(new Color(0.88f, 0.94f, 1f), 0.15f));
            foreach (float side in new[] { -7.7f, 7.7f })
                Prim(PrimitiveType.Cube, root, "FreezerDoor",
                    new Vector3(side, 3.4f, 1.5f), new Vector3(1.5f, 6.4f, 0.15f),
                    BlockFallMaterials.Make(new Color(0.55f, 0.68f, 0.78f), 0.5f));
        }

        void BuildFurnace(Transform root)
        {
            Material pipe = BlockFallMaterials.Make(
                new Color(0.42f, 0.30f, 0.26f), 0.55f);
            Material belt = BlockFallMaterials.Make(
                new Color(0.16f, 0.15f, 0.17f), 0.4f);
            Material chevronMat = BlockFallMaterials.MakeEmissive(
                new Color(1f, 0.62f, 0.16f), new Color(1f, 0.5f, 0.1f), 0.9f);

            // Overhead pipes + side chimneys with glowing mouths.
            foreach (float y in new[] { 8.75f, 9.35f })
            {
                Transform p = Prim(PrimitiveType.Cylinder, root, "Pipe",
                    new Vector3(0f, y, 1.6f), new Vector3(0.45f, 8.2f, 0.45f),
                    pipe);
                p.rotation = Quaternion.Euler(0f, 0f, 90f);
            }
            foreach (float side in new[] { -7.5f, 7.5f })
            {
                Prim(PrimitiveType.Cylinder, root, "Chimney",
                    new Vector3(side, 4.6f, 1.6f), new Vector3(0.9f, 4.6f, 0.9f),
                    pipe);
                Prim(PrimitiveType.Cube, root, "FurnaceMouth",
                    new Vector3(side, 1.1f, 1.1f), new Vector3(1.5f, 1.6f, 0.2f),
                    BlockFallMaterials.MakeEmissive(
                        new Color(1f, 0.45f, 0.12f),
                        new Color(1f, 0.35f, 0.05f), 1.6f));
            }

            // Conveyor segments: |x| 1.6..4.8, pushing outward toward
            // the delivery zones. Centre stays neutral ground.
            foreach (float side in new[] { -1f, 1f })
            {
                Prim(PrimitiveType.Cube, root, "Belt",
                    new Vector3(side * 3.2f, 0.185f, -0.1f),
                    new Vector3(3.2f, 0.05f, 1.6f), belt);
                for (int i = 0; i < 4; i++)
                {
                    Transform chevron = Prim(PrimitiveType.Cube, root,
                        "BeltChevron",
                        new Vector3(side * (1.9f + i * 0.8f), 0.22f, -0.1f),
                        new Vector3(0.34f, 0.04f, 0.9f), chevronMat);
                    chevron.rotation = Quaternion.Euler(0f, side * 35f, 0f);
                    beltChevrons.Add(chevron);
                }
            }

            // Fire vents: grate (unique material, runtime recolours it
            // for the telegraph) + flame column scaled by the runtime.
            foreach (float vx in new[] { -3.6f, 0f, 3.6f })
            {
                Material grateMat = BlockFallMaterials.MakeTransparentUnique(
                    new Color(0.35f, 0.12f, 0.08f, 1f));
                Transform grate = Prim(PrimitiveType.Cube, root, "VentGrate",
                    new Vector3(vx, 0.21f, -0.1f),
                    new Vector3(1.1f, 0.06f, 1.3f), grateMat);
                Transform flame = Prim(PrimitiveType.Cube, root, "VentFlame",
                    new Vector3(vx, 0.25f, -0.1f),
                    new Vector3(0.85f, 0.05f, 0.85f),
                    BlockFallMaterials.MakeTransparent(
                        new Color(1f, 0.45f, 0.10f, 0.55f)));
                flame.gameObject.SetActive(false);
                Vents.Add(new VentVisual
                {
                    x = vx,
                    grate = grate.GetComponent<Renderer>(),
                    flame = flame,
                });
            }
        }

        void BuildMagnetic(Transform root)
        {
            MagnetPoints = new[]
            {
                new Vector3(-3.2f, 5.6f, 0f),
                new Vector3(3.2f, 5.6f, 0f),
            };
            Material red = BlockFallMaterials.MakeEmissive(
                new Color(0.85f, 0.18f, 0.20f), new Color(0.7f, 0.1f, 0.12f),
                0.8f);
            Material tip = BlockFallMaterials.Make(
                new Color(0.92f, 0.92f, 0.95f), 0.5f);
            Material ringMat = BlockFallMaterials.MakeTransparent(
                new Color(0.70f, 0.50f, 1f, 0.13f));

            foreach (Vector3 point in MagnetPoints)
            {
                // U-magnet hanging behind the drop lane, tips down.
                float z = 1.15f;
                Prim(PrimitiveType.Cube, root, "MagnetBar",
                    new Vector3(point.x, point.y + 0.85f, z),
                    new Vector3(1.7f, 0.55f, 0.55f), red);
                foreach (float leg in new[] { -0.58f, 0.58f })
                {
                    Prim(PrimitiveType.Cube, root, "MagnetLeg",
                        new Vector3(point.x + leg, point.y + 0.25f, z),
                        new Vector3(0.55f, 1.1f, 0.55f), red);
                    Prim(PrimitiveType.Cube, root, "MagnetTip",
                        new Vector3(point.x + leg, point.y - 0.45f, z),
                        new Vector3(0.55f, 0.35f, 0.55f), tip);
                }
                // Hanger to the ceiling rail.
                Prim(PrimitiveType.Cube, root, "MagnetHanger",
                    new Vector3(point.x, point.y + 2.2f, z),
                    new Vector3(0.1f, 2.2f, 0.1f),
                    BlockFallMaterials.Make(new Color(0.3f, 0.3f, 0.36f), 0.5f));
                Transform ring = Prim(PrimitiveType.Sphere, root, "MagnetRing",
                    new Vector3(point.x, point.y, 0.8f),
                    new Vector3(2.6f, 2.6f, 0.15f), ringMat);
                magnetRings.Add(ring);
            }
        }

        void BuildBlackout(Transform root)
        {
            // Darkness in FRONT of gameplay (z -1.3) so the whole depot
            // dims; HUD canvas is screen-space and stays readable.
            // Unique material: the Headlamp thins this alpha, and the
            // shared material cache must never be mutated.
            blackoutMaterial = BlockFallMaterials.MakeTransparentUnique(
                new Color(0.02f, 0.03f, 0.09f, BlackoutOverlayAlpha));
            Prim(PrimitiveType.Cube, root, "BlackoutOverlay",
                new Vector3(0f, 4.65f, -1.3f), new Vector3(17f, 10.3f, 0.05f),
                blackoutMaterial);

            // Emergency lights on the side walls.
            Material emergency = BlockFallMaterials.MakeEmissive(
                new Color(1f, 0.20f, 0.15f), new Color(1f, 0.12f, 0.08f), 1.8f);
            foreach (float x in new[] { -7.6f, -3.8f, 3.8f, 7.6f })
            {
                Transform light = Prim(PrimitiveType.Cube, root,
                    "EmergencyLight", new Vector3(x, 7.6f, -0.5f),
                    new Vector3(0.55f, 0.28f, 0.2f), emergency);
                emergencyLights.Add(light);
            }

            // Drone spotlight cones sweeping in front of the darkness.
            Material coneMat = BlockFallMaterials.MakeTransparent(
                new Color(1f, 0.90f, 0.60f, 0.10f));
            for (int i = 0; i < 2; i++)
            {
                Transform cone = Prim(PrimitiveType.Cylinder, root,
                    "SpotCone", new Vector3(i == 0 ? -3f : 3f, 5.6f, -0.6f),
                    new Vector3(2.4f, 4.6f, 0.35f), coneMat);
                spotCones.Add(cone);
            }
            // Soft glow that follows the Sorter so they never get lost.
            playerGlow = Prim(PrimitiveType.Sphere, root, "PlayerGlow",
                new Vector3(0f, 1.3f, -0.55f), new Vector3(2.8f, 2.4f, 0.2f),
                BlockFallMaterials.MakeTransparent(
                    new Color(1f, 0.88f, 0.60f, 0.14f)));

            // Telegraph boost: bright column + landing pad, shown on
            // the spawner's warning event by SectorRuntime.
            telegraph = new GameObject("TelegraphBoost").transform;
            telegraph.SetParent(root, false);
            Prim(PrimitiveType.Cube, telegraph, "TelegraphColumn",
                new Vector3(0f, 4.6f, -0.45f), new Vector3(0.95f, 8.6f, 0.05f),
                BlockFallMaterials.MakeTransparent(
                    new Color(1f, 0.80f, 0.30f, 0.20f)));
            Prim(PrimitiveType.Cube, telegraph, "TelegraphPad",
                new Vector3(0f, 0.24f, -0.45f), new Vector3(1.0f, 0.10f, 1.0f),
                BlockFallMaterials.MakeEmissive(
                    new Color(1f, 0.80f, 0.30f), new Color(1f, 0.65f, 0.15f),
                    1.8f));
            telegraph.gameObject.SetActive(false);
        }

        // ---- primitive helper (mirrors WarehouseBackground) ----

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
