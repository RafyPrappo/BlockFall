using System;
using BlockFall.Character;
using BlockFall.Gameplay;
using UnityEngine;

namespace BlockFall.Effects
{

    /// <summary>
    /// Code-built effects for BlockFall — no prefabs or particle assets needed.
    /// Call from gameplay code, e.g. BlockFallEffects.HeadbuttBurst(block.transform.position);
    /// Every effect cleans itself up.
    /// </summary>
    public static class BlockFallEffects
    {
        // ---------- particle bursts ----------

        /// <summary>Yellow/white star burst + ring flash when the hat connects.</summary>
        public static void HeadbuttBurst(Vector3 pos)
        {
            Burst(pos, new Color(1f, 0.85f, 0.25f), count: 22, speed: 4.5f,
                  size: 0.14f, lifetime: 0.45f, gravity: 0.35f, spread: 1f);
            Burst(pos, Color.white, count: 10, speed: 2.5f,
                  size: 0.10f, lifetime: 0.30f, gravity: 0f, spread: 1f);
        }

        /// <summary>Green/gold sparkles rising when a useful box is caught.</summary>
        public static void PickupSparkle(Vector3 pos)
        {
            Burst(pos, new Color(0.45f, 1f, 0.55f), count: 16, speed: 1.6f,
                  size: 0.10f, lifetime: 0.7f, gravity: -0.25f, spread: 0.7f);
            Burst(pos, new Color(1f, 0.9f, 0.4f), count: 8, speed: 1.2f,
                  size: 0.08f, lifetime: 0.6f, gravity: -0.2f, spread: 0.7f);
        }

        /// <summary>Soft tan dust puff when a block lands.</summary>
        public static void LandingDust(Vector3 pos)
        {
            Burst(pos, new Color(0.80f, 0.72f, 0.60f, 0.8f), count: 14, speed: 1.8f,
                  size: 0.22f, lifetime: 0.55f, gravity: -0.05f, spread: 1f, flat: true);
        }

        /// <summary>Confetti sparkle at a companion when a box is delivered.</summary>
        public static void DeliverSparkle(Vector3 pos)
        {
            Burst(pos, new Color(0.4f, 0.85f, 1f), count: 18, speed: 2.6f,
                  size: 0.11f, lifetime: 0.7f, gravity: 0.15f, spread: 0.9f);
            Burst(pos, new Color(1f, 0.6f, 0.25f), count: 12, speed: 2.0f,
                  size: 0.10f, lifetime: 0.65f, gravity: 0.15f, spread: 0.9f);
        }

        /// <summary>Red/orange burst when the player takes damage.</summary>
        public static void HurtBurst(Vector3 pos)
        {
            Burst(pos, new Color(1f, 0.35f, 0.25f), count: 16, speed: 3.2f,
                  size: 0.13f, lifetime: 0.4f, gravity: 0.3f, spread: 1f);
        }

