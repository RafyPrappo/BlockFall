using BlockFall.Boxes;
using BlockFall.Character;
using BlockFall.Feel;
using BlockFall.Gameplay;
using UnityEngine.UI;
using UnityEngine;

namespace BlockFall.UI
{

    /// <summary>
    /// Minimal in-game HUD, built at runtime. One translucent pill per
    /// cluster, 32px safe margins, tops aligned:
    /// top-left HP (modern rounded health bar: gradient fill, trailing
    /// damage ghost, gloss, faint per-HP ticks, numeric readout) with a
    /// thin dash bar in
    /// the same pill, top-centre stage pill (label + thin progress),
    /// top-right Score/Gears pill (stacked label/value columns, divider
    /// between) with the pause button separate beside it. Combo is a
    /// small pill under the stage pill; co-op status is a small pill
    /// bottom-left stacked above the equipment chips (a quiet hint
    /// until P2 joins, then a full status pill); the carried
    /// pill is a small top-centre pill under combo, only while carrying.
    /// Polls GameManager/PlayerHealth but only touches UI elements when
    /// a value actually changes (cached last values — no per-frame
    /// string allocations or mesh rebuilds). Text labels instead of
    /// glyph icons (heart/star/gear glyphs render as boxes in the
    /// built-in font on some platforms).
    /// Attach to BF_HUD in GameScene (editor setup does this).
    /// </summary>
    public class GameHUD : MonoBehaviour
    {
        // Translucent pill backing shared by every HUD cluster.
        static readonly Color Pill = new Color(0.086f, 0.110f, 0.165f, 0.92f); // #161C2A 92%
        static readonly Color Track = new Color(1f, 1f, 1f, 0.14f);
        // Health-bar gradient stops (fill colour follows the fraction:
        // red when critical, amber mid, green healthy) + bar layers.
        static readonly Color HpFull = new Color(0.30f, 0.95f, 0.45f, 0.96f);
        static readonly Color HpMid = new Color(1f, 0.72f, 0.25f, 0.96f);
        static readonly Color HpCritical = new Color(0.906f, 0.114f, 0.212f, 0.96f); // #E71D36
        static readonly Color HpTrack = new Color(0.04f, 0.06f, 0.09f, 0.88f);
        static readonly Color HpGhost = new Color(1f, 0.72f, 0.60f, 0.85f);
        static readonly Color HpTick = new Color(0.04f, 0.06f, 0.09f, 0.20f);
        static readonly Color DashReady = new Color(0.180f, 0.769f, 0.714f); // #2EC4B6
        static readonly Color DashCharging = new Color(0.35f, 0.55f, 0.72f);

        Image hpFill, hpGhost, hpFlash, hpGlow;
        Image[] hpTicks;
        Text hpNumber;
        float hpDisplayed = 1f, hpGhostFrac = 1f;
        float hpGhostDelay, hpFlashAlpha;
        bool hpBarApplied; // settled frame already painted
        Text scoreText, gearsText, stageText, carriedText, comboText;
        Image stageFill;
        GameObject pausePanel, gameOverPanel;
        Text[] statValues; // game-over stat table, value column
        Button resumeButton, restartButton;
        PlayerHealth health;
        PlayerInteractor interactor;
        PlayerController controller;
        Image dashFill;
        Text dashText;
        Text coopText;
        Image coopPill, coopDot;
        Image carriedAccent;
        GameObject coopRoot, carriedRoot, comboRoot;
        Image comboPill;
        float lastDash01 = -1f;
        bool lastDashReady;
        string lastCoopText;

        // Update-on-change caches (sentinels force first paint).
        int lastScore = int.MinValue, lastGears = int.MinValue;
        int lastStage = int.MinValue, lastHp = int.MinValue;
        int lastMaxHp = int.MinValue;
        float lastStageProgress = -1f;
        BoxType? lastCarried;
        bool carriedShown;
        int lastComboStreak = int.MinValue, lastComboMult = int.MinValue;
        bool comboShown;
        float lastComboAlpha = -1f;

