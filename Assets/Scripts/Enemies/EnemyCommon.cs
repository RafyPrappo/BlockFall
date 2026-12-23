using System.Collections.Generic;
using BlockFall.Audio;
using BlockFall.Character;
using BlockFall.Effects;
using BlockFall.Gameplay;
using UnityEngine;

namespace BlockFall.Enemies
{
    /// <summary>Contract every enemy machine fulfils for the director:
    /// report completion and leave on request (gracefully or instantly).</summary>
    public interface IEnemyMachine
    {
        bool IsFinished { get; }
        void Dismiss(bool instant);
    }

    /// <summary>
    /// Shared plumbing for the Optimizer's machines (sweeper, magnet crane,
    /// forklift, rogue drones, boss). Everything here finds its targets at
    /// runtime so no scene wiring is needed: enemies only ever read public
    /// state from GameManager / GridManager / the player components.
    ///
    /// Playfield facts (single source = GridManager): drop zone is
    /// 11 columns x 0.95 = 10.45 units (centres -4.75..+4.75), ground
    /// top y = 0.15, delivery pads at x = +/-6.6, player clamped to
    /// +/-7.825, boxes spawn at y = 8.2 in the 18.0 x 10.125 camera
    /// rect (half-width 9.0, view y -0.25..9.87).
    /// </summary>
    public static class EnemyContext
    {
        public const float GroundY = 0.15f;
        public const float PadX = 7.30f;
        public const float FieldHalfWidth = 7.825f; // player clamp
        public const float DropZoneHalfWidth = 5.225f;
        public const float CeilingY = 8.55f;        // enemy rail height

        static Transform player;
        static PlayerController controller;
        static PlayerHealth health;
        static PlayerInteractor interactor;
        static Rigidbody playerBody;

        public static Transform Player
        {
            get
            {
                if (player == null)
                {
                    GameObject go = GameObject.FindGameObjectWithTag("Player");
                    if (go != null)
                    {
                        player = go.transform;
                        controller = go.GetComponent<PlayerController>();
                        health = go.GetComponent<PlayerHealth>();
                        interactor = go.GetComponent<PlayerInteractor>();
                        playerBody = go.GetComponent<Rigidbody>();
                    }
                }
                return player;
            }
        }

        public static PlayerController Controller
        { get { Transform p = Player; return p != null ? controller : null; } }

        public static PlayerHealth Health
        { get { Transform p = Player; return p != null ? health : null; } }

        public static PlayerInteractor Interactor
        { get { Transform p = Player; return p != null ? interactor : null; } }

        public static Rigidbody PlayerBody
        { get { Transform p = Player; return p != null ? playerBody : null; } }

        public static Vector3 PlayerPos
        {
            get
            {
                Transform p = Player;
                return p != null ? p.position : Vector3.zero;
            }
        }

        /// <summary>True while a run is live. A missing GameManager counts
        /// as running (the spawner auto-creates one in its Start, a frame
        /// after the director bootstraps); pause/game-over freeze enemies
        /// on top of the timeScale those states already apply.</summary>
        public static bool GameRunning
        {
            get
            {
                GameManager gm = GameManager.Instance;
                return gm == null || (!gm.IsPaused && !gm.IsGameOver);
            }
        }

        public static int Stage
        {
            get
            {
                GameManager gm = GameManager.Instance;
                return gm != null ? gm.Stage : 1;
            }
        }

        public static float Elapsed
        {
            get
            {
                GameManager gm = GameManager.Instance;
                return gm != null ? gm.Elapsed : 0f;
            }
        }

        /// <summary>0..1 difficulty ramp from GameManager, scaled by the
        /// director's multiplier (other systems may tune that flag).</summary>
        public static float Difficulty01
        {
            get
            {
                GameManager gm = GameManager.Instance;
                float d = gm != null ? gm.Difficulty01 : 0f;
                return Mathf.Clamp01(d * EnemyDirector.DifficultyMultiplier);
            }
        }

