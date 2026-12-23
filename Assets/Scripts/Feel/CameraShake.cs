using UnityEngine;
using BlockFall.Gameplay;

namespace BlockFall.Feel
{
    /// <summary>
    /// Trauma-based camera shake (the Squirrel Eiserloh model): events
    /// add trauma 0..1, shake amplitude is trauma^2 so small hits barely
    /// move the camera and big hits slam it, and trauma decays linearly.
    /// Offset/roll come from Perlin noise, not random jitter, so motion
    /// is smooth at any framerate. Runs on unscaled time so shake keeps
    /// moving through hit-stop and slow-mo; frozen while paused.
    ///
    /// Lives on its own BF_CameraShake object and drives Camera.main in
    /// LateUpdate (after CameraFitter). It tracks the camera's base
    /// position: if something else moves the camera (fitter resize), the
    /// new position is adopted as the base instead of fought.
    ///
    /// Tuning used by gameplay: box land heavy 0.16, headbutt 0.28,
    /// block break 0.38, hurt 0.45 (+0.1 per extra damage), stage-up
    /// 0.20, game over 0.70, player heavy landing up to 0.25.
    /// </summary>
    public class CameraShake : MonoBehaviour
    {
        public static CameraShake Instance { get; private set; }

        [Header("Shake")]
        [Tooltip("World units of offset at full trauma.")]
        public float maxOffset = 0.38f;
        [Tooltip("Degrees of roll at full trauma.")]
        public float maxRollDegrees = 2.6f;
        [Tooltip("Trauma lost per second (unscaled).")]
        public float traumaDecay = 1.7f;
        [Tooltip("Perlin sample speed. Higher = buzzier.")]
        public float noiseFrequency = 22f;
        [Tooltip("Global strength multiplier (accessibility / tuning).")]
        [Range(0f, 1.5f)] public float shakeScale = 1f;

        float trauma;
        Camera targetCamera;
        Vector3 basePosition;
        Quaternion baseRotation = Quaternion.identity;
        Vector3 lastAppliedPosition;
        bool hasBase;

        public float Trauma { get { return trauma; } }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            RestoreCamera();
        }

        public static CameraShake Ensure()
        {
            if (Instance != null) return Instance;
            CameraShake found = FindFirstObjectByType<CameraShake>();
            if (found != null) return found;
            GameObject go = new GameObject("BF_CameraShake");
            return go.AddComponent<CameraShake>();
        }

        /// <summary>Add trauma (clamped 0..1). Safe to call statically
        /// from anywhere; creates the shaker on first use.</summary>
        public static void AddTrauma(float amount)
        {
            CameraShake shake = Ensure();
            shake.trauma = Mathf.Clamp01(shake.trauma + amount);
        }

        void LateUpdate()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
                if (targetCamera == null) return;
                hasBase = false;
            }
            Transform cam = targetCamera.transform;

            if (!hasBase)
            {
                basePosition = cam.position;
                baseRotation = cam.rotation;
                lastAppliedPosition = cam.position;
                hasBase = true;
            }
            else if ((cam.position - lastAppliedPosition).sqrMagnitude > 0.0001f)
            {
                // CameraFitter (or anything else) moved the camera since
                // our last write: adopt the new pose as the base.
                basePosition = cam.position;
                baseRotation = cam.rotation;
            }

            GameManager gm = GameManager.Instance;
            bool frozen = gm != null && gm.IsPaused;
            if (!frozen)
                trauma = Mathf.Max(0f, trauma - traumaDecay * Time.unscaledDeltaTime);

            float shake = trauma * trauma * shakeScale;
            if (shake <= 0.0001f)
            {
                cam.position = basePosition;
                cam.rotation = baseRotation;
                lastAppliedPosition = basePosition;
                return;
            }

            float t = Time.unscaledTime * noiseFrequency;
            float offsetX = Noise(t, 0f) * maxOffset * shake;
            float offsetY = Noise(t, 100f) * maxOffset * 0.8f * shake;
            float roll = Noise(t, 200f) * maxRollDegrees * shake;
            cam.position = basePosition + new Vector3(offsetX, offsetY, 0f);
            cam.rotation = baseRotation * Quaternion.Euler(0f, 0f, roll);
            lastAppliedPosition = cam.position;
        }

        static float Noise(float t, float seed)
        {
            return Mathf.PerlinNoise(t, seed) * 2f - 1f; // -1..1
        }

        void RestoreCamera()
        {
            if (targetCamera != null && hasBase)
            {
                targetCamera.transform.position = basePosition;
                targetCamera.transform.rotation = baseRotation;
            }
            trauma = 0f;
        }
    }
}
