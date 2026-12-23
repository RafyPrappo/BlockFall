using BlockFall.Audio;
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
            BoxVisualBuilder.Build(type, go.transform, 1.0f);
            BoxCollider col = go.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = Vector3.one * 1.0f;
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

        /// <summary>Create (or reuse) a dotted-look trajectory line.
        /// Caller owns the LineRenderer and toggles it while aiming.</summary>
        public static LineRenderer MakeTrajectoryLine(string name, Color color)
        {
            GameObject go = new GameObject(name);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 18;
            line.startWidth = 0.07f;
            line.endWidth = 0.03f;
            line.numCapVertices = 2;
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                Material mat = new Material(shader);
                mat.color = color;
                if (mat.HasProperty("_BaseColor"))
                    mat.SetColor("_BaseColor", color);
                line.material = mat;
            }
            line.startColor = color;
            line.endColor = new Color(color.r, color.g, color.b, 0.15f);
            line.enabled = false;
            return line;
        }

        /// <summary>Plot the arc a box launched from origin with velocity
        /// would take, stopping at floor level. Same gravity as Block.</summary>
        public static void DrawTrajectory(LineRenderer line, Vector3 origin,
                                          Vector3 velocity)
        {
            if (line == null) return;
            int count = line.positionCount;
            for (int i = 0; i < count; i++)
            {
                float t = i * 0.09f;
                Vector3 p = origin + velocity * t
                          + Vector3.down * (0.5f * LaunchGravity * t * t);
                if (p.y < 0.62f) p.y = 0.62f;
                line.SetPosition(i, p);
            }
            line.enabled = true;
        }
    }
}
