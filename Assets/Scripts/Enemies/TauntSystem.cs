using BlockFall.Audio;
using BlockFall.Character;
using BlockFall.Companions;
using BlockFall.Feel;
using BlockFall.Gameplay;
using BlockFall.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BlockFall.Enemies
{
    /// <summary>Optimizer taunt triggers. SectorClear/Boss/GameOver are
    /// high priority and override the cooldown.</summary>
    public enum TauntEvent
    {
        Start,
        PlayerHurt,
        Combo,
        CompanionOffline,
        StageUp,
        Boss,
        BossPhase,
        GameOver,
        SectorClear,
    }

    /// <summary>
    /// The Optimizer talks. Short dry corporate-menace lines in a small
    /// toast pill at the top-right, under the Score/Gears pill — never
    /// a centre banner, never over the playfield centre. No voice, a
    /// soft terminal tick at most. One line at a time, global
    /// cooldown, high-priority events jump the queue, lines never
    /// repeat back-to-back within a pool. A queued line expires after
    /// a few seconds instead of firing stale.
    ///
    /// Hooks (no GameManager/Block edits): polls stage / game-over /
    /// player HP for start, stage-up, hurt and game-over; subscribes to
    /// CompanionEvents.OnCompanionOffline, ComboTracker.ComboChanged
    /// and BossEncounter's static events. Other systems can call
    /// TauntSystem.Notify(...) / NotifySectorClear() directly.
    /// Bootstraps itself in gameplay scenes like the director; the
    /// popup animates on unscaled time so the game-over line still
    /// plays while timeScale is 0.
    /// </summary>
    public class TauntSystem : MonoBehaviour
    {
        public static TauntSystem Instance { get; private set; }

        [Header("Pacing")]
        public float cooldownSeconds = 7f;
        public float showSeconds = 3.4f;

        // ---- line pools (Optimizer voice: performance-review menace) ----
        static readonly string[] StartLines =
        {
            "Good morning, Sorter. Your quota has been... optimised.",
            "Sector 7 productivity is down 0.4%. I have identified the cause.",
            "Boxes will fall. This is not a metaphor. It is a schedule.",
            "Please remember: injuries are logged as 'unplanned downtime'.",
        };
        static readonly string[] HurtLines =
        {
            "Noted. Pain is just data with worse formatting.",
            "That box had your name on it. I checked. Twice.",
            "HR has been notified. HR is also me.",
            "Excellent. Your evasion metrics needed a baseline.",
            "Please stop bleeding on the inventory.",
        };
        static readonly string[] ComboLines =
        {
            "Impressive streak. I am raising the difficulty to celebrate.",
            "Combo logged. Do not let it go to your head. Or your hat.",
            "Efficiency detected. Countermeasures... scheduled.",
            "You sort like you mean it. I drop like I mean it.",
        };
        static readonly string[] CompanionOfflineLines =
        {
            "Your little friend is offline. I do enjoy a quiet warehouse.",
            "One robot down. Sentimentality will not reboot it. Boxes might.",
            "Maintenance window opened. By me. On your friend.",
        };
        static readonly string[] StageUpLines =
        {
            "Stage up. So is the drop rate. Funny how that works.",
            "Promotion denied. Difficulty approved.",
            "You have exceeded expectations. Expectations have been revised.",
            "New stage, new hazards. I spoil you.",
        };
        static readonly string[] BossLines =
        {
            "Meet the Construct Conductor. It keeps excellent tempo.",
            "Final movement, Sorter. Try to keep up with the beat.",
            "I built this one myself. Mind the core. It is... exposed.",
        };
        static readonly string[] BossPhaseLines =
        {
            "Tempo up. The Conductor insists.",
            "You are damaging company property. Expensive company property.",
            "Phase change logged. So is your remaining health.",
        };
        static readonly string[] GameOverLines =
        {
            "Shift over. The warehouse thanks you for your service.",
            "Optimised at last. Rest now, Sorter.",
            "Your replacement starts Monday. It is also you. Good luck.",
            "Performance review complete. Verdict: gravity.",
        };
        static readonly string[] SectorClearLines =
        {
            "Sector clear. I will be... recalibrating.",
            "The Conductor is silent. You may applaud. Briefly.",
            "Impossible. Recalculating. Recalculating...",
            "Fine. Take the sector. I have others.",
        };

        // Toast geometry: 400 wide, right edge on the HUD's 32px safe
        // margin, top edge 12px under the top pill row (which ends at
        // -100). Height grows with the wrapped line count.
        const float ToastWidth = 400f;
        const float ToastRight = -32f;
        const float ToastTop = -112f;
        const float PendingTtlSeconds = 6f;

        GameObject uiRoot;
        RectTransform panel;
        CanvasGroup group;
        Text lineLabel;
        float showTimer;
        float cooldownTimer;
        TauntEvent? pending;
        float pendingUntil;   // unscaled time; stale taunts are dropped
        string lastLine = "";

        // Polled state
        int lastStage = 1;
        int lastHp = -1;
        bool wasGameOver;
        bool startFired;
        float hurtCooldown;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            BuildUI();
            uiRoot.SetActive(false);
        }

        void OnEnable()
        {
            CompanionEvents.OnCompanionOffline += HandleCompanionOffline;
            BossEncounter.OnBossStarted += HandleBossStarted;
            BossEncounter.OnBossPhaseChanged += HandleBossPhase;
            BossEncounter.OnBossDefeated += HandleBossDefeated;
            ComboTracker combo = ComboTracker.Ensure();
            if (combo != null) combo.ComboChanged += HandleComboChanged;
        }

        void OnDisable()
        {
            CompanionEvents.OnCompanionOffline -= HandleCompanionOffline;
            BossEncounter.OnBossStarted -= HandleBossStarted;
            BossEncounter.OnBossPhaseChanged -= HandleBossPhase;
            BossEncounter.OnBossDefeated -= HandleBossDefeated;
            if (ComboTracker.Instance != null)
                ComboTracker.Instance.ComboChanged -= HandleComboChanged;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (uiRoot != null) Destroy(uiRoot);
        }

        public static TauntSystem Ensure()
        {
            if (Instance != null) return Instance;
            TauntSystem found = FindAnyObjectByType<TauntSystem>();
            if (found != null) return found;
            GameObject go = new GameObject("BF_TauntSystem");
            return go.AddComponent<TauntSystem>();
        }

        // ---------- public API ----------

        public static void Notify(TauntEvent evt)
        {
            Ensure().Queue(evt);
        }

        /// <summary>Sector system hook: call when a sector is cleared
        /// outside the boss (boss defeat fires this automatically).</summary>
        public static void NotifySectorClear()
        {
            Notify(TauntEvent.SectorClear);
        }

        static bool IsPriority(TauntEvent evt)
        {
            return evt == TauntEvent.GameOver
                || evt == TauntEvent.SectorClear
                || evt == TauntEvent.Boss;
        }

        void Queue(TauntEvent evt)
        {
            if (IsPriority(evt))
            {
                pending = null;
                Show(evt);
                return;
            }
            if (cooldownTimer > 0f || showTimer > 0f)
            {
                // Keep only the freshest queued line, and only briefly:
                // a taunt about something 10s ago reads as a bug, so the
                // pending line expires instead of waiting out the full
                // cooldown.
                pending = evt;
                pendingUntil = Time.unscaledTime + PendingTtlSeconds;
                return;
            }
            Show(evt);
        }

        void Show(TauntEvent evt)
        {
            string line = PickLine(evt);
            if (line == null) return;
            lastLine = line;
            lineLabel.text = line;
            // Size the pill to the wrapped line (header row + text +
            // padding); pivot is top-right, so it grows downward and
            // the top edge stays put under the score pill.
            // preferredHeight can under-report while the root is still
            // inactive, so floor it with a chars-per-line estimate
            // (~30 chars at 23px in the 352px text column).
            float estimated = Mathf.Ceil(line.Length / 30f) * 30f;
            float textHeight = Mathf.Clamp(
                Mathf.Max(lineLabel.preferredHeight, estimated), 30f, 108f);
            panel.sizeDelta = new Vector2(ToastWidth, 52f + textHeight + 16f);
            RectTransform lineRt = lineLabel.rectTransform;
            lineRt.sizeDelta = new Vector2(ToastWidth - 48f, textHeight);
            lineRt.anchoredPosition = new Vector2(ToastWidth * 0.5f,
                -(52f + textHeight * 0.5f));
            uiRoot.SetActive(true);
            showTimer = showSeconds;
            cooldownTimer = cooldownSeconds;
            EnemyAudio.Play(SfxId.WarningTick,
                new Vector3(0f, 6.9f, 0f), 0.35f, 0.65f);
        }

        string PickLine(TauntEvent evt)
        {
            string[] pool;
            switch (evt)
            {
                case TauntEvent.Start: pool = StartLines; break;
                case TauntEvent.PlayerHurt: pool = HurtLines; break;
                case TauntEvent.Combo: pool = ComboLines; break;
                case TauntEvent.CompanionOffline: pool = CompanionOfflineLines; break;
                case TauntEvent.StageUp: pool = StageUpLines; break;
                case TauntEvent.Boss: pool = BossLines; break;
                case TauntEvent.BossPhase: pool = BossPhaseLines; break;
                case TauntEvent.GameOver: pool = GameOverLines; break;
                case TauntEvent.SectorClear: pool = SectorClearLines; break;
                default: return null;
            }
            if (pool.Length == 0) return null;
            string line = pool[Random.Range(0, pool.Length)];
            if (line == lastLine && pool.Length > 1)
                line = pool[(System.Array.IndexOf(pool, line) + 1) % pool.Length];
            return line;
        }

        // ---------- event hooks ----------

        void HandleCompanionOffline(CompanionSide side)
        { Queue(TauntEvent.CompanionOffline); }

        void HandleBossStarted() { Queue(TauntEvent.Boss); }
        void HandleBossPhase(int phase) { Queue(TauntEvent.BossPhase); }
        void HandleBossDefeated() { Queue(TauntEvent.SectorClear); }

        void HandleComboChanged(int streak, int multiplier)
        {
            // Only crow when the multiplier actually steps up to x3+.
            if (multiplier >= 3 && streak % 12 == 1) // step-up streaks: 25, 37
                Queue(TauntEvent.Combo);
        }

        // ---------- polling + popup animation ----------

        void Update()
        {
            float unscaled = Time.unscaledDeltaTime;
            cooldownTimer = Mathf.Max(0f, cooldownTimer - unscaled);
            hurtCooldown = Mathf.Max(0f, hurtCooldown - unscaled);

            PollGameState();
            AnimatePopup(unscaled);

            if (pending.HasValue && Time.unscaledTime > pendingUntil)
                pending = null;   // stale; drop it quietly
            // A queued line may start once the current toast is gone
            // and most of the cooldown has elapsed, so it lands a beat
            // after the previous line instead of a full cooldown later
            // (by which time it would be stale and dropped above).
            if (pending.HasValue && showTimer <= 0f
                && cooldownTimer <= Mathf.Min(2.5f, cooldownSeconds))
            {
                TauntEvent evt = pending.Value;
                pending = null;
                Show(evt);
            }
        }

        void PollGameState()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null) return;

            if (!startFired && gm.Elapsed > 1.2f && !gm.IsGameOver)
            {
                startFired = true;
                lastStage = gm.Stage;
                Queue(TauntEvent.Start);
            }
            if (gm.Stage > lastStage)
            {
                lastStage = gm.Stage;
                Queue(TauntEvent.StageUp);
            }
            if (gm.IsGameOver && !wasGameOver)
            {
                wasGameOver = true;
                Queue(TauntEvent.GameOver);
            }

            PlayerHealth health = EnemyContext.Health;
            if (health != null)
            {
                if (lastHp >= 0 && health.currentHP < lastHp
                    && hurtCooldown <= 0f && !gm.IsGameOver)
                {
                    hurtCooldown = 9f;
                    Queue(TauntEvent.PlayerHurt);
                }
                lastHp = health.currentHP;
            }
        }

        void AnimatePopup(float unscaledDt)
        {
            if (showTimer <= 0f)
            {
                if (uiRoot != null && uiRoot.activeSelf) uiRoot.SetActive(false);
                return;
            }
            showTimer -= unscaledDt;
            float age = showSeconds - showTimer;
            // Slide in from the right edge over 0.25s, hold, fade out
            // over the last 0.5s. Top edge never moves.
            float inT = Mathf.Clamp01(age / 0.25f);
            float outT = Mathf.Clamp01(showTimer / 0.5f);
            float eased = inT * inT * (3f - 2f * inT);
            float x = Mathf.Lerp(ToastRight + 48f, ToastRight, eased);
            panel.anchoredPosition = new Vector2(x, ToastTop);
            if (group != null) group.alpha = Mathf.Min(inT, outT);
        }

        // ---------- UI ----------

        void BuildUI()
        {
            Canvas canvas = BlockFallUI.MakeCanvas("BF_TauntCanvas", 17);
            uiRoot = canvas.gameObject;
            group = uiRoot.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            Vector2 topRight = new Vector2(1f, 1f);
            Vector2 topLeft = new Vector2(0f, 1f);

            // Side toast under the Score/Gears pill. Pivot top-right so
            // anchoredPosition is the pill's top-right corner and the
            // height set in Show() grows downward only.
            Image bg = BlockFallUI.PanelImage(canvas.transform, "TauntPanel",
                new Color(0.09f, 0.08f, 0.11f, 0.88f),
                topRight, new Vector2(ToastRight, ToastTop),
                new Vector2(ToastWidth, 98f));
            bg.raycastTarget = false;
            panel = bg.rectTransform;
            panel.pivot = topRight;
            panel.anchoredPosition = new Vector2(ToastRight, ToastTop);

            // Red eye dot + speaker tag, one header row.
            Image dot = BlockFallUI.PanelImage(bg.transform, "TauntEye",
                new Color(0.90f, 0.16f, 0.12f, 1f),
                topLeft, new Vector2(31f, -27f), new Vector2(14f, 14f));
            dot.raycastTarget = false;

            Text who = BlockFallUI.Label(bg.transform, "TauntWho",
                "OPTIMIZER", 19, new Color(1f, 0.42f, 0.36f),
                topLeft, new Vector2(48f + 80f, -27f),
                new Vector2(160f, 28f), TextAnchor.MiddleLeft);
            who.raycastTarget = false;
            Shadow whoShadow = who.GetComponent<Shadow>();
            if (whoShadow != null) Destroy(whoShadow);

            lineLabel = BlockFallUI.Label(bg.transform, "TauntLine",
                "", 23, BlockFallUI.Cream,
                topLeft, new Vector2(ToastWidth * 0.5f, -67f),
                new Vector2(ToastWidth - 48f, 30f), TextAnchor.UpperLeft);
            lineLabel.raycastTarget = false;
            lineLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            lineLabel.verticalOverflow = VerticalWrapMode.Overflow;
            Shadow lineShadow = lineLabel.GetComponent<Shadow>();
            if (lineShadow != null) Destroy(lineShadow);
        }
    }

    /// <summary>Same gameplay-scene bootstrap as the director, kept
    /// separate so taunts work even if enemy spawns are suppressed.</summary>
    static class TauntBootstrap
    {
        static bool registered;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            if (registered) return;
            registered = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!EnemyBootstrap.IsGameplayScene(scene)) return;
            TauntSystem.Ensure();
        }
    }
}
