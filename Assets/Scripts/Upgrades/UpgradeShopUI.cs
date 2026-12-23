using System;
using System.Collections.Generic;
using BlockFall.Gameplay;
using BlockFall.UI;
using UnityEngine;
using UnityEngine.UI;

namespace BlockFall.Upgrades
{
    /// <summary>
    /// Permanent-upgrade shop, code-built in the existing UI style
    /// (BlockFallUI chunky buttons, Ink/Panel/Accent palette).
    /// Grid of upgrade cards: name, tagline, level pips, current/next
    /// effect, buy button with cost. Controller navigable via explicit
    /// uGUI navigation; first affordable buy (or Close) is selected.
    ///
    /// Open from anywhere:
    ///   UpgradeShopUI.Show(onClose);
    /// From the main menu onClose re-shows the menu; between sectors
    /// it can resume the sector flow. If a run is live (GameManager
    /// present, not game over) the shop pauses it and restores the
    /// previous pause state on close, hiding the HUD pause panel
    /// underneath. GameManager suppresses its Esc-pause while this
    /// shop is open; Cancel/Esc closes the shop only when no run is
    /// live — in-run the Close button is the way out.
    /// </summary>
    public class UpgradeShopUI : MonoBehaviour
    {
        static UpgradeShopUI instance;

        GameObject root;
        Text balanceText;
        Button closeButton;
        Action onClose;
        bool wasPaused;
        bool pausedByShop;

        class Card
        {
            public UpgradeDef def;
            public Text pipsText;
            public Text effectText;
            public Button buyButton;
            public Text buyLabel;
            public Image buyImage;
        }
        readonly List<Card> cards = new List<Card>();

        public static bool IsOpen
        {
            get { return instance != null && instance.root != null
                         && instance.root.activeSelf; }
        }

        public static void Show(Action onClose = null)
        {
            if (instance == null)
            {
                GameObject go = new GameObject("BF_UpgradeShop");
                instance = go.AddComponent<UpgradeShopUI>();
                instance.Build();
            }
            instance.Open(onClose);
        }

        public static void Hide()
        {
            if (instance != null) instance.Close();
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        void Open(Action closeCallback)
        {
            if (root != null && root.activeSelf)
            {
                // Already open: keep the original pause bookkeeping,
                // just refresh (re-pausing here would restore to
                // "paused" on close and strand the player).
                onClose = closeCallback;
                Refresh();
                return;
            }
            onClose = closeCallback;
            GameManager gm = GameManager.Instance;
            pausedByShop = gm != null && !gm.IsGameOver;
            if (pausedByShop)
            {
                wasPaused = gm.IsPaused;
                gm.SetPaused(true);
                HideHudPausePanel();
            }
            root.SetActive(true);
            Refresh();
            SelectInitial();
        }

        void Close()
        {
            if (root == null || !root.activeSelf) return;
            root.SetActive(false);
            if (pausedByShop)
            {
                pausedByShop = false;
                GameManager gm = GameManager.Instance;
                if (gm != null && !gm.IsGameOver)
                    gm.SetPaused(wasPaused);
            }
            Action callback = onClose;
            onClose = null;
            if (callback != null) callback();
        }

        void Update()
        {
            if (root == null || !root.activeSelf) return;
            // In-run Esc is GameManager's pause toggle; only treat
            // Cancel as "close shop" when no run is live (menu).
            if (GameManager.Instance == null
                && (UnityEngine.Input.GetButtonDown("Cancel")
                    || UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton1)))
                Close();
        }

        static void HideHudPausePanel()
        {
            // GameManager.SetPaused refreshes the HUD, which shows its
            // pause panel; the shop is modal over it, so tuck it away.
            // Closing restores pause state, which refreshes the HUD
            // and brings the panel back if still paused.
            GameObject panel = GameObject.Find("BF_PausePanel");
            if (panel != null) panel.SetActive(false);
        }

        // ---------- build ----------