        /// <summary>Damage the player if they are roughly at floor level
        /// near x. Returns true when the hit landed. Height gate is the
        /// counterplay: a jump (apex ~2.9) clears every floor machine.</summary>
        public static bool TryHitPlayer(float x, float halfWidth,
                                        float maxPlayerY, int damage,
                                        float knockbackX, float hopY = 3.2f)
        {
            Transform p = Player;
            if (p == null || !GameRunning) return false;
            Vector3 pos = p.position;
            if (Mathf.Abs(pos.x - x) > halfWidth) return false;
            if (pos.y > maxPlayerY) return false;
            if (health != null && damage > 0) health.TakeDamage(damage);
            float dir = knockbackX != 0f ? Mathf.Sign(knockbackX)
                        : (pos.x >= x ? 1f : -1f);
            EnemyKnockback.Apply(p.gameObject,
                                 dir * Mathf.Abs(knockbackX), hopY);
            return true;
        }
    }

    /// <summary>
    /// Horizontal shove that survives PlayerController: the controller
    /// overwrites Rigidbody.linearVelocity.x from input every physics
    /// step, so a plain velocity knockback would vanish next step. This
    /// component instead offsets the body position with a decaying
    /// velocity each FixedUpdate (the controller only clamps x to
    /// +/-7.825 and zeroes z, so the offset persists). The hop still goes
    /// through linearVelocity.y, which the controller preserves.
    /// Attached to the player on first use; no scene setup.
    /// </summary>
    public class EnemyKnockback : MonoBehaviour
    {
        float velocityX;
        Rigidbody body;

        public static void Apply(GameObject player, float vx, float hopY)
        {
            if (player == null) return;
            EnemyKnockback kb = player.GetComponent<EnemyKnockback>();
            if (kb == null) kb = player.AddComponent<EnemyKnockback>();
            kb.velocityX = vx;
            kb.enabled = true;
            Rigidbody rb = player.GetComponent<Rigidbody>();
            if (rb != null && hopY > 0f)
            {
                Vector3 v = rb.linearVelocity;
                v.y = Mathf.Max(v.y, hopY);
                rb.linearVelocity = v;
            }
        }

        void Awake() { body = GetComponent<Rigidbody>(); }

        void FixedUpdate()
        {
            if (body == null) body = GetComponent<Rigidbody>();
            if (body == null || Mathf.Abs(velocityX) < 0.05f)
            {
                velocityX = 0f;
                enabled = false;
                return;
            }
            Vector3 pos = body.position;
            pos.x = Mathf.Clamp(pos.x + velocityX * Time.fixedDeltaTime,
                                -EnemyContext.FieldHalfWidth,
                                EnemyContext.FieldHalfWidth);
            body.position = pos;
            // Fast initial shove, quick settle (~0.35s of travel).
            velocityX *= Mathf.Exp(-7f * Time.fixedDeltaTime);
        }
    }

    /// <summary>
    /// Finds headbutt-launched boxes for enemy/boss hit checks. Block
    /// keeps its state private, but a launched box is unambiguous from
    /// outside: Launch() removes it from the grid and disables its
    /// collider, while falling/sliding/landed boxes keep theirs enabled.
    /// So: not landed + collider disabled = launched. The scene scan is
    /// cached and refreshed a few times a second; callers test distance
    /// every frame against the cached list.
    /// </summary>
    public static class LaunchedBoxTracker
    {
        static Block[] cached = new Block[0];
        static float nextRefresh;

        static void RefreshIfStale()
        {
            if (Time.time < nextRefresh) return;
            nextRefresh = Time.time + 0.2f;
            cached = Object.FindObjectsByType<Block>();
        }

        public static bool IsLaunched(Block block)
        {
            if (block == null || block.isLanded || block.IsHeld) return false;
            Collider col = block.GetComponent<Collider>();
            return col != null && !col.enabled;
        }

