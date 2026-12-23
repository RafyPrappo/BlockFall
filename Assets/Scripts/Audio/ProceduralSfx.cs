using System;
using System.Collections.Generic;
using UnityEngine;

namespace BlockFall.Audio
{
    /// <summary>Every one-shot the game can play. Loops are separate (below).</summary>
    public enum SfxId
    {
        Jump,
        Land,
        HeadbuttBonk,
        BlockBreak,
        CatchPop,
        DeliverScore,   // Rusty chime (lower)
        DeliverGears,   // Bolts chime (higher, metallic)
        CompanionHappy,
        CompanionSad,
        Hurt,
        BoxLandLight,
        BoxLandMedium,
        BoxLandHeavy,
        PushScrape,
        WarningTick,
        NearMiss,
        UiClick,
        StageUp,
        GameOver,
    }

    /// <summary>
    /// All BlockFall audio is synthesised here at runtime — no clips, no
    /// imports, nothing to license. Sine/triangle/square tones with pitch
    /// sweeps + filtered noise, shaped by attack/decay envelopes, mixed
    /// into float buffers and baked into AudioClips once (cached).
    ///
    /// Loops (drone / ambience / music) are built to loop seamlessly:
    /// oscillator frequencies are whole cycles per loop length, noise is
    /// filtered circularly so it is exactly periodic, and the music layers share one length
    /// and start sample so AudioManager can crossfade intensity in sync.
    ///
    /// Generation cost is one-off (~1M samples total, a few ms) and happens
    /// lazily on first use of each clip.
    /// </summary>
    public static class ProceduralSfx
    {
        const int SampleRate = 44100;

        static readonly Dictionary<SfxId, AudioClip> cache =
            new Dictionary<SfxId, AudioClip>();
        static AudioClip droneLoop, ambienceLoop, musicBaseLoop, musicIntensityLoop;

        // Music grid shared by both layers: 112 BPM, 4 bars of 4/4.
        public const float MusicBpm = 112f;
        public static float MusicLoopSeconds
        {
            get { return 16f * 60f / MusicBpm; } // 8.571s
        }

        // Kenney CC0 clips (Assets/Resources/Audio/Kenney, LICENSE
        // included) are the primary one-shots; the procedural synth
        // below is only a fallback if a clip fails to import.
        static string KenneyName(SfxId id)
        {
            switch (id)
            {
                case SfxId.Jump: return "jump";
                case SfxId.Land: return "land";
                case SfxId.HeadbuttBonk: return "headbutt";
                case SfxId.BlockBreak: return "blockbreak";
                case SfxId.CatchPop: return "catch";
                case SfxId.DeliverScore: return "deliver_score";
                case SfxId.DeliverGears: return "deliver_gears";
                case SfxId.CompanionHappy: return "companion_happy";
                case SfxId.CompanionSad: return "companion_sad";
                case SfxId.Hurt: return "hurt";
                case SfxId.BoxLandLight: return "box_light";
                case SfxId.BoxLandMedium: return "box_medium";
                case SfxId.BoxLandHeavy: return "box_heavy";
                case SfxId.PushScrape: return "push_scrape";
                case SfxId.WarningTick: return "warning";
                case SfxId.NearMiss: return "near_miss";
                case SfxId.UiClick: return "ui_click";
                case SfxId.StageUp: return "stage_up";
                case SfxId.GameOver: return "game_over";
                default: return null;
            }
        }

        // Variant pools: jump/land/box/catch/hurt/break have _1.._3
        // takes (Kenney CC0, pitch/EQ variants) so repeats never sound
        // identical; never the same take twice in a row.
        static readonly Dictionary<SfxId, int> lastTake =
            new Dictionary<SfxId, int>();
        static bool HasPool(SfxId id)
        {
            switch (id)
            {
                case SfxId.Jump: case SfxId.Land:
                case SfxId.BoxLandLight: case SfxId.BoxLandMedium:
                case SfxId.BoxLandHeavy: case SfxId.CatchPop:
                case SfxId.Hurt: case SfxId.BlockBreak:
                    return true;
                default: return false;
            }
        }