        void Build()
        {
            Canvas canvas = BlockFallUI.MakeCanvas("BF_ShopCanvas", 30);
            root = canvas.gameObject;
            Transform parent = canvas.transform;
            Vector2 centre = new Vector2(0.5f, 0.5f);

            Image dim = BlockFallUI.DimOverlay(parent, "Dim", 0.78f);
            dim.raycastTarget = true;

            // Card 1740x960 (90px side / 60px top-bottom screen
            // margins). Title+balance inside the card top (y=408),
            // subtitle 344, grid rows 140 / -184 (300 high, 24 gap),
            // CLOSE -408/68 with 38px bottom card margin.
            BlockFallUI.Card(parent, "ShopCard", centre, Vector2.zero,
                new Vector2(1740f, 960f));
            BlockFallUI.Label(parent, "Title", "UPGRADES", 56,
                BlockFallUI.Cream, centre, new Vector2(-545f, 408f),
                new Vector2(590f, 72f), TextAnchor.MiddleLeft);
            BlockFallUI.WrappedLabel(parent, "Sub",
                "Permanent. Paid in Gears banked from your shifts.",
                26, BlockFallUI.Dim, centre, new Vector2(-445f, 344f),
                new Vector2(790f, 40f), TextAnchor.MiddleLeft,
                FontStyle.Italic);
            balanceText = BlockFallUI.Label(parent, "Balance", "GEARS: 0",
                42, BlockFallUI.AccentBlue, centre, new Vector2(545f, 408f),
                new Vector2(590f, 72f), TextAnchor.MiddleRight);

            // 4 x 2 card grid.
            const float cardW = 400f, cardH = 300f, gapX = 24f, gapY = 24f;
            float gridW = 4f * cardW + 3f * gapX;
            float startX = -gridW * 0.5f + cardW * 0.5f;
            float startY = 140f;
            IReadOnlyList<UpgradeDef> defs = UpgradeCatalog.All;
            for (int i = 0; i < defs.Count; i++)
            {
                int col = i % 4, row = i / 4;
                Vector2 pos = new Vector2(
                    startX + col * (cardW + gapX),
                    startY - row * (cardH + gapY));
                cards.Add(BuildCard(parent, defs[i], centre, pos,
                                    new Vector2(cardW, cardH)));
            }

            closeButton = BlockFallUI.ChunkyButton(parent, "CloseButton",
                "CLOSE", centre, new Vector2(0f, -408f),
                new Vector2(380f, 68f), BlockFallUI.Accent, Close, 36);

            WireNavigation();
            root.SetActive(false);
        }

        Card BuildCard(Transform parent, UpgradeDef def, Vector2 anchor,
                       Vector2 pos, Vector2 size)
        {
            // Inner bands (card-local, 300 high): name 112/42,
            // tagline 70/36, pips 34/38, effect -24/76, buy -108/60.
            Image cardImg = BlockFallUI.Card(parent, "Card_" + def.id,
                anchor, pos, size,
                new Color(0.18f, 0.23f, 0.32f, 0.98f), BlockFallUI.AccentBlue);
            cardImg.raycastTarget = false;
            Transform card = cardImg.transform;
            Vector2 centre = new Vector2(0.5f, 0.5f);

            Text name = BlockFallUI.WrappedLabel(card, "Name", def.displayName, 30,
                BlockFallUI.Cream, centre, new Vector2(0f, 112f),
                new Vector2(size.x - 36f, 42f), TextAnchor.MiddleCenter,
                FontStyle.Bold);
            name.raycastTarget = false;
            Text tagline = BlockFallUI.WrappedLabel(card, "Tagline", def.tagline, 23,
                BlockFallUI.Dim, centre, new Vector2(0f, 70f),
                new Vector2(size.x - 44f, 36f),
                TextAnchor.MiddleCenter, FontStyle.Italic);
            tagline.raycastTarget = false;

            Card built = new Card { def = def };
            built.pipsText = BlockFallUI.Label(card, "Pips", "", 28,
                BlockFallUI.Accent, centre, new Vector2(0f, 34f),
                new Vector2(size.x - 36f, 38f));
            built.pipsText.raycastTarget = false;
            built.effectText = BlockFallUI.WrappedLabel(card, "Effect", "", 24,
                BlockFallUI.Cream, centre, new Vector2(0f, -24f),
                new Vector2(size.x - 48f, 76f),
                TextAnchor.MiddleCenter, FontStyle.Normal);
            built.effectText.raycastTarget = false;

            string id = def.id;
            built.buyButton = BlockFallUI.ChunkyButton(card, "BuyButton", "",
                centre, new Vector2(0f, -108f), new Vector2(300f, 60f),
                BlockFallUI.Accent, () => Buy(id), 30);
            built.buyImage = built.buyButton.GetComponent<Image>();
            built.buyLabel = built.buyButton.GetComponentInChildren<Text>();
            return built;
        }

