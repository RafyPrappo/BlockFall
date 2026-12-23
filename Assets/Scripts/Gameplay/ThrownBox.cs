using BlockFall.Audio;
using BlockFall.Character;
using BlockFall.Boxes;
using BlockFall.Companions;
using BlockFall.Effects;
using UnityEngine;

namespace BlockFall.Gameplay
{
    /// <summary>
    /// Marker + shared spawn/trajectory helpers for a box thrown on
    /// purpose (P1 carry-throw, P2 companion throw). The projectile
    /// itself is a plain Block in its Launched state, so it flies with
    /// exactly the headbutt-launch mechanics (gravity 14, spin, 3s life)
    /// and needs no new physics.
    ///
    /// The marker is how CompanionBase tells a friendly throw apart from
    /// a headbutt-launched box: unmarked launched boxes still damage
    /// companions, marked ones are delivered (reward + reaction via
    /// PlayerInteractor.AwardDelivery). A short grace period plus an
    /// origin-side exclusion stop a companion instantly "delivering" a
    /// box to itself the frame P2 throws it.
    ///
    /// Grid safety: the spawned Block gets column/row = -1 before
    /// Launch, so Block.RemoveFromGrid / GridManager.RemoveBlockAndCollapse
    /// no-op instead of corrupting column 0. The carried box it replaces
    /// was already removed from the grid when it was caught.
    /// </summary>
    public class ThrownBox : MonoBehaviour
    {
        /// <summary>Matches Block's launched-state gravity.</summary>
        public const float LaunchGravity = 14f;

        float deliverableAt;        // no delivery before this time
        float excludeSideUntil;     // origin side excluded until this time
        CompanionSide excludeSide;
        bool hasExcludeSide;

        /// <summary>Spawn a thrown box of the given type and launch it.
        /// excludeSide is the companion it was thrown FROM (P2 throws);
        /// pass hasExcludeSide=false for P1 throws.</summary>
        public static ThrownBox Spawn(BoxType type, Vector3 origin,
                                      Vector3 velocity,
                                      bool hasExcludeSide,
                                      CompanionSide excludeSide)
        {
            GameObject go = new GameObject("BF_ThrownBox_" + type);
            go.transform.position = origin;
            Block block = go.AddComponent<Block>();
            block.boxType = type;
            block.column = -1;      // not in the grid: see class summary
            block.row = -1;
            block.isLanded = false;
            // Visual child named BoxVisual_* so Block.Start finds it and
            // spins it in flight, same as a headbutt launch.
            BoxVisualBuilder.Build(type, go.transform, 0.80f);
            BoxCollider col = go.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = Vector3.one * 0.80f;
            ThrownBox marker = go.AddComponent<ThrownBox>();
            marker.deliverableAt = Time.time + 0.25f;
            marker.hasExcludeSide = hasExcludeSide;
            marker.excludeSide = excludeSide;
            marker.excludeSideUntil = Time.time + 1.0f;
            block.Launch(velocity); // disables collider, starts flight
            return marker;
        }

        /// <summary>May the companion on this side receive this box now?</summary>
        public bool CanDeliverTo(CompanionSide side)
        {
            if (Time.time < deliverableAt) return false;
            if (hasExcludeSide && side == excludeSide
                && Time.time < excludeSideUntil) return false;
            return true;
        }

        void Update()
        {
            // Ground impact: a thrown box that reaches the floor breaks
            // there instead of sinking through it (Block's launched
            // state only cleans up below y=-2). Companion delivery is
            // checked by CompanionBase at pad height, above this line,
            // so a throw that reaches a companion is delivered first.
            if (transform.position.y <= 0.62f)
            {
                BlockFallEffects.LandingDust(
                    transform.position + Vector3.down * 0.25f);
                BlockFallEffects.HeadbuttBurst(transform.position);
                AudioManager.SfxAt(SfxId.BoxLandMedium, transform.position,
                                   0.7f, 0.9f);
                // Wasted throw: small point cut.
                GameManager.Ensure().AddScore(-2, transform.position);
                BlockFallEffects.FloatingText(
                    transform.position + Vector3.up * 0.8f,
                    "-2 wasted", new Color(1f, 0.45f, 0.35f), 0.9f);
                Destroy(gameObject);
            }
        }