        public static AudioClip Get(SfxId id)
        {
            string name = KenneyName(id);
            if (name != null && HasPool(id))
            {
                int last;
                lastTake.TryGetValue(id, out last);
                int take = UnityEngine.Random.Range(1, 4);
                if (take == last) take = take % 3 + 1;
                lastTake[id] = take;
                AudioClip pooled = Resources.Load<AudioClip>(
                    "Audio/Kenney/" + name + "_" + take);
                if (pooled != null) return pooled;
            }
            AudioClip clip;
            if (cache.TryGetValue(id, out clip) && clip != null) return clip;
            clip = null;
            if (name != null)
                clip = Resources.Load<AudioClip>("Audio/Kenney/" + name);
            if (clip == null) clip = Build(id);
            cache[id] = clip;
            return clip;
        }

        public static AudioClip DroneLoop
        {
            get { if (droneLoop == null) droneLoop = BuildDrone(); return droneLoop; }
        }

        public static AudioClip AmbienceLoop
        {
            get { if (ambienceLoop == null) ambienceLoop = BuildAmbience(); return ambienceLoop; }
        }

        public static AudioClip MusicBaseLoop
        {
            get { if (musicBaseLoop == null) musicBaseLoop = BuildMusic(false); return musicBaseLoop; }
        }

        public static AudioClip MusicIntensityLoop
        {
            get { if (musicIntensityLoop == null) musicIntensityLoop = BuildMusic(true); return musicIntensityLoop; }
        }

        // ================= one-shots =================

