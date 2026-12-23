using UnityEngine;
using BlockFall.Gameplay;
using BlockFall.UI;

namespace BlockFall.Audio
{
    /// <summary>Logical mixing buses. See AudioManager for why these are
    /// grouped source volumes rather than AudioMixer groups.</summary>
    public enum AudioBus { Music, Sfx, Ui, Ambience }

    /// <summary>
    /// Owns all playback: a pooled set of one-shot sources, two synced
    /// music layers (base + intensity, crossfaded by difficulty/combo),
    /// warehouse ambience and the Optimizer drone hum.
    ///
    /// Buses: Unity has no public runtime API to create an AudioMixer or
    /// its groups (that is editor-only asset authoring), and this project
    /// builds everything in code, so buses are grouped volume control:
    /// every source belongs to a bus and its final volume is
    /// clipGain * busVolume, where busVolume comes from BlockFallSettings
    /// (Music slider -> Music + Ambience, SFX slider -> Sfx + Ui; there is
    /// no separate UI/ambience slider in the settings UI). If a mixer
    /// asset is ever authored in the editor, route each pool source to
    /// the matching group and keep these gains as trims.
    ///
    /// Singleton, DontDestroyOnLoad: music survives menu -> game -> retry
    /// without restarting. Editor setup drops BF_AudioManager in both
    /// scenes; the duplicate destroys itself. Ensure() auto-creates it so
    /// audio works even if setup was never run.
    ///
    /// Focus loss mutes everything (AudioListener.pause) and restores on
    /// regain. Pause/game-over duck the music intensity layer.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        [Header("Pool")]
        public int sfxPoolSize = 16;
        public int uiPoolSize = 4;

        [Header("Bus trims (multiplied by settings sliders)")]
        [Range(0f, 1f)] public float musicTrim = 0.85f;
        [Range(0f, 1f)] public float sfxTrim = 1f;
        [Range(0f, 1f)] public float uiTrim = 0.9f;
        [Range(0f, 1f)] public float ambienceTrim = 0.55f;
        [Range(0f, 1f)] public float droneTrim = 0.35f;

        [Header("Adaptive music")]
        [Tooltip("Intensity in the menu / before a run starts.")]
        [Range(0f, 1f)] public float menuIntensity = 0.12f;
        [Tooltip("Intensity floor once a run is going (before difficulty).")]
        [Range(0f, 1f)] public float runIntensityFloor = 0.30f;
        public float intensityLerpSpeed = 0.8f; // per second, unscaled

        AudioSource[] sfxPool;
        AudioSource[] uiPool;
        int sfxCursor, uiCursor;
        AudioSource musicBase, musicIntensity, ambience, drone;

        float intensity;          // current 0..1 crossfade
        float duckUntil;          // unscaled time; music ducked while < now
        float duckAmount = 1f;
        float lastUiClickTime = -10f;
        bool loopsStarted;
        bool focusMuted;