        // ---------- aim preview (shared by P1 and P2 throws) ----------

        /// <summary>Ballistic velocity for an aim angle/speed pair.
        /// facing is +1 (right) or -1 (left), angleDegrees above horizon.</summary>
        public static Vector3 AimVelocity(float facing, float angleDegrees,
                                          float speed)
        {
            float rad = angleDegrees * Mathf.Deg2Rad;
            return new Vector3(facing * Mathf.Cos(rad) * speed,
                               Mathf.Sin(rad) * speed, 0f);
        }

        /// <summary>Create the dotted-arc aim preview (dots + landing
        /// marker, no line). Caller owns it: DrawTrajectory while
        /// aiming, Hide() on release/cancel.</summary>
        public static TrajectoryPreview MakeTrajectory(string name,
                                                       Color color)
        {
            GameObject go = new GameObject(name);
            TrajectoryPreview preview =
                go.AddComponent<TrajectoryPreview>();
            preview.Build(color);
            preview.Hide();
            return preview;
        }

        /// <summary>Plot the arc a box launched from origin with velocity
        /// would take: tapering dots along the flight path and a pulsing
        /// ellipse marker where it meets the floor. Same gravity as
        /// Block's launched state, so the marker is where it lands.</summary>
        public static void DrawTrajectory(TrajectoryPreview preview,
                                          Vector3 origin, Vector3 velocity)
        {
            if (preview != null) preview.Draw(origin, velocity);
        }
    }

    /// <summary>
    /// Throw aim preview: a dotted ballistic arc plus a landing marker,
    /// replacing the old solid LineRenderer. Dots taper in size/alpha
    /// along the flight and a brightness wave travels down the arc;
    /// the floor marker is a pulsing ellipse ring with a centre dot.
    /// Built once per thrower (P1 amber, P2 cyan) and reused: Draw()
    /// repositions the pooled discs, Hide() parks the whole preview.
    /// Discs are flattened cylinders facing the camera with unlit
    /// transparent materials, same recipe as WarningTelegraph — no
    /// sprites, no line, nothing to allocate while aiming.
    /// </summary>
    public class TrajectoryPreview : MonoBehaviour
    {
        const int DotCount = 18;
        const float FloorY = 0.62f;  // ThrownBox ground-impact height
        const float PreviewZ = -0.75f; // in front of boxes, behind Sorter

        Transform[] dots;
        Material[] dotMats;
        float[] dotBaseScale;
        float[] dotBaseAlpha;
        Transform ringOuter, ringInner, centreDot;
        Material ringMat;
        Color baseColor;
        bool visible;

        public void Build(Color color)
        {
            baseColor = color;
            dots = new Transform[DotCount];
            dotMats = new Material[DotCount];
            dotBaseScale = new float[DotCount];
            dotBaseAlpha = new float[DotCount];
            for (int i = 0; i < DotCount; i++)
            {
                float f = i / (float)(DotCount - 1);
                dotBaseScale[i] = Mathf.Lerp(0.21f, 0.10f, f);
                dotBaseAlpha[i] = Mathf.Lerp(0.95f, 0.40f, f) * color.a;
                Color c = color;
                c.a = dotBaseAlpha[i];
                dotMats[i] = BlockFallMaterials.MakeTransparentUnique(c);
                dots[i] = MakeDisc("Dot" + i, dotMats[i],
                                   dotBaseScale[i], dotBaseScale[i]);
            }
            // Landing marker: outer ellipse + darker inner ellipse reads
            // as a ring on the floor; centre dot marks the exact spot.
            Color ringColor = color;
            ringColor.a = 0.9f;
            ringMat = BlockFallMaterials.MakeTransparentUnique(ringColor);
            ringOuter = MakeDisc("LandingRing", ringMat, 1.15f, 0.40f);
            Material innerMat = BlockFallMaterials.MakeTransparentUnique(
                new Color(0.04f, 0.06f, 0.09f, 0.45f));
            ringInner = MakeDisc("LandingRingInner", innerMat, 0.90f, 0.29f);
            Color centreColor = color;
            centreColor.a = 0.95f;
            centreDot = MakeDisc("LandingCentre",
                BlockFallMaterials.MakeTransparentUnique(centreColor),
                0.16f, 0.16f);
        }