        void Awake() { Build(); }

        void Start()
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player != null)
            {
                health = player.GetComponent<PlayerHealth>();
                interactor = player.GetComponent<PlayerInteractor>();
                controller = player.GetComponent<PlayerController>();
            }
            // Local co-op lives even if editor setup never added it:
            // CoopManager only listens for a P2 join until one happens.
            CoopManager.Ensure();
            RefreshPanels();
        }

        void Update()
        {
            GameManager gm = GameManager.Instance;
            int score = gm != null ? gm.Score : 0;
            if (scoreText != null && score != lastScore)
            { lastScore = score; scoreText.text = score.ToString(); }
            int gears = gm != null ? gm.Gears : 0;
            if (gearsText != null && gears != lastGears)
            { lastGears = gears; gearsText.text = gears.ToString(); }
            int stage = gm != null ? gm.Stage : 1;
            if (stageText != null && stage != lastStage)
            { lastStage = stage; stageText.text = "STAGE " + stage; }
            if (stageFill != null && gm != null)
            {
                float progress = Mathf.Clamp01(gm.StageProgress);
                if (!Mathf.Approximately(progress, lastStageProgress))
                {
                    lastStageProgress = progress;
                    stageFill.rectTransform.anchorMax = new Vector2(progress, 1f);
                }
            }
            UpdateHealthBar();
            if (comboText != null)
            {
                ComboTracker combo = ComboTracker.Instance;
                bool show = combo != null && combo.Streak >= 2;
                if (show != comboShown)
                {
                    comboShown = show;
                    comboRoot.SetActive(show);
                }
                if (show)
                {
                    if (combo.Streak != lastComboStreak
                        || combo.Multiplier != lastComboMult)
                    {
                        lastComboStreak = combo.Streak;
                        lastComboMult = combo.Multiplier;
                        comboText.text = "COMBO " + combo.Streak
                            + (combo.Multiplier > 1 ? "  x" + combo.Multiplier : "");
                    }
                    // Fade pill + text as the combo window drains.
                    float alpha = 0.35f + 0.65f * combo.Window01;
                    if (!Mathf.Approximately(alpha, lastComboAlpha))
                    {
                        lastComboAlpha = alpha;
                        Color c = comboText.color;
                        c.a = alpha;
                        comboText.color = c;
                        Color p = Pill;
                        p.a = Pill.a * alpha;
                        comboPill.color = p;
                    }
                }
            }
            if (dashFill != null && controller != null)
            {
                float dash01 = controller.DashCooldown01;
                if (Mathf.Abs(dash01 - lastDash01) > 0.01f)
                {
                    lastDash01 = dash01;
                    dashFill.rectTransform.anchorMax = new Vector2(dash01, 1f);
                }
                bool ready = dash01 >= 0.999f;
                if (ready != lastDashReady)
                {
                    lastDashReady = ready;
                    dashFill.color = ready ? DashReady : DashCharging;
                    if (dashText != null)
                        dashText.color = ready ? DashReady : BlockFallUI.Dim;
                }
            }
            if (coopText != null)
            {
                CoopManager coop = CoopManager.Instance;
                string text = coop != null ? coop.HudText : "";
                if (text != lastCoopText)
                {
                    lastCoopText = text;
                    // Before P2 joins this is only a hint: quiet,
                    // small, mixed-case. Once joined it becomes a
                    // real status pill (see ApplyCoopStyle).
                    bool joined = text.StartsWith("P2 -");
                    coopText.text = joined ? text : "";
                    ApplyCoopStyle(joined);
                    // No P2-join hint pill; show only once P2 is in.
                    coopRoot.SetActive(joined);
                }
            }
            if (carriedText != null)
            {
                bool carrying = interactor != null && interactor.IsCarrying;
                BoxType? carried = carrying ? interactor.CarriedType : null;
                if (carrying != carriedShown || carried != lastCarried)
                {
                    carriedShown = carrying;
                    lastCarried = carried;
                    if (carrying)
                    {
                        BoxTypeData d = BoxTypes.Get(carried.Value);
                        // Elemental danger in the same hint line, from
                        // the box's own catch effect (BoxTypes data):
                        // the player learns why to hurry, not just where.
                        string danger;
                        switch (d.catchEffect)
                        {
                            case CatchEffect.BurnOverTime:
                                danger = "  ·  BURNS!"; break;
                            case CatchEffect.Slow:
                                danger = "  ·  SLOWS"; break;
                            case CatchEffect.DamageAndSlow:
                                danger = "  ·  HURTS"; break;
                            case CatchEffect.Disrupt:
                                danger = "  ·  DISRUPTS"; break;
                            case CatchEffect.Stun:
                                danger = "  ·  STUNS"; break;
                            default:
                                danger = ""; break;
                        }
                        carriedText.text = d.displayName.ToUpper()
                            + (d.isHazard ? "  ->  BOLTS" : "  ->  RUSTY")
                            + danger;
                        if (carriedAccent != null)
                            carriedAccent.color = d.isHazard
                                ? new Color(1f, 0.42f, 0.32f)
                                : BlockFallUI.Accent;
                    }
                    carriedRoot.SetActive(carrying);
                }
            }
        }

        // Modern health bar: the fill eases to the new fraction, a pale
        // "damage ghost" lingers where HP was then drains after it, a
        // white flash marks the hit, and the fill pulses when critical.
        // Only touches UI while something is actually animating (or the
        // low-HP pulse is running) — idle frames cost one comparison.
        void UpdateHealthBar()
        {
            if (hpFill == null || health == null) return;
            int hp = health.currentHP;
            int maxHp = Mathf.Max(1, health.maxHP);
            float target = Mathf.Clamp01(hp / (float)maxHp);
            if (hp != lastHp || maxHp != lastMaxHp)
            {
                bool hurt = lastHp != int.MinValue && hp < lastHp;
                hpBarApplied = false;
                lastHp = hp;
                lastMaxHp = maxHp;
                if (hurt)
                {
                    hpFlashAlpha = 0.55f;
                    hpGhostDelay = 0.35f; // ghost holds, then drains
                }
                else
                {
                    // Heal / max-HP gain: ghost never trails below fill.
                    hpGhostFrac = Mathf.Max(hpGhostFrac, target);
                }
                if (hpNumber != null)
                {
                    hpNumber.text = hp + "/" + maxHp;
                    hpNumber.color = target <= 0.3f
                        ? HpCritical : BlockFallUI.Cream;
                }
                RefreshHpTicks(maxHp);
            }
            float dt = Time.unscaledDeltaTime;
            hpDisplayed = Mathf.Lerp(hpDisplayed, target,
                                     1f - Mathf.Exp(-10f * dt));
            if (Mathf.Abs(hpDisplayed - target) < 0.001f)
                hpDisplayed = target;
            if (hpGhostDelay > 0f) hpGhostDelay -= dt;
            else hpGhostFrac = Mathf.MoveTowards(hpGhostFrac, target,
                                                 dt * 0.35f);
            if (hpFlashAlpha > 0f)
                hpFlashAlpha = Mathf.Max(0f, hpFlashAlpha - dt * 2.2f);
            bool critical = hp > 0 && target <= 0.3f;
            bool settled = !critical && hpDisplayed == target
                && hpGhostFrac == target && hpFlashAlpha <= 0f;
            if (settled && hpBarApplied)
                return; // settled and painted: nothing to repaint
            hpBarApplied = settled;
            float pulse = critical
                ? 0.78f + 0.22f * Mathf.Sin(Time.unscaledTime * 6f)
                : 1f;
            Color fill = HpColor(hpDisplayed);
            fill.a *= pulse;
            hpFill.color = fill;
            hpFill.rectTransform.anchorMax =
                new Vector2(Mathf.Max(0f, hpDisplayed), 1f);
            hpGhost.rectTransform.anchorMax =
                new Vector2(Mathf.Max(0f, hpGhostFrac), 1f);
            Color glow = HpColor(target);
            glow.a = 0.16f * pulse;
            hpGlow.color = glow;
            hpFlash.color = new Color(1f, 1f, 1f, hpFlashAlpha);
        }

        static Color HpColor(float frac)
        {
            return frac >= 0.5f
                ? Color.Lerp(HpMid, HpFull, (frac - 0.5f) * 2f)
                : Color.Lerp(HpCritical, HpMid, frac * 2f);
        }

        // Faint divider per HP point (pool of 24 covers max-HP upgrades;
        // repositioned whenever max HP changes).
        void RefreshHpTicks(int maxHp)
        {
            if (hpTicks == null) return;
            for (int i = 0; i < hpTicks.Length; i++)
            {
                bool show = i < maxHp - 1;
                hpTicks[i].gameObject.SetActive(show);
                if (!show) continue;
                RectTransform rt = hpTicks[i].rectTransform;
                float x = (i + 1) / (float)maxHp;
                rt.anchorMin = new Vector2(x, 0.5f);
                rt.anchorMax = new Vector2(x, 0.5f);
                rt.anchoredPosition = Vector2.zero;
            }
        }

        public void RefreshPanels()
        {
            GameManager gm = GameManager.Instance;
            bool paused = gm != null && gm.IsPaused;
            bool over = gm != null && gm.IsGameOver;
            if (pausePanel != null) pausePanel.SetActive(paused && !over);
            if (gameOverPanel != null) gameOverPanel.SetActive(over);
            if (over && statValues != null && gm != null)
            {
                // Full run stats snapshot from FeelDirector (captured in
                // GameManager.GameOver before this refresh); fall back to
                // a live capture if the panel is shown some other way.
                FeelDirector director = FeelDirector.Instance;
                RunStats stats = director != null && director.HasStats
                    ? director.LastStats
                    : FeelDirector.Ensure().CaptureStats();
                int total = Mathf.FloorToInt(stats.TimeSeconds);
                string[] values =
                {
                    stats.Score.ToString(), stats.Gears.ToString(),
                    stats.Stage.ToString(),
                    (total / 60) + ":" + (total % 60).ToString("00"),
                    stats.Deliveries.ToString(), stats.BestCombo.ToString(),
                    stats.Catches.ToString(), stats.Headbutts.ToString(),
                    stats.NearMisses.ToString(),
                };
                for (int i = 0; i < statValues.Length; i++)
                    statValues[i].text = values[i];
            }
            if (over) BlockFallUI.SelectFirst(restartButton);
            else if (paused) BlockFallUI.SelectFirst(resumeButton);
        }

        // ---------- small building helpers (existing BlockFallUI only) ----------

        // Translucent rounded pill; never blocks clicks.
        static Image MakePill(Transform parent, string name, Vector2 anchor,
            Vector2 pos, Vector2 size)
        {
            Image pill = BlockFallUI.PanelImage(parent, name, Pill, anchor, pos, size);
            pill.raycastTarget = false;
            return pill;
        }

        // Plain rectangle (no sprite): the rounded sprite at segment
        // sizes is what turned the old HP boxes into ovals.
        static Image MakeRect(Transform parent, string name, Color color,
            Vector2 anchor, Vector2 pos, Vector2 size)
        {
            RectTransform rt = BlockFallUI.Rect(parent, name, anchor, anchor, pos, size);
            Image img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        // Thin progress bar: track rect + fill rect anchored 0..value.
        static Image MakeBar(Transform parent, string name, Vector2 anchor,
            Vector2 pos, Vector2 size, Color fillColor)
        {
            Image track = MakeRect(parent, name + "Track", Track, anchor, pos, size);
            RectTransform fillRt = BlockFallUI.Rect(track.transform, name + "Fill",
                Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero);
            Image fill = fillRt.gameObject.AddComponent<Image>();
            fill.color = fillColor;
            fill.raycastTarget = false;
            return fill;
        }

        // Full-bleed layer inside the health-bar track; width is driven
        // by anchorMax.x (0..1), the track Mask rounds the corners.
        static Image MakeBarLayer(Transform parent, string name, Color color)
        {
            RectTransform rt = BlockFallUI.Rect(parent, name,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Image img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        static Text MakeLabel(Transform parent, string name, string text,
            int fontSize, Color color, Vector2 anchor, Vector2 pos, Vector2 size,
            TextAnchor align = TextAnchor.MiddleCenter)
        {
            Text label = BlockFallUI.Label(parent, name, text, fontSize, color,
                anchor, pos, size, align);
            label.raycastTarget = false;
            // The factory shadow muddies small HUD text; keep it only
            // on the big card titles, which use Label directly.
            Shadow shadow = label.GetComponent<Shadow>();
            if (shadow != null) Object.Destroy(shadow);
            return label;
        }

        void Build()
        {
            Canvas canvas = BlockFallUI.MakeCanvas("BF_HUDCanvas", 15);
            Transform root = canvas.transform;
            Vector2 tl = new Vector2(0f, 1f), tr = new Vector2(1f, 1f),
                    tc = new Vector2(0.5f, 1f), centre = new Vector2(0.5f, 0.5f),
                    bl = new Vector2(0f, 0f);
            // All top pills share a 32px top margin. Positions below are
            // pill centres (default pivot), children are pill-local.

            // --- HP + dash, one pill top-left (356x80) ---
            Image hpPill = MakePill(root, "HpPill", tl,
                new Vector2(210f, -72f), new Vector2(356f, 80f));
            MakeLabel(hpPill.transform, "HpLabel", "HP", 22,
                new Color(1f, 0.45f, 0.45f), centre,
                new Vector2(-138f, 15f), new Vector2(48f, 32f));
            // Rounded health bar, same footprint the old segments had
            // (260x18, right edge aligned with the dash bar below):
            // soft glow -> dark track (Mask clips every layer to the
            // rounded shape) -> damage ghost -> gradient fill with a
            // gloss strip -> hit flash -> per-HP ticks -> numeric.
            hpGlow = BlockFallUI.PanelImage(hpPill.transform, "HpBarGlow",
                new Color(0.30f, 0.95f, 0.45f, 0.16f), centre,
                new Vector2(28f, 15f), new Vector2(268f, 26f));
            hpGlow.raycastTarget = false;
            Image hpTrack = BlockFallUI.PanelImage(hpPill.transform,
                "HpBarTrack", HpTrack, centre,
                new Vector2(28f, 15f), new Vector2(260f, 18f));
            hpTrack.raycastTarget = false;
            Mask hpMask = hpTrack.gameObject.AddComponent<Mask>();
            hpMask.showMaskGraphic = true;
            hpGhost = MakeBarLayer(hpTrack.transform, "HpGhost", HpGhost);
            hpFill = MakeBarLayer(hpTrack.transform, "HpFill", HpFull);
            // Gloss: top-half sheen riding on the fill, so it shrinks
            // with the fill instead of floating over the empty track.
            RectTransform glossRt = BlockFallUI.Rect(hpFill.transform,
                "HpGloss", new Vector2(0f, 0.52f), Vector2.one,
                Vector2.zero, Vector2.zero);
            Image gloss = glossRt.gameObject.AddComponent<Image>();
            gloss.color = new Color(1f, 1f, 1f, 0.16f);
            gloss.raycastTarget = false;
            hpFlash = MakeBarLayer(hpTrack.transform, "HpFlash",
                new Color(1f, 1f, 1f, 0f));
            hpTicks = new Image[24];
            for (int i = 0; i < hpTicks.Length; i++)
                hpTicks[i] = MakeRect(hpTrack.transform, "HpTick" + i,
                    HpTick, centre, Vector2.zero, new Vector2(2f, 18f));
            hpNumber = MakeLabel(hpTrack.transform, "HpNumber", "10/10",
                15, BlockFallUI.Cream, new Vector2(1f, 0.5f),
                new Vector2(-7f, 0f), new Vector2(64f, 20f),
                TextAnchor.MiddleRight);

            // --- Top-right zone: stage/shift + dash (288x68) ---
            Image stagePill = MakePill(root, "StagePill", tr,
                new Vector2(-280f, -150f), new Vector2(336f, 68f));
            stageText = MakeLabel(stagePill.transform, "StageText", "STAGE 1",
                25, BlockFallUI.Cream, centre, new Vector2(0f, 14f),
                new Vector2(240f, 34f));
            stageFill = MakeBar(stagePill.transform, "StageBar", centre,
                new Vector2(-28f, -18f), new Vector2(200f, 6f),
                BlockFallUI.Accent);
            dashText = MakeLabel(stagePill.transform, "DashLabel", "DASH", 15,
                DashReady, centre, new Vector2(118f, -18f),
                new Vector2(64f, 24f));
            dashFill = MakeBar(stagePill.transform, "DashBar", centre,
                new Vector2(118f, -28f), new Vector2(64f, 5f), DashReady);
            dashFill.rectTransform.anchorMax = new Vector2(1f, 1f);

            // Combo pill, small, directly under the stage pill.
            comboPill = MakePill(root, "ComboPill", tl,
                new Vector2(210f, -150f), new Vector2(356f, 38f));
            comboRoot = comboPill.gameObject;
            comboText = MakeLabel(comboPill.transform, "ComboText", "", 24,
                new Color(1f, 0.85f, 0.25f), centre, Vector2.zero,
                new Vector2(324f, 34f));
            comboRoot.SetActive(false);

            // --- Score / Gears pill top-right (336x68), two columns ---
            // Right edge at -112: 16px clear of the pause button.
            Image scorePill = MakePill(root, "ScorePill", tr,
                new Vector2(-280f, -66f), new Vector2(336f, 68f));
            MakeLabel(hpPill.transform, "ScoreLabel", "SCORE", 17,
                BlockFallUI.Accent, centre,
                new Vector2(-118f, -19f), new Vector2(90f, 26f));
            scoreText = MakeLabel(hpPill.transform, "ScoreText", "0", 28,
                BlockFallUI.Cream, centre, new Vector2(28f, -19f),
                new Vector2(240f, 34f), TextAnchor.MiddleLeft);
            MakeLabel(scorePill.transform, "GearsLabel", "GEARS", 17,
                BlockFallUI.AccentBlue, centre, new Vector2(0f, 17f),
                new Vector2(140f, 26f));
            gearsText = MakeLabel(scorePill.transform, "GearsText", "0", 31,
                BlockFallUI.Cream, centre, new Vector2(0f, -14f),
                new Vector2(152f, 38f));

            // Pause button, separate, same height/top as the pills.
            BlockFallUI.ChunkyButton(root, "PauseButton", "II", tr,
                new Vector2(-66f, -66f), new Vector2(68f, 68f),
                BlockFallUI.Secondary,
                () => { if (GameManager.Instance != null) GameManager.Instance.TogglePause(); },
                28);

            // --- Co-op hint/status bottom-left corner (equipment
            // chips moved under HP, corner is free). ---
            coopPill = MakePill(root, "CoopPill", bl,
                new Vector2(212f, 49f), new Vector2(360f, 34f));
            coopRoot = coopPill.gameObject;
            coopDot = BlockFallUI.PanelImage(coopPill.transform, "CoopDot",
                new Color(0.55f, 0.95f, 1f, 0.45f), centre,
                new Vector2(-162f, 0f), new Vector2(10f, 10f));
            coopDot.raycastTarget = false;
            coopText = MakeLabel(coopPill.transform, "CoopText", "", 16,
                new Color(0.62f, 0.82f, 0.88f, 0.62f), centre,
                new Vector2(12f, 0f), new Vector2(320f, 30f),
                TextAnchor.MiddleCenter);
            ApplyCoopStyle(false);
            coopRoot.SetActive(false);

            // --- Carried pill: small, top-centre under combo pill ---
            // Never over the play zone / floor where boxes land.
            Image carriedPill = MakePill(root, "CarriedPill", tc,
                new Vector2(0f, -66f), new Vector2(420f, 34f)); // 22% width stamp
            carriedRoot = carriedPill.gameObject;
            carriedAccent = MakeRect(carriedPill.transform, "CarriedAccent",
                BlockFallUI.Accent, centre, new Vector2(0f, 15f),
                new Vector2(320f, 3f));
            carriedText = MakeLabel(carriedPill.transform, "CarriedText", "",
                17, BlockFallUI.Cream, centre, new Vector2(0f, -1f),
                new Vector2(340f, 30f));
            carriedRoot.SetActive(false);

            pausePanel = BuildPanel(root, "BF_PausePanel", "PAUSED", centre, out resumeButton);
            gameOverPanel = BuildGameOver(root, centre);
            pausePanel.SetActive(false);
            gameOverPanel.SetActive(false);
        }

        // Join hint: small, translucent, dim — discoverable, never
        // competing with the chips below it. Joined: full-strength
        // status pill, wider for companion name/HP/carrying.
        void ApplyCoopStyle(bool joined)
        {
            if (coopPill == null || coopText == null) return;
            RectTransform pillRt = coopPill.rectTransform;
            pillRt.anchoredPosition = joined
                ? new Vector2(262f, 135f) : new Vector2(212f, 131f);
            pillRt.sizeDelta = joined
                ? new Vector2(460f, 42f) : new Vector2(360f, 34f);
            Color pill = Pill;
            pill.a = joined ? Pill.a : Pill.a * 0.45f;
            coopPill.color = pill;
            if (coopDot != null)
            {
                coopDot.rectTransform.anchoredPosition =
                    new Vector2(joined ? -212f : -162f, 0f);
                coopDot.color = new Color(0.55f, 0.95f, 1f,
                    joined ? 0.95f : 0.45f);
            }
            coopText.fontSize = joined ? 19 : 16;
            coopText.color = joined
                ? new Color(0.55f, 0.95f, 1f)
                : new Color(0.62f, 0.82f, 0.88f, 0.62f);
            coopText.alignment = joined
                ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            RectTransform textRt = coopText.rectTransform;
            textRt.anchoredPosition = new Vector2(joined ? 16f : 12f, 0f);
            textRt.sizeDelta = joined
                ? new Vector2(404f, 36f) : new Vector2(320f, 30f);
        }

        // Full-screen dim that stretches with the canvas (a fixed
        // 1920x1080 rect leaves bare edges on wider aspects).
        static void MakeDim(Transform parent, Color color)
        {
            RectTransform rt = BlockFallUI.Rect(parent, "Dim",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Image dim = rt.gameObject.AddComponent<Image>();
            dim.color = color;
            dim.raycastTarget = true;
        }

        // Pause and game-over cards share one grid: 680 wide,
        // 440x52 buttons with 12px gaps.
        GameObject BuildPanel(Transform root, string name, string title,
            Vector2 centre, out Button firstButton)
        {
            GameObject panel = new GameObject(name);
            panel.transform.SetParent(root, false);
            RectTransform rt = panel.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            MakeDim(panel.transform, new Color(0.04f, 0.06f, 0.09f, 0.72f));
            BlockFallUI.Card(panel.transform, "Card",
                centre, Vector2.zero, new Vector2(680f, 340f));
            BlockFallUI.Label(panel.transform, "Title", title, 54, BlockFallUI.Cream,
                centre, new Vector2(0f, 106f), new Vector2(600f, 64f));
            firstButton = BlockFallUI.ChunkyButton(panel.transform, "ResumeButton",
                "RESUME", centre, new Vector2(0f, 12f), new Vector2(440f, 52f),
                BlockFallUI.Accent,
                () => { if (GameManager.Instance != null) GameManager.Instance.SetPaused(false); }, 38);
            Button restartBtn = BlockFallUI.SecondaryButton(panel.transform, "RestartButton", "RESTART",
                centre, new Vector2(0f, -44f), new Vector2(440f, 76f),
                () => { if (GameManager.Instance != null) GameManager.Instance.Restart(); }, 38);
            Button menuBtn = BlockFallUI.SecondaryButton(panel.transform, "MenuButton", "MAIN MENU",
                centre, new Vector2(0f, -136f), new Vector2(440f, 76f),
                () => { if (GameManager.Instance != null) GameManager.Instance.GoToMenu(); }, 38);
            BlockFallUI.WireVertical(firstButton, restartBtn, menuBtn);
            return panel;
        }

        GameObject BuildGameOver(Transform root, Vector2 centre)
        {
            GameObject panel = new GameObject("BF_GameOverPanel");
            panel.transform.SetParent(root, false);
            RectTransform rt = panel.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            MakeDim(panel.transform, new Color(0.10f, 0.04f, 0.05f, 0.78f));
            // Flat card, no red accent line. Grid (card 680x668):
            // title 270, sub 212, stat table centre 6 (616x336),
            // buttons 52 high / 12 gap at -212 / -276, 32 margins.
            BlockFallUI.Card(panel.transform, "Card",
                centre, Vector2.zero, new Vector2(680f, 668f));
            BlockFallUI.Label(panel.transform, "Title", "SHIFT OVER", 60,
                new Color(1f, 0.45f, 0.40f), centre, new Vector2(0f, 270f),
                new Vector2(600f, 64f));
            MakeLabel(panel.transform, "Sub", "The Optimizer wins this round.",
                28, BlockFallUI.Dim, centre, new Vector2(0f, 212f),
                new Vector2(600f, 36f));

            // Two-column stat table: #101521 ground, 24px padding,
            // 32px rows, labels #8B9BB4 left, values #F7F9FC right.
            Image table = BlockFallUI.PanelImage(panel.transform, "StatTable",
                BlockFallUI.StatBg, centre, new Vector2(0f, 6f),
                new Vector2(616f, 336f));
            table.raycastTarget = false;
            string[] statLabels =
            {
                "Score", "Gears", "Stage reached", "Survived",
                "Deliveries", "Best combo", "Catches", "Headbutts",
                "Near misses",
            };
            statValues = new Text[statLabels.Length];
            for (int i = 0; i < statLabels.Length; i++)
            {
                // Table-local: first row centre 128 (24 pad + 16),
                // 32px pitch; columns inset 24px from table edges.
                float rowY = 128f - i * 32f;
                if (i > 0)
                {
                    Image divider = MakeRect(table.transform,
                        "StatDivider" + i, BlockFallUI.Secondary, centre,
                        new Vector2(0f, rowY + 16f), new Vector2(568f, 1f));
                    divider.raycastTarget = false;
                }
                MakeLabel(table.transform, "StatLabel" + i, statLabels[i],
                    24, BlockFallUI.Dim, centre, new Vector2(-104f, rowY),
                    new Vector2(360f, 32f), TextAnchor.MiddleLeft);
                statValues[i] = MakeLabel(table.transform, "StatValue" + i,
                    "-", 24, BlockFallUI.Cream, centre,
                    new Vector2(184f, rowY), new Vector2(200f, 32f),
                    TextAnchor.MiddleRight);
            }

            restartButton = BlockFallUI.ChunkyButton(panel.transform, "RestartButton",
                "RETRY SHIFT", centre, new Vector2(0f, -212f), new Vector2(440f, 52f),
                BlockFallUI.Accent,
                () => { if (GameManager.Instance != null) GameManager.Instance.Restart(); }, 38);
            Button menuBtn = BlockFallUI.SecondaryButton(panel.transform, "MenuButton", "MAIN MENU",
                centre, new Vector2(0f, -276f), new Vector2(440f, 52f),
                () => { if (GameManager.Instance != null) GameManager.Instance.GoToMenu(); }, 38);
            BlockFallUI.WireVertical(restartButton, menuBtn);
            return panel;
        }
    }
}