        /// <summary>If a launched box is within radius (XY plane) of
        /// centre, consume it (destroy; it is already out of the grid)
        /// and report its type. One box hits one machine.</summary>
        public static bool TryConsumeHit(Vector3 centre, float radius,
                                         out BlockFall.Boxes.BoxType type)
        {
            type = BlockFall.Boxes.BoxType.Medium;
            RefreshIfStale();
            float r2 = radius * radius;
            for (int i = 0; i < cached.Length; i++)
            {
                Block block = cached[i];
                if (!IsLaunched(block)) continue;
                Vector3 d = block.transform.position - centre;
                d.z = 0f;
                if (d.sqrMagnitude > r2) continue;
                type = block.boxType;
                cached[i] = null;
                Object.Destroy(block.gameObject);
                return true;
            }
            return false;
        }
    }

    /// <summary>Guarded one-shots: reuse the existing procedural SfxId
    /// set at shifted pitches (no new clips), and never auto-create the
    /// AudioManager from an enemy — if audio was never set up, stay
    /// silent instead of spawning singletons in odd scenes.</summary>
    public static class EnemyAudio
    {
        public static void Play(SfxId id, Vector3 pos,
                                float volume = 0.8f, float pitch = 1f)
        {
            if (AudioManager.Instance == null) return;
            AudioManager.SfxAt(id, pos, volume, pitch);
        }

        /// <summary>Two-tone machine horn / alarm blip.</summary>
        public static void Horn(Vector3 pos, float pitch = 0.55f)
        {
            Play(SfxId.WarningTick, pos, 0.9f, pitch);
            Play(SfxId.HeadbuttBonk, pos, 0.35f, pitch * 0.8f);
        }
    }

    /// <summary>
    /// Flat translucent telegraph shapes (charge lanes, lock beams).
    /// Built from one stretched cube with a unique transparent material
    /// so alpha/colour can pulse per instance; colliders stripped.
    /// Caller owns the GameObject and destroys it when done.
    /// </summary>
    public class EnemyTelegraph : MonoBehaviour
    {
        Material mat;
        Color baseColor;
        float pulseSpeed = 6f;

        public static EnemyTelegraph Band(Vector3 centre, Vector3 size,
                                          Color color)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "BF_EnemyTelegraph";
            go.transform.position = centre;
            go.transform.localScale = size;
            Collider col = go.GetComponent<Collider>();
            if (col != null) { col.enabled = false; Destroy(col); }
            EnemyTelegraph t = go.AddComponent<EnemyTelegraph>();
            t.baseColor = color;
            t.mat = BlockFallMaterials.MakeTransparentUnique(color);
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = t.mat;
            r.shadowCastingMode =
                UnityEngine.Rendering.ShadowCastingMode.Off;
            return t;
        }

        /// <summary>Floor lane from x0 to x1 at ground level.</summary>
        public static EnemyTelegraph FloorLane(float x0, float x1,
                                               Color color, float height = 0.06f)
        {
            float mid = (x0 + x1) * 0.5f;
            return Band(new Vector3(mid, EnemyContext.GroundY + height * 0.5f, -0.15f),
                        new Vector3(Mathf.Abs(x1 - x0), height, 1.1f), color);
        }

        /// <summary>Vertical lock beam from yTop down to the floor.</summary>
        public static EnemyTelegraph ColumnBeam(float x, float yTop, Color color)
        {
            float height = Mathf.Max(0.1f, yTop - EnemyContext.GroundY);
            return Band(new Vector3(x, EnemyContext.GroundY + height * 0.5f, 0.25f),
                        new Vector3(0.95f, height, 0.08f), color);
        }

        public void SetUrgency(float urgency01)
        {
            // Colour slides amber -> red and pulses faster as the
            // telegraphed attack approaches, matching WarningTelegraph.
            float u = Mathf.Clamp01(urgency01);
            Color c = Color.Lerp(new Color(1f, 0.72f, 0.15f),
                                 new Color(1f, 0.18f, 0.12f), u);
            c.a = Mathf.Lerp(0.20f, 0.45f, u);
            baseColor = c;
            pulseSpeed = Mathf.Lerp(5f, 16f, u);
        }

        public void SetColor(Color color) { baseColor = color; }

        void Update()
        {
            if (mat == null) return;
            Color c = baseColor;
            c.a *= 0.75f + 0.25f * Mathf.Sin(Time.time * pulseSpeed);
            mat.color = c;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
        }

