using System;
using UnityEngine;
using BlockFall.Effects;

namespace BlockFall.Feel
{
    /// <summary>
    /// Combo streak + run counters.
    ///
    /// Rules: a scoring action (catch, correct delivery, headbutt,
    /// block break, near-miss) adds 1 to the streak and refreshes a
    /// 4-second window. Multiplier = 1 + (streak-1)/12, capped at x4
    /// (streak 1-12 x1, 13-24 x2, 25-36 x3, 37+ x4; was /4, so the
    /// multiplier now ramps 3x slower) and multiplies Score
    /// awards (Gears are economy and are never multiplied). Taking a
    /// real hit or letting the window lapse resets the streak to 0;
    /// wrong-zone deliveries neither build nor break it. Stage-up
    /// refreshes the window as a small reward.
    ///
    /// Call sites register first, then multiply: e.g.
    ///   int pts = ComboTracker.Ensure().RegisterAndApply(basePts, pos);
    /// Popups ("COMBO x2 · 6") float from the action position from
    /// streak 3 up, and a "COMBO LOST" note shows when a streak of 5+
    /// dies to damage. HUD polls Streak/Multiplier/Window01.
    /// </summary>
    public class ComboTracker : MonoBehaviour
    {
        public static ComboTracker Instance { get; private set; }

        [Header("Combo rules")]
        public float windowSeconds = 4f;
        public int actionsPerMultiplierStep = 12; // was 4: 3x slower ramp
        public int maxMultiplier = 4;

        public int Streak { get; private set; }
        public int BestCombo { get; private set; }
        public float WindowLeft { get; private set; }
        public float Window01
        {
            get { return windowSeconds > 0f ? Mathf.Clamp01(WindowLeft / windowSeconds) : 0f; }
        }
        public int Multiplier
        {
            get
            {
                if (Streak <= 0) return 1;
                int steps = (Streak - 1) / Mathf.Max(1, actionsPerMultiplierStep);
                return Mathf.Min(maxMultiplier, 1 + steps);
            }
        }

        // Run counters for the game-over stats (see FeelDirector).
        public int Deliveries { get; private set; }
        public int Catches { get; private set; }
        public int Headbutts { get; private set; }
        public int NearMisses { get; private set; }

        public event Action<int, int> ComboChanged; // (streak, multiplier)
        public event Action<int> ComboLost;         // streak that was lost

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public static ComboTracker Ensure()
        {
            if (Instance != null) return Instance;
            ComboTracker found = FindAnyObjectByType<ComboTracker>();
            if (found != null) return found;
            GameObject go = new GameObject("BF_ComboTracker");
            return go.AddComponent<ComboTracker>();
        }

        void Update()
        {
            if (Streak <= 0) return;
            // Scaled time: pause freezes the window, hit-stop barely
            // dents it, stage-up slow-mo stretches it. All intended.
            WindowLeft -= Time.deltaTime;
            if (WindowLeft <= 0f) ResetCombo(false);
        }

        /// <summary>Register a scoring action; returns the multiplier
        /// now in effect. Popup floats at the action position.</summary>
        public int RegisterAction(Vector3 at)
        {
            int before = Multiplier;
            Streak++;
            BestCombo = Mathf.Max(BestCombo, Streak);
            WindowLeft = windowSeconds;
            int mult = Multiplier;
            if (Streak >= 3)
            {
                bool steppedUp = mult > before;
                BlockFallEffects.FloatingText(
                    at + Vector3.up * 0.75f,
                    steppedUp ? "COMBO x" + mult + "!" : "COMBO " + Streak,
                    steppedUp ? new Color(1f, 0.85f, 0.25f)
                              : new Color(1f, 0.95f, 0.75f),
                    steppedUp ? 1.25f : 0.85f);
            }
            if (ComboChanged != null) ComboChanged(Streak, mult);
            return mult;
        }

        /// <summary>Register, then multiply a base score award.</summary>
        public int RegisterAndApply(int basePoints, Vector3 at)
        {
            return basePoints * RegisterAction(at);
        }

        /// <summary>Multiply without registering (already counted).</summary>
        public int ApplyMultiplier(int basePoints)
        {
            return basePoints * Multiplier;
        }

        public void RefreshWindow()
        {
            if (Streak > 0) WindowLeft = windowSeconds;
        }

        /// <summary>End the streak. hurt=true shows the loss popup for
        /// streaks worth mourning (5+).</summary>
        public void ResetCombo(bool hurt, Vector3 at = default(Vector3))
        {
            if (Streak <= 0) { WindowLeft = 0f; return; }
            int lost = Streak;
            Streak = 0;
            WindowLeft = 0f;
            if (hurt && lost >= 5)
                BlockFallEffects.FloatingText(at + Vector3.up * 1.1f,
                    "COMBO LOST (" + lost + ")",
                    new Color(1f, 0.55f, 0.45f), 0.95f);
            if (ComboLost != null) ComboLost(lost);
            if (ComboChanged != null) ComboChanged(0, 1);
        }

        // Counter helpers (kept here so stats have one home).
        public void CountDelivery() { Deliveries++; }
        public void CountCatch() { Catches++; }
        public void CountHeadbutt() { Headbutts++; }
        public void CountNearMiss() { NearMisses++; }
    }
}