        static void Burst(Vector3 pos, Color color, int count, float speed, float size,
                          float lifetime, float gravity, float spread, bool flat = false)
        {
            GameObject go = new GameObject("FX_Burst");
            go.SetActive(false); // configure before it can auto-play
            go.transform.position = pos;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.duration = 0.25f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.7f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.5f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size * 1.3f);
            main.startColor = color;
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = count * 2;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.08f * spread;
            if (flat) go.transform.localScale = new Vector3(1.6f, 0.35f, 1f);

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.2f));

            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.material = ParticleMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            go.SetActive(true);
            ps.Play();
            UnityEngine.Object.Destroy(go, lifetime + 0.6f);
        }

        static Material cachedParticleMaterial;
        static Material ParticleMaterial()
        {
            if (cachedParticleMaterial != null) return cachedParticleMaterial;
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            cachedParticleMaterial = new Material(shader);
            cachedParticleMaterial.color = Color.white;
            if (cachedParticleMaterial.HasProperty("_BaseColor"))
                cachedParticleMaterial.SetColor("_BaseColor", Color.white);
            return cachedParticleMaterial;
        }

        // ---------- floating text popup ----------

        /// <summary>
        /// Floating score text, e.g. FloatingText(pos, "+10", Color.green).
        /// Uses TextMesh (built-in) so no TextMeshPro setup is required.
        /// </summary>
        // Floating text is pooled (ObjectPool): popups are frequent and
        // short-lived, so reuse beats Instantiate/Destroy churn. Particle
        // bursts still allocate per call (per-call module config); box
        // pooling is deferred — see ObjectPool's header for why.
        static ObjectPool<FloatingTextBehaviour> floatingTextPool;

        static ObjectPool<FloatingTextBehaviour> FloatingTextPool
        {
            get
            {
                if (floatingTextPool == null)
                    floatingTextPool =
                        new ObjectPool<FloatingTextBehaviour>(CreateFloatingText);
                return floatingTextPool;
            }
        }

        static FloatingTextBehaviour CreateFloatingText()
        {
            GameObject go = new GameObject("FX_FloatingText");
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.fontSize = 64;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            if (font != null)
            {
                tm.font = font;
                MeshRenderer mr = go.GetComponent<MeshRenderer>();
                if (mr != null) mr.sharedMaterial = font.material;
            }
            return go.AddComponent<FloatingTextBehaviour>();
        }

        public static void FloatingText(Vector3 pos, string text, Color color, float scale = 1f)
        {
            FloatingTextBehaviour behaviour = FloatingTextPool.Get();
            behaviour.transform.position = pos + new Vector3(0f, 0.3f, -0.5f);
            behaviour.transform.localScale = Vector3.one;
            TextMesh tm = behaviour.GetComponent<TextMesh>();
            if (tm != null)
            {
                tm.text = text;
                tm.characterSize = 0.06f * scale;
                tm.color = color;
            }
            behaviour.Restart(color,
                () => FloatingTextPool.Release(behaviour));
        }

        // ---------- warning telegraph ----------

        /// <summary>
        /// Creates a warning disc at the landing spot. Call SetProgress(0..1)
        /// as the block falls: the disc grows and turns red. Destroy when landed.
        /// </summary>
        public static WarningTelegraph CreateWarningShadow(Vector3 landingPos)
        {
            GameObject go = new GameObject("FX_WarningShadow");
            go.transform.position = landingPos;
            WarningTelegraph wt = go.AddComponent<WarningTelegraph>();
            wt.Build();
            return wt;
        }
    }

    /// <summary>Rise-and-fade behaviour for floating text popups.</summary>
    public class FloatingTextBehaviour : MonoBehaviour
    {
        float age;
        const float Lifetime = 0.9f;
        TextMesh tm;
        Color startColor;
        Action onExpired;

        void Awake()
        {
            tm = GetComponent<TextMesh>();
            if (tm != null) startColor = tm.color;
        }

        /// <summary>Reset for (re)use from the pool. onExpired returns
        /// this instance to the pool; without it, expiry destroys.</summary>
        public void Restart(Color color, Action expired)
        {
            age = 0f;
            startColor = color;
            onExpired = expired;
            if (tm == null) tm = GetComponent<TextMesh>();
            if (tm != null) tm.color = color;
        }

        void Update()
        {
            age += Time.deltaTime;
            float t = age / Lifetime;
            if (t >= 1f)
            {
                if (onExpired != null)
                {
                    Action expired = onExpired;
                    onExpired = null;
                    expired();
                }
                else Destroy(gameObject);
                return;
            }
            // Pop in, drift up, fade out.
            float pop = t < 0.18f ? Mathf.Lerp(0.6f, 1.15f, t / 0.18f)
                                   : Mathf.Lerp(1.15f, 1f, (t - 0.18f) / 0.2f);
            transform.localScale = Vector3.one * pop;
            transform.position += Vector3.up * (1.1f * Time.deltaTime);
            if (tm != null)
            {
                Color c = startColor;
                c.a = 1f - Mathf.Clamp01((t - 0.55f) / 0.45f);
                tm.color = c;
            }
        }
    }

    /// <summary>
    /// Landing telegraph: a flat disc facing the camera at the landing cell,
    /// plus a shrinking ring. Yellow when the block is high, red when imminent.
    /// </summary>
    public class WarningTelegraph : MonoBehaviour
    {
        Transform disc;
        Transform ring;
        Material discMat;
        Material ringMat;
        float pulse;

        public void Build()
        {
            discMat = BlockFallMaterials.MakeTransparentUnique(new Color(1f, 0.85f, 0.2f, 0.35f));
            ringMat = BlockFallMaterials.MakeTransparentUnique(new Color(1f, 0.85f, 0.2f, 0.9f));

            disc = MakeDisc("Disc", discMat, 0.50f, 0.02f);
            ring = MakeDisc("Ring", ringMat, 0.60f, 0.0f);
            SetProgress(0f);
        }

        Transform MakeDisc(string name, Material mat, float diameter, float zOffset)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(transform, false);
            // Rotate so the flat face looks at the camera (-Z).
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localPosition = new Vector3(0f, 0f, zOffset);
            go.transform.localScale = new Vector3(diameter, 0.015f, diameter);
            Collider col = go.GetComponent<Collider>();
            if (col != null) { col.enabled = false; Destroy(col); }
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        /// <summary>0 = block just spawned, 1 = about to land.</summary>
        public void SetProgress(float progress)
        {
            float p = Mathf.Clamp01(progress);
            pulse = p;
            Color warn = Color.Lerp(new Color(1f, 0.85f, 0.2f), new Color(1f, 0.2f, 0.15f), p);
            Color dc = warn; dc.a = Mathf.Lerp(0.18f, 0.45f, p);
            Color rc = warn; rc.a = Mathf.Lerp(0.55f, 1f, p);
            if (discMat != null) { discMat.color = dc; if (discMat.HasProperty("_BaseColor")) discMat.SetColor("_BaseColor", dc); }
            if (ringMat != null) { ringMat.color = rc; if (ringMat.HasProperty("_BaseColor")) ringMat.SetColor("_BaseColor", rc); }
            if (disc != null)
            {
                float d = Mathf.Lerp(0.24f, 0.50f, p);
                disc.localScale = new Vector3(d, 0.015f, d);
            }
            if (ring != null)
            {
                float d = Mathf.Lerp(0.88f, 0.60f, p); // ring closes in on the disc
                ring.localScale = new Vector3(d, 0.015f, d);
            }
        }

        void Update()
        {
            // Urgent pulse as impact approaches.
            if (pulse > 0.75f && ring != null)
            {
                float s = 1f + Mathf.Sin(Time.time * 22f) * 0.05f;
                Vector3 ls = ring.localScale;
                ring.localScale = new Vector3(ls.x, ls.y, ls.x * s);
            }
        }
    }
}
