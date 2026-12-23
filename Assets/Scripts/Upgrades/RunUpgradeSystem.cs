using System;
using System.Collections.Generic;
using BlockFall.Audio;
using BlockFall.Gameplay;
using BlockFall.UI;
using UnityEngine;
using UnityEngine.UI;

namespace BlockFall.Upgrades
{
    public enum RunUpgradeRarity { Common, Rare, Epic }

    /// <summary>One temporary per-run upgrade offered on stage up.
    /// Effects stack and last until the scene reloads.</summary>
    public sealed class RunUpgradeDef
    {
        public readonly string id;
        public readonly string displayName;
        public readonly string description;
        public readonly RunUpgradeRarity rarity;
        public readonly bool excludeAtFullHp;
        public readonly Action<UpgradeApplier> apply;

        public RunUpgradeDef(string id, string displayName, string description,
                             RunUpgradeRarity rarity, bool excludeAtFullHp,
                             Action<UpgradeApplier> apply)
        {
            this.id = id;
            this.displayName = displayName;
            this.description = description;
            this.rarity = rarity;
            this.excludeAtFullHp = excludeAtFullHp;
            this.apply = apply;
        }
    }

    /// <summary>
    /// Per-run stage-up choices: when the stage rises (polled from
    /// GameManager — it has no stage event), after the stage-up
    /// slow-mo moment the game pauses and offers 1-of-3 random run
    /// upgrades by rarity (Common 62% / Rare 30% / Epic 8% per slot,
    /// no duplicates in one offer, heals not offered at full HP).
    /// Picking applies through UpgradeApplier and resumes. Crossing
    /// two stages at once queues two choices back to back.
    ///
    /// The pause goes through GameManager.SetPaused so every system
    /// that checks IsPaused behaves; the HUD pause panel it triggers
    /// is hidden underneath and the pre-choice pause state is
    /// restored afterwards. Esc during the choice re-pauses instead
    /// of unpausing behind the modal.
    /// </summary>
    public class RunUpgradeSystem : MonoBehaviour
    {
        public static RunUpgradeSystem Instance { get; private set; }

        /// <summary>Fired with the picked upgrade id.</summary>
        public static event Action<string> OnRunUpgradePicked;

        public bool IsChoosing { get { return showing; } }

        static readonly RunUpgradeDef[] Pool =
        {
            // Common
            new RunUpgradeDef("swift_boots", "SWIFT BOOTS",
                "+8% move speed for this run.",
                RunUpgradeRarity.Common, false,
                a => a.AddRunSpeedBonus(0.08f)),
            new RunUpgradeDef("wide_gloves", "WIDE GLOVES",
                "Catch reach +0.25 for this run.",
                RunUpgradeRarity.Common, false,
                a => a.AddRunCatchReach(0.25f)),
            new RunUpgradeDef("score_charm", "SCORE CHARM",
                "+10% Score for this run.",
                RunUpgradeRarity.Common, false,
                a => a.AddRunScoreBonus(0.10f)),
            new RunUpgradeDef("patch_up", "PATCH UP",
                "Heal 3 HP now.",
                RunUpgradeRarity.Common, true,
                a => a.HealRun(3)),
            new RunUpgradeDef("combo_grease", "COMBO GREASE",
                "Combo window +1.5s for this run.",
                RunUpgradeRarity.Common, false,
                a => a.AddRunComboWindow(1.5f)),
            // Rare
            new RunUpgradeDef("adrenaline", "ADRENALINE",
                "+16% move speed for this run.",
                RunUpgradeRarity.Rare, false,
                a => a.AddRunSpeedBonus(0.16f)),
            new RunUpgradeDef("magnet_hands", "MAGNET HANDS",
                "Catch reach +0.50 for this run.",
                RunUpgradeRarity.Rare, false,
                a => a.AddRunCatchReach(0.50f)),
            new RunUpgradeDef("golden_touch", "GOLDEN TOUCH",
                "+25% Score for this run.",
                RunUpgradeRarity.Rare, false,
                a => a.AddRunScoreBonus(0.25f)),
            new RunUpgradeDef("full_patch", "FULL PATCH",
                "Heal 6 HP now.",
                RunUpgradeRarity.Rare, true,
                a => a.HealRun(6)),
            new RunUpgradeDef("spare_hat", "SPARE HAT",
                "+1 shield charge: blocks a damaging box.",
                RunUpgradeRarity.Rare, false,
                a => a.AddRunShieldCharge()),
            new RunUpgradeDef("combo_keeper_run", "COMBO KEEPER",
                "Combo window +3s for this run.",
                RunUpgradeRarity.Rare, false,
                a => a.AddRunComboWindow(3f)),
            // Epic
            new RunUpgradeDef("second_wind", "SECOND WIND",
                "Heal 4 HP and gain a shield charge.",
                RunUpgradeRarity.Epic, false,
                a => { a.HealRun(4); a.AddRunShieldCharge(); }),
            new RunUpgradeDef("overdrive", "OVERDRIVE",
                "+24% move speed and catch reach +0.30.",
                RunUpgradeRarity.Epic, false,
                a => { a.AddRunSpeedBonus(0.24f); a.AddRunCatchReach(0.30f); }),
        };