        static AudioClip Build(SfxId id)
        {
            float[] b;
            switch (id)
            {
                case SfxId.Jump: // rising chirp, soft square
                    b = Buffer(0.22f);
                    AddTone(b, 0f, 0.20f, 320f, 720f, 0.42f, Wave.Triangle, 0.005f, 1.6f);
                    AddTone(b, 0f, 0.20f, 640f, 1440f, 0.10f, Wave.Sine, 0.005f, 2.0f);
                    break;

                case SfxId.Land: // short soft thump + dust noise
                    b = Buffer(0.18f);
                    AddTone(b, 0f, 0.15f, 150f, 70f, 0.55f, Wave.Sine, 0.002f, 3.0f);
                    AddNoise(b, 0f, 0.12f, 0.20f, 0.25f, 0.002f, 3.0f, 11);
                    break;

                case SfxId.HeadbuttBonk: // cartoon bonk: pitch-drop sine + click
                    b = Buffer(0.30f);
                    AddTone(b, 0f, 0.26f, 520f, 180f, 0.65f, Wave.Sine, 0.001f, 2.2f);
                    AddTone(b, 0f, 0.10f, 1040f, 700f, 0.18f, Wave.Triangle, 0.001f, 3.5f);
                    AddNoise(b, 0f, 0.03f, 0.25f, 0.6f, 0.0005f, 5.0f, 12);
                    break;

                case SfxId.BlockBreak: // crack: noise burst + woody knock
                    b = Buffer(0.35f);
                    AddNoise(b, 0f, 0.22f, 0.55f, 0.45f, 0.001f, 3.2f, 13);
                    AddTone(b, 0f, 0.18f, 240f, 110f, 0.45f, Wave.Triangle, 0.001f, 3.0f);
                    AddNoise(b, 0.07f, 0.15f, 0.28f, 0.35f, 0.001f, 3.5f, 14);
                    break;

                case SfxId.CatchPop: // bubble pop up
                    b = Buffer(0.18f);
                    AddTone(b, 0f, 0.14f, 500f, 980f, 0.50f, Wave.Sine, 0.002f, 2.4f);
                    AddTone(b, 0.05f, 0.10f, 990f, 1320f, 0.22f, Wave.Sine, 0.002f, 2.6f);
                    break;

                case SfxId.DeliverScore: // Rusty: warm two-note chime E5->A5
                    b = Buffer(0.55f);
                    AddTone(b, 0f, 0.40f, 659.25f, 659.25f, 0.42f, Wave.Triangle, 0.003f, 2.6f);
                    AddTone(b, 0.09f, 0.45f, 880f, 880f, 0.42f, Wave.Triangle, 0.003f, 2.4f);
                    AddTone(b, 0.09f, 0.30f, 1760f, 1760f, 0.10f, Wave.Sine, 0.003f, 3.0f);
                    break;

                case SfxId.DeliverGears: // Bolts: brighter metallic A5->E6 + clang partial
                    b = Buffer(0.55f);
                    AddTone(b, 0f, 0.38f, 880f, 880f, 0.38f, Wave.Triangle, 0.002f, 2.8f);
                    AddTone(b, 0.08f, 0.45f, 1318.5f, 1318.5f, 0.38f, Wave.Triangle, 0.002f, 2.6f);
                    AddTone(b, 0f, 0.20f, 2637f, 2590f, 0.10f, Wave.Sine, 0.001f, 4.0f);
                    AddTone(b, 0.08f, 0.18f, 3520f, 3480f, 0.07f, Wave.Sine, 0.001f, 4.5f);
                    break;

                case SfxId.CompanionHappy: // quick rising robot chirp
                    b = Buffer(0.32f);
                    AddTone(b, 0f, 0.10f, 740f, 990f, 0.30f, Wave.SquareSoft, 0.003f, 2.0f);
                    AddTone(b, 0.10f, 0.16f, 990f, 1480f, 0.30f, Wave.SquareSoft, 0.003f, 2.2f);
                    break;

                case SfxId.CompanionSad: // descending two-tone "aww"
                    b = Buffer(0.45f);
                    AddTone(b, 0f, 0.18f, 620f, 560f, 0.30f, Wave.SquareSoft, 0.004f, 1.8f);
                    AddTone(b, 0.16f, 0.26f, 470f, 370f, 0.30f, Wave.SquareSoft, 0.004f, 1.8f);
                    break;

                case SfxId.Hurt: // sting: detuned fall + noise bite
                    b = Buffer(0.35f);
                    AddTone(b, 0f, 0.30f, 440f, 196f, 0.50f, Wave.SquareSoft, 0.002f, 2.4f);
                    AddTone(b, 0f, 0.30f, 466f, 208f, 0.30f, Wave.SquareSoft, 0.002f, 2.4f);
                    AddNoise(b, 0f, 0.10f, 0.28f, 0.55f, 0.001f, 3.5f, 15);
                    break;

                case SfxId.BoxLandLight: // cardboard tap
                    b = Buffer(0.20f);
                    AddTone(b, 0f, 0.14f, 210f, 120f, 0.45f, Wave.Triangle, 0.001f, 3.2f);
                    AddNoise(b, 0f, 0.08f, 0.22f, 0.35f, 0.001f, 3.5f, 16);
                    break;

                case SfxId.BoxLandMedium: // wooden thud
                    b = Buffer(0.30f);
                    AddTone(b, 0f, 0.24f, 140f, 65f, 0.70f, Wave.Sine, 0.001f, 2.8f);
                    AddTone(b, 0f, 0.12f, 320f, 210f, 0.20f, Wave.Triangle, 0.001f, 3.5f);
                    AddNoise(b, 0f, 0.12f, 0.30f, 0.28f, 0.001f, 3.2f, 17);
                    break;

                case SfxId.BoxLandHeavy: // iron slam: sub drop + clang + rumble
                    b = Buffer(0.60f);
                    AddTone(b, 0f, 0.50f, 95f, 42f, 0.85f, Wave.Sine, 0.001f, 2.0f);
                    AddTone(b, 0f, 0.35f, 1244f, 1180f, 0.14f, Wave.Sine, 0.001f, 3.0f);
                    AddTone(b, 0f, 0.28f, 1866f, 1790f, 0.09f, Wave.Sine, 0.001f, 3.5f);
                    AddNoise(b, 0f, 0.35f, 0.42f, 0.16f, 0.001f, 2.4f, 18);
                    break;

                case SfxId.PushScrape: // gritty slide
                    b = Buffer(0.28f);
                    AddNoise(b, 0f, 0.24f, 0.34f, 0.30f, 0.03f, 1.4f, 19);
                    AddTone(b, 0f, 0.22f, 110f, 90f, 0.18f, Wave.Triangle, 0.02f, 1.6f);
                    break;

                case SfxId.WarningTick: // short high blip, meant to be quiet
                    b = Buffer(0.09f);
                    AddTone(b, 0f, 0.07f, 1560f, 1560f, 0.28f, Wave.Sine, 0.001f, 3.0f);
                    break;

                case SfxId.NearMiss: // whoosh: band noise swelling then gone
                    b = Buffer(0.35f);
                    AddNoise(b, 0f, 0.32f, 0.50f, 0.55f, 0.10f, 1.8f, 20);
                    AddTone(b, 0f, 0.30f, 900f, 300f, 0.10f, Wave.Sine, 0.06f, 2.0f);
                    break;

                case SfxId.UiClick: // dry click + body
                    b = Buffer(0.10f);
                    AddNoise(b, 0f, 0.025f, 0.35f, 0.7f, 0.0005f, 5.0f, 21);
                    AddTone(b, 0f, 0.07f, 880f, 660f, 0.30f, Wave.Triangle, 0.001f, 3.5f);
                    break;

                case SfxId.StageUp: // fanfare arpeggio A-C#-E-A + sparkle
                    b = Buffer(1.15f);
                    float[] fan = { 440f, 554.37f, 659.25f, 880f };
                    for (int i = 0; i < fan.Length; i++)
                    {
                        float at = i * 0.11f;
                        AddTone(b, at, 0.65f, fan[i], fan[i], 0.40f, Wave.Triangle, 0.004f, 1.9f);
                        AddTone(b, at, 0.40f, fan[i] * 2f, fan[i] * 2f, 0.10f, Wave.Sine, 0.004f, 2.6f);
                    }
                    AddNoise(b, 0.33f, 0.45f, 0.10f, 0.8f, 0.01f, 2.2f, 22);
                    break;

                case SfxId.GameOver: // Optimizer power-down: falling detuned stack
                    b = Buffer(1.60f);
                    AddTone(b, 0f, 1.45f, 392f, 98f, 0.45f, Wave.SquareSoft, 0.005f, 1.15f);
                    AddTone(b, 0f, 1.45f, 415f, 104f, 0.28f, Wave.SquareSoft, 0.005f, 1.15f);
                    AddTone(b, 0.10f, 1.30f, 784f, 196f, 0.16f, Wave.Triangle, 0.005f, 1.3f);
                    AddNoise(b, 0f, 0.90f, 0.16f, 0.20f, 0.01f, 1.6f, 23);
                    AddTone(b, 1.05f, 0.45f, 65f, 49f, 0.55f, Wave.Sine, 0.003f, 1.8f);
                    break;

                default:
                    b = Buffer(0.1f);
                    AddTone(b, 0f, 0.08f, 660f, 660f, 0.3f, Wave.Sine, 0.002f, 2.5f);
                    break;
            }
            return ToClip("BF_SFX_" + id, b);
        }