        void OnDestroy()
        {
            if (mat != null) Destroy(mat);
        }
    }

    /// <summary>
    /// Hit-flash via MaterialPropertyBlock so shared cached materials
    /// are never mutated. Register the renderers to flash; Flash()
    /// tints them toward a colour and eases back, then clears the
    /// block so the original shared material shows through again.
    /// </summary>
    public class EnemyFlash : MonoBehaviour
    {
        readonly List<Renderer> renderers = new List<Renderer>();
        readonly List<Color> baseColors = new List<Color>();
        MaterialPropertyBlock block;
        MaterialPropertyBlock empty;
        float flashT = 1f;
        float flashDuration = 0.15f;
        Color flashColor = Color.white;

        public void Register(Renderer[] rends)
        {
            renderers.Clear();
            baseColors.Clear();
            if (rends == null) return;
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null) continue;
                renderers.Add(rends[i]);
                Material m = rends[i].sharedMaterial;
                baseColors.Add(m != null ? m.color : Color.white);
            }
            if (block == null) block = new MaterialPropertyBlock();
            if (empty == null) empty = new MaterialPropertyBlock();
        }

        public void Flash(Color color, float duration = 0.16f)
        {
            flashColor = color;
            flashDuration = Mathf.Max(0.03f, duration);
            flashT = 0f;
        }

        void Update()
        {
            if (flashT >= 1f || renderers.Count == 0) return;
            flashT = Mathf.Min(1f, flashT + Time.deltaTime / flashDuration);
            float k = 1f - flashT;
            for (int i = 0; i < renderers.Count; i++)
            {
                if (renderers[i] == null) continue;
                if (flashT >= 1f)
                {
                    renderers[i].SetPropertyBlock(empty);
                    continue;
                }
                Color c = Color.Lerp(baseColors[i], flashColor, k);
                block.Clear();
                block.SetColor("_BaseColor", c);
                block.SetColor("_Color", c);
                renderers[i].SetPropertyBlock(block);
            }
        }
    }

    /// <summary>Small shared animation helpers (eye tracking, beacon
    /// blink) so every machine moves in the same family style.</summary>
    public static class EnemyAnim
    {
        /// <summary>Slide a pupil toward a world target, clamped to a
        /// small offset from its rest position (the big-eye look).</summary>
        public static void TrackPupil(Transform pupil, Vector3 restLocal,
                                      Vector3 ownerWorld, Vector3 targetWorld,
                                      float maxOffset, float dt)
        {
            if (pupil == null) return;
            Vector3 d = targetWorld - ownerWorld;
            Vector3 want = restLocal + new Vector3(
                Mathf.Clamp(d.x * 0.03f, -maxOffset, maxOffset),
                Mathf.Clamp(d.y * 0.03f, -maxOffset * 0.7f, maxOffset * 0.7f),
                0f);
            pupil.localPosition = Vector3.Lerp(pupil.localPosition, want,
                                               Mathf.Clamp01(dt * 9f));
        }

        /// <summary>Blink a beacon renderer amber/red via property block.
        /// rate = blinks per second; urgency shifts the colour to red.</summary>
        public static void BlinkBeacon(Renderer beacon, float rate,
                                       float urgency01, MaterialPropertyBlock mpb)
        {
            if (beacon == null || mpb == null) return;
            float on = Mathf.Sin(Time.time * rate * Mathf.PI * 2f) > 0f
                ? 1.6f : 0.25f;
            Color c = Color.Lerp(new Color(1f, 0.62f, 0.10f),
                                 new Color(1f, 0.16f, 0.10f),
                                 Mathf.Clamp01(urgency01)) * on;
            c.a = 1f;
            mpb.Clear();
            mpb.SetColor("_BaseColor", c);
            mpb.SetColor("_Color", c);
            beacon.SetPropertyBlock(mpb);
        }

        /// <summary>Floating label shorthand in the house style.</summary>
        public static void Label(Vector3 pos, string text, Color color,
                                 float scale = 0.9f)
        {
            BlockFallEffects.FloatingText(pos, text, color, scale);
        }
    }
}