        public static IReadOnlyList<RunUpgradeDef> All { get { return Pool; } }

        GameManager trackedGm;
        int lastStage = -1;
        int pendingChoices;
        float showTimer;
        bool showing;
        bool wasPaused;

        GameObject root;
        Text titleText;
        readonly List<Button> cardButtons = new List<Button>();
        readonly List<Text> cardRarity = new List<Text>();
        readonly List<Text> cardName = new List<Text>();
        readonly List<Text> cardDesc = new List<Text>();
        readonly List<Image> cardImages = new List<Image>();
        RunUpgradeDef[] offer = new RunUpgradeDef[3];

        public static RunUpgradeSystem Ensure()
        {
            if (Instance != null) return Instance;
            RunUpgradeSystem found = FindFirstObjectByType<RunUpgradeSystem>();
            if (found != null) return found;
            GameObject go = new GameObject("BF_RunUpgradeSystem");
            return go.AddComponent<RunUpgradeSystem>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Force a choice offer (e.g. between sectors),
        /// independent of stage ups.</summary>
        public void QueueChoice()
        {
            pendingChoices++;
            if (showTimer <= 0f) showTimer = 0.1f;
        }

        void Update()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null) return;

            if (trackedGm != gm)
            {
                trackedGm = gm;
                lastStage = gm.Stage; // baseline: no choice for stage 1
                pendingChoices = 0;
            }

            if (gm.Stage > lastStage)
            {
                pendingChoices += gm.Stage - lastStage;
                lastStage = gm.Stage;
                // Let the stage-up slow-mo/banner land first.
                if (!showing && showTimer <= 0f) showTimer = 1.0f;
            }

            if (gm.IsGameOver)
            {
                pendingChoices = 0;
                if (showing) CloseChoice(restorePause: false);
                return;
            }

            if (showing)
            {
                // Esc toggles GameManager pause behind the modal;
                // the choice is mandatory, so re-pause.
                if (!gm.IsPaused)
                {
                    gm.SetPaused(true);
                    HideHudPausePanel();
                    if (cardButtons.Count > 0)
                        BlockFallUI.SelectFirst(cardButtons[0]);
                }
                return;
            }

            if (pendingChoices > 0)
            {
                showTimer -= Time.unscaledDeltaTime;
                if (showTimer <= 0f) OpenChoice(gm);
            }
        }

        // ---------- offer ----------