        // ================= loops =================

        /// <summary>Optimizer drone hum. 2s; all partials are whole cycles.</summary>
        static AudioClip BuildDrone()
        {
            float[] b = Buffer(2f);
            // 55Hz fundamental + harmonics; slow 0.5Hz amplitude breathing
            // is applied per-sample below (also whole cycles in 2s).
            AddTone(b, 0f, 2f, 55f, 55f, 0.42f, Wave.Sine, 0f, 0f);
            AddTone(b, 0f, 2f, 110f, 110f, 0.26f, Wave.Sine, 0f, 0f);
            AddTone(b, 0f, 2f, 165f, 165f, 0.10f, Wave.Triangle, 0f, 0f);
            AddTone(b, 0f, 2f, 220.5f, 220.5f, 0.05f, Wave.Sine, 0f, 0f); // slight detune shimmer (441 cycles)
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)SampleRate;
                b[i] *= 0.82f + 0.18f * Mathf.Sin(2f * Mathf.PI * 0.5f * t);
            }
            return ToClip("BF_Loop_Drone", b, 0.9f);
        }

        /// <summary>
        /// Warehouse room tone: low rumble + vent hiss + one distant clank.
        /// 4s, noise crossfaded so the loop point is inaudible.
        /// </summary>
        static AudioClip BuildAmbience()
        {
            float[] b = Buffer(4f);
            AddTone(b, 0f, 4f, 40f, 40f, 0.30f, Wave.Sine, 0f, 0f);   // 160 cycles
            AddTone(b, 0f, 4f, 80f, 80f, 0.12f, Wave.Sine, 0f, 0f);
            AddNoiseLoop(b, 0.20f, 0.06f, 31);                        // deep room rumble
            AddNoiseLoop(b, 0.05f, 0.85f, 32);                        // vent hiss
            // Distant metal clank, safely away from the loop boundary.
            AddTone(b, 1.35f, 0.5f, 1180f, 1140f, 0.05f, Wave.Sine, 0.001f, 3.2f);
            AddTone(b, 1.35f, 0.35f, 1760f, 1710f, 0.03f, Wave.Sine, 0.001f, 3.8f);
            return ToClip("BF_Loop_Ambience", b, 0.9f);
        }

        /// <summary>
        /// Adaptive music, two synced layers over Am - F - C - G (4 bars,
        /// 112 BPM). Base = soft kick + eighth-note bass + pad chords.
        /// Intensity = 16th arpeggio + hats + snare, crossfaded in by
        /// AudioManager as difficulty/combo rise. Same length, same grid.
        /// </summary>
        static AudioClip BuildMusic(bool intensityLayer)
        {
            float beat = 60f / MusicBpm;
            float bar = beat * 4f;
            float[] b = Buffer(MusicLoopSeconds);

            // Chord roots (Hz): A2, F2, C3, G2. Pad triads above them.
            float[] roots = { 110f, 87.31f, 130.81f, 98f };
            float[][] pads =
            {
                new[] { 220f, 261.63f, 329.63f },   // Am
                new[] { 174.61f, 220f, 261.63f },   // F
                new[] { 196f, 261.63f, 329.63f },   // C (G-C-E voicing)
                new[] { 196f, 246.94f, 293.66f },   // G
            };
            // A-minor pentatonic arp pool (A4 C5 D5 E5 G5 A5).
            float[] arp = { 440f, 523.25f, 587.33f, 659.25f, 783.99f, 880f };
            int[] arpPattern = { 0, 2, 4, 3, 5, 4, 2, 3, 0, 2, 4, 5, 4, 3, 2, 1 };

            for (int barIndex = 0; barIndex < 4; barIndex++)
            {
                float barStart = barIndex * bar;
                float root = roots[barIndex];

                if (!intensityLayer)
                {
                    // Pad: whole-bar chord, slow attack, gentle release.
                    for (int n = 0; n < pads[barIndex].Length; n++)
                        AddTone(b, barStart, bar, pads[barIndex][n], pads[barIndex][n],
                                0.10f, Wave.Triangle, bar * 0.25f, 0.55f);

                    // Bass eighths: root root octave root | fifth root octave approach.
                    float[] bassSteps = { 1f, 1f, 2f, 1f, 1.5f, 1f, 2f, 1.189f };
                    for (int s = 0; s < 8; s++)
                    {
                        float at = barStart + s * beat * 0.5f;
                        AddTone(b, at, beat * 0.48f, root * bassSteps[s], root * bassSteps[s],
                                0.42f, Wave.Triangle, 0.004f, 2.2f);
                        AddTone(b, at, beat * 0.30f, root * bassSteps[s] * 2f, root * bassSteps[s] * 2f,
                                0.08f, Wave.Sine, 0.003f, 3.0f);
                    }

                    // Soft kick on every beat.
                    for (int q = 0; q < 4; q++)
                        AddTone(b, barStart + q * beat, 0.16f, 120f, 45f,
                                0.55f, Wave.Sine, 0.001f, 3.4f);
                }
                else
                {
                    // Arpeggio 16ths, accent on the beat.
                    for (int s = 0; s < 16; s++)
                    {
                        float at = barStart + s * beat * 0.25f;
                        float freq = arp[arpPattern[s]];
                        if (barIndex == 3 && s >= 12) freq *= 0.8909f; // lean toward G at the turnaround
                        float gain = (s % 4 == 0) ? 0.20f : 0.13f;
                        AddTone(b, at, beat * 0.24f, freq, freq, gain,
                                Wave.SquareSoft, 0.002f, 2.6f);
                    }
                    // Hats on offbeat eighths, snare on 2 + 4.
                    for (int s = 0; s < 8; s++)
                    {
                        float at = barStart + s * beat * 0.5f + beat * 0.25f;
                        AddNoise(b, at, 0.05f, 0.10f, 0.9f, 0.001f, 4.0f, 40 + barIndex * 8 + s);
                    }
                    AddNoise(b, barStart + beat, 0.14f, 0.24f, 0.55f, 0.001f, 3.2f, 80 + barIndex);
                    AddNoise(b, barStart + beat * 3f, 0.14f, 0.24f, 0.55f, 0.001f, 3.2f, 90 + barIndex);
                    AddTone(b, barStart + beat, 0.10f, 190f, 150f, 0.16f, Wave.Triangle, 0.001f, 3.4f);
                    AddTone(b, barStart + beat * 3f, 0.10f, 190f, 150f, 0.16f, Wave.Triangle, 0.001f, 3.4f);
                }
            }
            return ToClip(intensityLayer ? "BF_Music_Intensity" : "BF_Music_Base", b, 0.92f);
        }

        // ================= synthesis primitives =================

        enum Wave { Sine, Triangle, SquareSoft }

        static float[] Buffer(float seconds)
        {
            return new float[Mathf.Max(1, Mathf.RoundToInt(seconds * SampleRate))];
        }

        /// <summary>
        /// Add a tone with linear pitch sweep f0-&gt;f1. Envelope: linear
        /// attack, then exp decay with rate decayPow (0 = sustain, for loops;
        /// attack 0 + decay 0 = constant level, phase starts at 0 so a
        /// whole-cycle frequency loops cleanly).
        /// </summary>
        static void AddTone(float[] buf, float start, float duration,
                            float f0, float f1, float gain, Wave wave,
                            float attack, float decayPow)
        {
            int from = Mathf.RoundToInt(start * SampleRate);
            int count = Mathf.RoundToInt(duration * SampleRate);
            for (int i = 0; i < count; i++)
            {
                int idx = from + i;
                if (idx < 0 || idx >= buf.Length) continue;
                float t = i / (float)SampleRate;
                // Phase of a linear sweep: integral of f0 + (f1-f0)*t/duration.
                float phase = f0 * t + (f1 - f0) * t * t / (2f * Mathf.Max(0.0001f, duration));
                float s = WaveSample(wave, phase);
                buf[idx] += s * gain * Envelope(t, duration, attack, decayPow);
            }
        }

        /// <summary>
        /// Add one-pole lowpassed noise. lowpass 0..1: near 0 = deep rumble,
        /// near 1 = raw hiss. Deterministic per seed so clips are stable.
        /// </summary>
        static void AddNoise(float[] buf, float start, float duration,
                             float gain, float lowpass, float attack,
                             float decayPow, int seed)
        {
            int from = Mathf.RoundToInt(start * SampleRate);
            int count = Mathf.RoundToInt(duration * SampleRate);
            System.Random rng = new System.Random(seed * 7919 + 13);
            float lp = 0f;
            float coeff = Mathf.Clamp01(lowpass);
            // Compensate loudness lost to heavy lowpassing.
            float makeup = 1f / Mathf.Max(0.18f, Mathf.Sqrt(coeff));
            for (int i = 0; i < count; i++)
            {
                int idx = from + i;
                if (idx < 0 || idx >= buf.Length) continue;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += coeff * (white - lp);
                float t = i / (float)SampleRate;
                buf[idx] += lp * makeup * gain * Envelope(t, duration, attack, decayPow);
            }
        }

        static float WaveSample(Wave wave, float phaseCycles)
        {
            float p = phaseCycles - Mathf.Floor(phaseCycles); // 0..1
            switch (wave)
            {
                case Wave.Triangle:
                    return 1f - 4f * Mathf.Abs(p - 0.5f);
                case Wave.SquareSoft:
                    // Sine + 3rd harmonic: chip-ish but not harsh.
                    return Mathf.Sin(2f * Mathf.PI * p)
                         + 0.33f * Mathf.Sin(6f * Mathf.PI * p);
                default:
                    return Mathf.Sin(2f * Mathf.PI * p);
            }
        }

        static float Envelope(float t, float duration, float attack, float decayPow)
        {
            float env = 1f;
            if (attack > 0f && t < attack) env = t / attack;
            if (decayPow > 0f)
            {
                env *= Mathf.Exp(-decayPow * 3f * t / Mathf.Max(0.0001f, duration));
                // 5ms de-click fade at the very end of every decaying tone.
                float remaining = duration - t;
                if (remaining < 0.005f) env *= Mathf.Max(0f, remaining / 0.005f);
            }
            return env;
        }

        /// <summary>
        /// Add filtered noise that is exactly periodic over the whole
        /// buffer: the same white sequence is run through the lowpass
        /// three times circularly, so the filter state at the end matches
        /// the start and the loop point has no click or level step.
        /// </summary>
        static void AddNoiseLoop(float[] buf, float gain, float lowpass, int seed)
        {
            System.Random rng = new System.Random(seed * 7919 + 13);
            float[] white = new float[buf.Length];
            for (int i = 0; i < white.Length; i++)
                white[i] = (float)(rng.NextDouble() * 2.0 - 1.0);
            float coeff = Mathf.Clamp01(lowpass);
            float makeup = 1f / Mathf.Max(0.18f, Mathf.Sqrt(coeff));
            float lp = 0f;
            for (int pass = 0; pass < 3; pass++)
                for (int i = 0; i < buf.Length; i++)
                {
                    lp += coeff * (white[i] - lp);
                    if (pass == 2) buf[i] += lp * makeup * gain;
                }
        }

        static AudioClip ToClip(string name, float[] samples, float peak = 0.95f)
        {
            float max = 0.0001f;
            for (int i = 0; i < samples.Length; i++)
                max = Mathf.Max(max, Mathf.Abs(samples[i]));
            if (max > peak)
            {
                float scale = peak / max;
                for (int i = 0; i < samples.Length; i++) samples[i] *= scale;
            }
            AudioClip clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