        // Flat disc facing the camera (-Z), WarningTelegraph recipe:
        // cylinder rotated 90deg, local scale (width, thickness, height).
        Transform MakeDisc(string discName, Material mat,
                           float width, float height)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = discName;
            go.transform.SetParent(transform, false);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(width, 0.015f, height);
            Collider col = go.GetComponent<Collider>();
            if (col != null) { col.enabled = false; Destroy(col); }
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode =
                UnityEngine.Rendering.ShadowCastingMode.Off;
            r.sortingOrder = 90; // above boxes, below the Sorter (100)
            return go.transform;
        }

        public void Draw(Vector3 origin, Vector3 velocity)
        {
            if (dots == null) return;
            visible = true;
            gameObject.SetActive(true);
            // Flight time until the box centre reaches floor height:
            // origin.y + vy*t - 0.5*g*t^2 = FloorY, positive root.
            float dy = Mathf.Max(0f, origin.y - FloorY);
            float disc = velocity.y * velocity.y
                       + 2f * ThrownBox.LaunchGravity * dy;
            float flight = (velocity.y + Mathf.Sqrt(disc))
                         / ThrownBox.LaunchGravity;
            flight = Mathf.Max(flight, 0.05f);
            for (int i = 0; i < DotCount; i++)
            {
                // Evenly spaced in time, inset from both ends so the
                // first dot clears the hands and the last clears the ring.
                float f = Mathf.Lerp(0.07f, 0.93f,
                                     i / (float)(DotCount - 1));
                float t = f * flight;
                Vector3 pos = origin + velocity * t
                    + Vector3.down
                      * (0.5f * ThrownBox.LaunchGravity * t * t);
                pos.z = PreviewZ;
                dots[i].position = pos;
            }
            Vector3 landing = new Vector3(
                origin.x + velocity.x * flight, FloorY, PreviewZ);
            ringOuter.position = landing;
            ringInner.position = landing + new Vector3(0f, 0f, -0.01f);
            centreDot.position = landing + new Vector3(0f, 0f, -0.02f);
        }

        public void Hide()
        {
            visible = false;
            gameObject.SetActive(false);
        }

        void Update()
        {
            if (!visible || dots == null) return;
            // Brightness/size wave travelling down the arc toward the
            // landing marker, so the eye follows the throw direction.
            for (int i = 0; i < DotCount; i++)
            {
                float wave = 0.5f + 0.5f
                    * Mathf.Sin(Time.time * 7f - i * 0.55f);
                float d = dotBaseScale[i] * (0.85f + 0.35f * wave);
                dots[i].localScale = new Vector3(d, 0.015f, d);
                Color c = baseColor;
                c.a = dotBaseAlpha[i] * (0.65f + 0.35f * wave);
                SetMatColor(dotMats[i], c);
            }
            // Landing ring breathing pulse.
            float pulse = 1f + 0.08f * Mathf.Sin(Time.time * 5f);
            ringOuter.localScale =
                new Vector3(1.15f * pulse, 0.015f, 0.40f * pulse);
            ringInner.localScale =
                new Vector3(0.90f * pulse, 0.015f, 0.29f * pulse);
            Color rc = baseColor;
            rc.a = 0.72f + 0.23f * Mathf.Sin(Time.time * 5f);
            SetMatColor(ringMat, rc);
        }

        static void SetMatColor(Material mat, Color c)
        {
            if (mat == null) return;
            mat.color = c;
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", c);
        }
    }
}