        void OpenChoice(GameManager gm)
        {
            pendingChoices = Mathf.Max(0, pendingChoices - 1);
            offer = RollOffer();
            if (root == null) Build();
            titleText.text = "STAGE " + gm.Stage + " — CHOOSE ONE";
            for (int i = 0; i < 3; i++)
            {
                cardRarity[i].text = offer[i].rarity.ToString().ToUpper();
                cardRarity[i].color = RarityColor(offer[i].rarity);
                cardName[i].text = offer[i].displayName;
                cardDesc[i].text = offer[i].description;
                cardImages[i].color = RarityCardColor(offer[i].rarity);
            }
            wasPaused = gm.IsPaused;
            gm.SetPaused(true);
            HideHudPausePanel();
            root.SetActive(true);
            showing = true;
            BlockFallUI.SelectFirst(cardButtons[0]);
        }

        void Pick(int index)
        {
            if (!showing || index < 0 || index >= offer.Length) return;
            RunUpgradeDef picked = offer[index];
            UpgradeApplier applier = UpgradeApplier.Ensure();
            if (picked != null && picked.apply != null) picked.apply(applier);
            AudioManager.Sfx(SfxId.CompanionHappy, 0.8f, 1.2f);
            if (OnRunUpgradePicked != null && picked != null)
                OnRunUpgradePicked(picked.id);

            GameManager gm = GameManager.Instance;
            if (pendingChoices > 0 && gm != null && !gm.IsGameOver)
            {
                // Back-to-back choice: stay paused, roll a fresh
                // offer, but keep the ORIGINAL pre-choice pause state
                // (OpenChoice would read our own pause as the user's).
                bool restoreTo = wasPaused;
                showing = false;
                root.SetActive(false);
                OpenChoice(gm);
                wasPaused = restoreTo;
                return;
            }
            CloseChoice(restorePause: true);
        }

        void CloseChoice(bool restorePause)
        {
            showing = false;
            if (root != null) root.SetActive(false);
            if (!restorePause) return;
            GameManager gm = GameManager.Instance;
            if (gm != null && !gm.IsGameOver)
                gm.SetPaused(wasPaused);
        }

        static void HideHudPausePanel()
        {
            GameObject panel = GameObject.Find("BF_PausePanel");
            if (panel != null) panel.SetActive(false);
        }

        RunUpgradeDef[] RollOffer()
        {
            bool fullHp = UpgradeApplier.Ensure().IsPlayerFullHp;
            List<RunUpgradeDef> available = new List<RunUpgradeDef>();
            for (int i = 0; i < Pool.Length; i++)
                if (!fullHp || !Pool[i].excludeAtFullHp)
                    available.Add(Pool[i]);

            RunUpgradeDef[] result = new RunUpgradeDef[3];
            for (int slot = 0; slot < 3; slot++)
            {
                RunUpgradeRarity rarity = RollRarity();
                RunUpgradeDef pick = TakeRandom(available, rarity)
                                 ?? TakeRandom(available, null);
                result[slot] = pick;
            }
            return result;
        }

        static RunUpgradeRarity RollRarity()
        {
            float roll = UnityEngine.Random.value;
            if (roll < 0.08f) return RunUpgradeRarity.Epic;
            if (roll < 0.38f) return RunUpgradeRarity.Rare;
            return RunUpgradeRarity.Common;
        }

        static RunUpgradeDef TakeRandom(List<RunUpgradeDef> available,
                                        RunUpgradeRarity? rarity)
        {
            List<RunUpgradeDef> matches = new List<RunUpgradeDef>();
            for (int i = 0; i < available.Count; i++)
                if (rarity == null || available[i].rarity == rarity.Value)
                    matches.Add(available[i]);
            if (matches.Count == 0) return null;
            RunUpgradeDef pick = matches[UnityEngine.Random.Range(0, matches.Count)];
            available.Remove(pick);
            return pick;
        }