        void WireNavigation()
        {
            // Explicit grid navigation (wrapping rows), Close below.
            for (int i = 0; i < cards.Count; i++)
            {
                int col = i % 4, row = i / 4;
                Navigation nav = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnLeft = cards[row * 4 + (col + 3) % 4].buyButton,
                    selectOnRight = cards[row * 4 + (col + 1) % 4].buyButton,
                    selectOnUp = row == 0
                        ? closeButton
                        : cards[(row - 1) * 4 + col].buyButton,
                    selectOnDown = row == 1
                        ? closeButton
                        : cards[(row + 1) * 4 + col].buyButton,
                };
                cards[i].buyButton.navigation = nav;
            }
            Navigation closeNav = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = cards[4].buyButton,
                selectOnDown = cards[0].buyButton,
                selectOnLeft = closeButton,
                selectOnRight = closeButton,
            };
            closeButton.navigation = closeNav;
        }

        // ---------- state ----------

        void Buy(string id)
        {
            if (!UpgradeCatalog.TryBuy(id)) return;
            Refresh();
            // Keep controller focus on the card just bought.
            for (int i = 0; i < cards.Count; i++)
                if (cards[i].def.id == id)
                {
                    BlockFallUI.SelectFirst(cards[i].buyButton);
                    break;
                }
        }

        void Refresh()
        {
            if (balanceText != null)
                balanceText.text = "GEARS: " + MetaGears.Get();
            for (int i = 0; i < cards.Count; i++)
            {
                Card card = cards[i];
                int level = UpgradeCatalog.LevelOf(card.def.id);
                int max = card.def.MaxLevel;
                string pips = "";
                for (int p = 0; p < max; p++)
                    pips += (p < level ? "[X] " : "[ ] ");
                card.pipsText.text = pips.TrimEnd()
                    + "   Lv " + level + "/" + max;

                int cost = UpgradeCatalog.NextCost(card.def.id);
                // Buttons stay interactable even when maxed or
                // unaffordable (greyed, TryBuy no-ops): explicit
                // controller navigation must never land on, or be
                // blocked by, a disabled selectable.
                card.buyButton.interactable = true;
                bool buyable;
                if (cost < 0)
                {
                    card.effectText.text = card.def.effectText[max - 1];
                    card.buyLabel.text = "MAXED";
                    card.buyImage.color = new Color(0.25f, 0.30f, 0.38f);
                    buyable = false;
                }
                else
                {
                    card.effectText.text = (level > 0 ? "Now: "
                        + card.def.effectText[level - 1] + "\n" : "")
                        + "Next: " + card.def.effectText[level];
                    card.buyLabel.text = "BUY  " + cost + " GEARS";
                    buyable = MetaGears.Get() >= cost;
                    card.buyImage.color = buyable
                        ? BlockFallUI.Accent
                        : new Color(0.35f, 0.38f, 0.44f);
                }
                // ChunkyButton colours its label for the accent
                // background; keep it readable on grey too.
                card.buyLabel.color = buyable
                    ? BlockFallUI.Ink : BlockFallUI.Dim;
            }
        }

        void SelectInitial()
        {
            for (int i = 0; i < cards.Count; i++)
                if (UpgradeCatalog.CanAffordNext(cards[i].def.id))
                {
                    BlockFallUI.SelectFirst(cards[i].buyButton);
                    return;
                }
            BlockFallUI.SelectFirst(closeButton);
        }
    }
}