        // ---------- lifecycle ----------

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            BuildSources();
            ApplySettings();
        }

        void Start() { StartLoops(); }

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                if (focusMuted) AudioListener.pause = false;
            }
        }

        void OnApplicationFocus(bool hasFocus)
        {
            // Mute on focus loss so a backgrounded game is silent; the
            // pause panel is GameManager's job, this is only audio.
            focusMuted = !hasFocus;
            AudioListener.pause = focusMuted;
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) { focusMuted = true; AudioListener.pause = true; }
        }

        public static AudioManager Ensure()
        {
            if (Instance != null) return Instance;
            AudioManager found = FindFirstObjectByType<AudioManager>();
            if (found != null) return found;
            GameObject go = new GameObject("BF_AudioManager");
            return go.AddComponent<AudioManager>();
        }

        void BuildSources()
        {
            sfxPool = BuildPool("Sfx", sfxPoolSize);
            uiPool = BuildPool("Ui", uiPoolSize);
            musicBase = MakeSource("MusicBase", true);
            musicIntensity = MakeSource("MusicIntensity", true);
            ambience = MakeSource("Ambience", true);
            drone = MakeSource("Drone", true);
        }

        AudioSource[] BuildPool(string label, int size)
        {
            AudioSource[] pool = new AudioSource[size];
            for (int i = 0; i < size; i++)
                pool[i] = MakeSource(label + "_" + i, false);
            return pool;
        }

        AudioSource MakeSource(string label, bool loop)
        {
            GameObject go = new GameObject("BF_Audio_" + label);
            go.transform.SetParent(transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f; // 2D game: pan is faked per one-shot
            src.dopplerLevel = 0f;
            return src;
        }

        void StartLoops()
        {
            if (loopsStarted) return;
            loopsStarted = true;
            musicBase.clip = ProceduralSfx.MusicBaseLoop;
            musicIntensity.clip = ProceduralSfx.MusicIntensityLoop;
            ambience.clip = ProceduralSfx.AmbienceLoop;
            drone.clip = ProceduralSfx.DroneLoop;
            // Both music layers start on the same DSP sample and share a
            // length, so they stay sample-locked for the whole session.
            double at = AudioSettings.dspTime + 0.10;
            musicBase.PlayScheduled(at);
            musicIntensity.PlayScheduled(at);
            ambience.PlayScheduled(at);
            drone.PlayScheduled(at);
            UpdateLoopVolumes(1f); // snap, no fade-in from zero gain state
        }

        // ---------- settings / buses ----------

        /// <summary>Re-read BlockFallSettings sliders. Called by
        /// BlockFallSettings.ApplyAudio whenever a slider moves; loop
        /// volumes are also refreshed every frame, so changes are audible
        /// immediately even mid-drag.</summary>
        public void ApplySettings()
        {
            // Listener stays at 1: buses do the work now (the old code
            // drove AudioListener.volume from the SFX slider).
            AudioListener.volume = 1f;
            UpdateLoopVolumes(1f);
        }

        public float BusVolume(AudioBus bus)
        {
            switch (bus)
            {
                case AudioBus.Music: return BlockFallSettings.MusicVolume * musicTrim;
                case AudioBus.Sfx: return BlockFallSettings.SfxVolume * sfxTrim;
                case AudioBus.Ui: return BlockFallSettings.SfxVolume * uiTrim;
                case AudioBus.Ambience: return BlockFallSettings.MusicVolume * ambienceTrim;
                default: return 1f;
            }
        }

        void Update()
        {
            float target = TargetIntensity();
            intensity = Mathf.MoveTowards(intensity, target,
                                          intensityLerpSpeed * Time.unscaledDeltaTime);
            UpdateLoopVolumes(Time.unscaledDeltaTime);
        }

        float TargetIntensity()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null) return menuIntensity;            // menu scene
            if (gm.IsGameOver) return 0f;
            if (gm.IsPaused) return menuIntensity;
            float t = runIntensityFloor
                    + (1f - runIntensityFloor) * gm.Difficulty01;
            BlockFall.Feel.ComboTracker combo = BlockFall.Feel.ComboTracker.Instance;
            if (combo != null && combo.Multiplier > 1)
                t += 0.06f * (combo.Multiplier - 1);          // combo pushes the arp up
            return Mathf.Clamp01(t);
        }

        void UpdateLoopVolumes(float dt)
        {
            if (musicBase == null) return;
            float duck = Time.unscaledTime < duckUntil ? duckAmount : 1f;
            float music = BusVolume(AudioBus.Music) * duck;
            // Equal-power-ish crossfade: base never fully disappears.
            musicBase.volume = music * Mathf.Lerp(1f, 0.72f, intensity);
            musicIntensity.volume = music * intensity;

            GameManager gm = GameManager.Instance;
            float inGame = gm != null && !gm.IsGameOver ? 1f : 0.45f;
            ambience.volume = BusVolume(AudioBus.Ambience) * inGame;
            float droneLevel = gm == null ? 0.35f
                : gm.IsGameOver ? 0.8f                       // Optimizer gloats
                : 0.30f + 0.70f * gm.Difficulty01;
            drone.volume = BlockFallSettings.MusicVolume * droneTrim * droneLevel;
        }

        /// <summary>Briefly pull the music down (hurt, game over).</summary>
        public void DuckMusic(float seconds, float amount = 0.35f)
        {
            duckUntil = Time.unscaledTime + seconds;
            duckAmount = Mathf.Clamp01(amount);
        }

        // ---------- one-shots ----------

        /// <summary>
        /// Play a one-shot on the SFX bus with small random pitch/volume
        /// variation so repeats don't sound stamped. variation 0 = exact
        /// (fanfares, UI). pan -1..1.
        /// </summary>
        public void Play(SfxId id, float volumeScale = 1f, float pitch = 1f,
                         float variation = 0.06f, float pan = 0f)
        {
            PlayOn(sfxPool, ref sfxCursor, id, AudioBus.Sfx,
                   volumeScale, pitch, variation, pan);
        }

        /// <summary>Play panned by world x (playfield is ~16 wide).</summary>
        public void PlayAt(SfxId id, Vector3 worldPos, float volumeScale = 1f,
                           float pitch = 1f, float variation = 0.06f)
        {
            float pan = Mathf.Clamp(worldPos.x / 9f, -0.65f, 0.65f);
            Play(id, volumeScale, pitch, variation, pan);
        }

        /// <summary>UI click on its own pool so gameplay can't steal it.
        /// Throttled: buttons + pause toggle can both ask in one frame.</summary>
        public void PlayUiClick()
        {
            if (Time.unscaledTime - lastUiClickTime < 0.07f) return;
            lastUiClickTime = Time.unscaledTime;
            PlayOn(uiPool, ref uiCursor, SfxId.UiClick, AudioBus.Ui, 1f, 1f, 0.03f, 0f);
        }

        void PlayOn(AudioSource[] pool, ref int cursor, SfxId id, AudioBus bus,
                    float volumeScale, float pitch, float variation, float pan)
        {
            if (pool == null || pool.Length == 0) return;
            AudioSource src = null;
            for (int i = 0; i < pool.Length; i++)
            {
                int idx = (cursor + i) % pool.Length;
                if (!pool[idx].isPlaying) { src = pool[idx]; cursor = idx + 1; break; }
            }
            if (src == null) // all busy: steal the oldest in rotation
            {
                src = pool[cursor % pool.Length];
                cursor++;
            }
            float v = variation > 0f ? Random.Range(-variation, variation) : 0f;
            src.clip = ProceduralSfx.Get(id);
            src.volume = Mathf.Clamp01(BusVolume(bus) * volumeScale
                                       * (1f + v * 1.5f));
            src.pitch = Mathf.Max(0.1f, pitch * (1f + v));
            src.panStereo = Mathf.Clamp(pan, -1f, 1f);
            src.Play();
        }

        // ---------- static convenience (gameplay call sites) ----------

        public static void Sfx(SfxId id, float volumeScale = 1f, float pitch = 1f)
        {
            Ensure().Play(id, volumeScale, pitch);
        }

        public static void SfxAt(SfxId id, Vector3 worldPos,
                                 float volumeScale = 1f, float pitch = 1f)
        {
            Ensure().PlayAt(id, worldPos, volumeScale, pitch);
        }

        public static void UiClick()
        {
            Ensure().PlayUiClick();
        }
    }
}