        static Color RarityColor(RunUpgradeRarity rarity)
        {
            switch (rarity)
            {
                case RunUpgradeRarity.Epic: return new Color(0.85f, 0.45f, 1f);
                case RunUpgradeRarity.Rare: return BlockFallUI.AccentBlue;
                default: return BlockFallUI.Dim;
            }
        }

        static Color RarityCardColor(RunUpgradeRarity rarity)
        {
            switch (rarity)
            {
                case RunUpgradeRarity.Epic:
                    return new Color(0.30f, 0.18f, 0.42f, 0.98f);
                case RunUpgradeRarity.Rare:
                    return new Color(0.16f, 0.28f, 0.44f, 0.98f);
                default:
                    return new Color(0.18f, 0.23f, 0.32f, 0.98f);
            }
        }

        // ---------- build ----------

        void Build()
        {
            Canvas canvas = BlockFallUI.MakeCanvas("BF_RunChoiceCanvas", 28);
            root = canvas.gameObject;
            Transform parent = canvas.transform;
            Vector2 centre = new Vector2(0.5f, 0.5f);

            Image dim = BlockFallUI.PanelImage(parent, "Dim",
                new Color(0.04f, 0.06f, 0.09f, 0.72f), centre, Vector2.zero,
                new Vector2(1920f, 1080f));
            dim.raycastTarget = true;

            titleText = BlockFallUI.Label(parent, "Title", "CHOOSE ONE", 64,
                BlockFallUI.Cream, centre, new Vector2(0f, 385f),
                new Vector2(1200f, 90f));
            BlockFallUI.Label(parent, "Sub",
                "One upgrade for the rest of this shift.",
                30, BlockFallUI.Dim, centre, new Vector2(0f, 315f),
                new Vector2(900f, 48f),
                TextAnchor.MiddleCenter, FontStyle.Italic);

            for (int i = 0; i < 3; i++)
            {
                int index = i;
                float x = (i - 1) * 540f;
                Button card = BlockFallUI.ChunkyButton(parent, "ChoiceCard" + i,
                    "", centre, new Vector2(x, -40f),
                    new Vector2(470f, 540f),
                    new Color(0.18f, 0.23f, 0.32f, 0.98f),
                    () => Pick(index), 32);
                cardButtons.Add(card);
                cardImages.Add(card.GetComponent<Image>());

                Text rarity = BlockFallUI.Label(card.transform, "Rarity", "",
                    30, BlockFallUI.Dim, centre, new Vector2(0f, 205f),
                    new Vector2(400f, 44f));
                rarity.raycastTarget = false;
                cardRarity.Add(rarity);

                Text name = BlockFallUI.Label(card.transform, "Name", "",
                    44, BlockFallUI.Cream, centre, new Vector2(0f, 120f),
                    new Vector2(420f, 110f));
                name.raycastTarget = false;
                name.horizontalOverflow = HorizontalWrapMode.Wrap;
                cardName.Add(name);

                Text desc = BlockFallUI.Label(card.transform, "Desc", "",
                    30, BlockFallUI.Dim, centre, new Vector2(0f, -40f),
                    new Vector2(390f, 220f),
                    TextAnchor.MiddleCenter, FontStyle.Normal);
                desc.raycastTarget = false;
                desc.horizontalOverflow = HorizontalWrapMode.Wrap;
                desc.verticalOverflow = VerticalWrapMode.Truncate;
                cardDesc.Add(desc);

                Text pick = BlockFallUI.Label(card.transform, "Pick", "PICK",
                    34, BlockFallUI.Accent, centre, new Vector2(0f, -215f),
                    new Vector2(300f, 52f));
                pick.raycastTarget = false;
            }

            for (int i = 0; i < 3; i++)
            {
                cardButtons[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnLeft = cardButtons[(i + 2) % 3],
                    selectOnRight = cardButtons[(i + 1) % 3],
                    selectOnUp = cardButtons[i],
                    selectOnDown = cardButtons[i],
                };
            }
            root.SetActive(false);
        }
    }
}
