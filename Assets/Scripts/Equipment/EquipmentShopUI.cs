using System;
using System.Collections.Generic;
using BlockFall.Audio;
using BlockFall.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace BlockFall.Equipment
{
    /// <summary>
    /// Alien Shooter style equipment shop, built in code with BlockFallUI:
    /// left panel is the Sorter preview (stylised figure whose hat / suit /
    /// gloves / boots recolour with the equipped gear) plus the equipped
    /// loadout list; right side is the item grid with slot filter tabs
    /// and paging. Fully controller navigable: tabs, cards and BACK are
    /// all EventSystem selectables, first card is selected on open,
    /// Esc / gamepad B closes.
    ///
    /// Open it from the main menu (EQUIPMENT button) or between sectors:
    ///   EquipmentShopUI.Open(() => { /* resume sector flow */ });
    /// Show freezes Time.timeScale and Hide restores the previous value,
    /// so it is safe over a paused between-sector state. Esc/B closes
    /// the shop; GameManager suppresses its own Esc-pause while
    /// EquipmentShopUI.IsOpen, so the two never fight over the key.
    /// </summary>
    public class EquipmentShopUI : MonoBehaviour
    {
        public static EquipmentShopUI Instance { get; private set; }

        bool isOpen;

        /// <summary>True while the shop is showing (static, like
        /// UpgradeShopUI.IsOpen, so pause/input code can check it
        /// without holding the instance).</summary>
        public static bool IsOpen
        {
            get { return Instance != null && Instance.isOpen; }
        }

        Action onClose;
        float previousTimeScale = 1f;
        EquipmentSlot? filter; // null = ALL
        int page;
        const int PageSize = 9; // 3 x 3 grid

        GameObject root;
        Text gearsText;
        Text statusText;
        Text pageText;
        Button backButton;
        Button prevButton, nextButton;
        readonly List<Button> tabButtons = new List<Button>();
        readonly List<EquipmentSlot?> tabFilters = new List<EquipmentSlot?>();
        Transform gridRoot;
        readonly Dictionary<string, Button> cardButtons =
            new Dictionary<string, Button>();
        Button firstCardButton;

        // Preview figure parts (recoloured per equipped item).
        Image previewHat, previewTorso, previewGloveL, previewGloveR,
              previewBootL, previewBootR;
        readonly Dictionary<EquipmentSlot, Text> loadoutTexts =
            new Dictionary<EquipmentSlot, Text>();
        Text consumableText;

        static readonly Color CardBg = new Color(0.16f, 0.20f, 0.28f, 0.98f);
        static readonly Color TabBg = BlockFallUI.Secondary;
        static readonly Color OwnedGreen = new Color(0.25f, 0.65f, 0.35f);
        static readonly Color CantAfford = new Color(1f, 0.45f, 0.40f);

        /// <summary>Ensure + Show, for menu / between-sector callers.</summary>
        public static EquipmentShopUI Open(Action onClose = null)
        {
            EquipmentShopUI shop = Ensure();
            shop.Show(onClose);
            return shop;
        }

        public static EquipmentShopUI Ensure()
        {
            if (Instance != null) return Instance;
            EquipmentShopUI found = FindAnyObjectByType<EquipmentShopUI>();
            if (found != null) return found;
            GameObject go = new GameObject("BF_EquipmentShop");
            return go.AddComponent<EquipmentShopUI>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            EquipmentState.EnsureLoaded();
            Build();
            root.SetActive(false);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void Show(Action onCloseCallback = null)
        {
            if (isOpen) return;
            isOpen = true;
            onClose = onCloseCallback;
            previousTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            EquipmentState.ApplyDerivedPrefs();
            root.SetActive(true);
            SetStatus("Buy gear for the next sector. Permanent gear equips on buy.");
            RefreshAll(null);
            SelectFirstCard();
        }

        public void Hide()
        {
            if (!isOpen) return;
            isOpen = false;
            root.SetActive(false);
            Time.timeScale = previousTimeScale;
            Action callback = onClose;
            onClose = null;
            if (callback != null) callback();
        }

        void Update()
        {
            if (!isOpen) return;
            bool cancel = false;
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                cancel = true;
            if (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame)
                cancel = true;
#else
            cancel = UnityEngine.Input.GetKeyDown(KeyCode.Escape)
                  || UnityEngine.Input.GetKeyDown(KeyCode.JoystickButton1);
#endif
            if (cancel) Hide();
        }

        // ---------- build ----------

        void Build()
        {
            Canvas canvas = BlockFallUI.MakeCanvas("BF_EquipmentCanvas", 30);
            canvas.transform.SetParent(transform, false);
            root = canvas.gameObject;
            Transform rootT = root.transform;
            Vector2 centre = new Vector2(0.5f, 0.5f);

            Image dim = BlockFallUI.DimOverlay(rootT, "BF_ShopDim", 0.94f);
            dim.raycastTarget = true;

            // Header band: title/gears/BACK at y=452 (52px top
            // margin), subtitle 396. Panels y=-38, 800 high
            // (-438..362); status -478/36, 44px bottom margin.
            BlockFallUI.Label(rootT, "ShopTitle", "EQUIPMENT", 56,
                BlockFallUI.Cream, centre, new Vector2(-640f, 452f),
                new Vector2(560f, 72f), TextAnchor.MiddleLeft);
            BlockFallUI.Label(rootT, "ShopSubtitle", "Gear up between sectors.",
                26, BlockFallUI.Dim, centre, new Vector2(-640f, 396f),
                new Vector2(560f, 40f), TextAnchor.MiddleLeft,
                FontStyle.Italic);
            gearsText = BlockFallUI.Label(rootT, "GearsBalance", "", 42,
                BlockFallUI.Accent, centre, new Vector2(430f, 452f),
                new Vector2(480f, 72f), TextAnchor.MiddleRight);
            backButton = BlockFallUI.ChunkyButton(rootT, "BackButton", "BACK",
                centre, new Vector2(790f, 452f), new Vector2(200f, 68f),
                BlockFallUI.Accent, Hide, 34);

            BuildPreview(rootT);
            BuildGridPanel(rootT);

            statusText = BlockFallUI.WrappedLabel(rootT, "ShopStatus", "", 27,
                BlockFallUI.Dim, centre, new Vector2(0f, -478f),
                new Vector2(1700f, 36f), TextAnchor.MiddleCenter,
                FontStyle.Normal);
        }

        void BuildPreview(Transform rootT)
        {
            Vector2 centre = new Vector2(0.5f, 0.5f);
            // Preview card 504x800 at x=-662 (-914..-410); grid card
            // starts at -350, leaving a 60px gutter between panels.
            BlockFallUI.Card(rootT, "PreviewPanel", centre,
                new Vector2(-662f, -38f), new Vector2(504f, 800f));
            BlockFallUI.SectionTitle(rootT, "PreviewTitle", "THE SORTER",
                centre, new Vector2(-662f, 308f), new Vector2(460f, 48f));

            // Stylised Sorter figure; part colours follow equipped gear.
            float cx = -662f;
            previewHat = BlockFallUI.PanelImage(rootT, "PrevHat",
                new Color(1f, 0.78f, 0.10f), centre, new Vector2(cx, 236f),
                new Vector2(190f, 46f));
            BlockFallUI.PanelImage(rootT, "PrevHead",
                new Color(0.85f, 0.58f, 0.40f), centre, new Vector2(cx, 180f),
                new Vector2(130f, 72f));
            previewTorso = BlockFallUI.PanelImage(rootT, "PrevTorso",
                new Color(1f, 0.45f, 0.08f), centre, new Vector2(cx, 70f),
                new Vector2(210f, 150f));
            previewGloveL = BlockFallUI.PanelImage(rootT, "PrevGloveL",
                new Color(0.55f, 0.38f, 0.20f), centre, new Vector2(cx - 138f, 38f),
                new Vector2(56f, 84f));
            previewGloveR = BlockFallUI.PanelImage(rootT, "PrevGloveR",
                new Color(0.55f, 0.38f, 0.20f), centre, new Vector2(cx + 138f, 38f),
                new Vector2(56f, 84f));
            BlockFallUI.PanelImage(rootT, "PrevLegL",
                new Color(0.12f, 0.16f, 0.32f), centre, new Vector2(cx - 52f, -54f),
                new Vector2(84f, 104f));
            BlockFallUI.PanelImage(rootT, "PrevLegR",
                new Color(0.12f, 0.16f, 0.32f), centre, new Vector2(cx + 52f, -54f),
                new Vector2(84f, 104f));
            previewBootL = BlockFallUI.PanelImage(rootT, "PrevBootL",
                new Color(0.35f, 0.20f, 0.10f), centre, new Vector2(cx - 52f, -124f),
                new Vector2(96f, 40f));
            previewBootR = BlockFallUI.PanelImage(rootT, "PrevBootR",
                new Color(0.35f, 0.20f, 0.10f), centre, new Vector2(cx + 52f, -124f),
                new Vector2(96f, 40f));
            foreach (Image img in new[] { previewHat, previewTorso, previewGloveL,
                     previewGloveR, previewBootL, previewBootR })
                img.raycastTarget = false;

            // Equipped loadout list under the figure.
            EquipmentSlot[] slots = { EquipmentSlot.Hat, EquipmentSlot.Gloves,
                                      EquipmentSlot.Boots, EquipmentSlot.Suit };
            for (int i = 0; i < slots.Length; i++)
            {
                loadoutTexts[slots[i]] = BlockFallUI.WrappedLabel(rootT,
                    "Loadout_" + slots[i], "", 27, BlockFallUI.Cream, centre,
                    new Vector2(cx, -196f - i * 48f), new Vector2(452f, 42f),
                    TextAnchor.MiddleLeft, FontStyle.Normal);
            }
            consumableText = BlockFallUI.WrappedLabel(rootT, "LoadoutConsumables", "",
                26, BlockFallUI.Dim, centre, new Vector2(cx, -396f),
                new Vector2(452f, 40f), TextAnchor.MiddleLeft, FontStyle.Normal);
        }

        void BuildGridPanel(Transform rootT)
        {
            Vector2 centre = new Vector2(0.5f, 0.5f);
            // Grid card 1224x800 at x=262 (-350..874).
            BlockFallUI.Card(rootT, "GridPanel", centre,
                new Vector2(262f, -38f), new Vector2(1224f, 800f));

            // Slot filter tabs.
            string[] tabNames = { "ALL", "HAT", "GLOVES", "BOOTS", "SUIT", "USE" };
            EquipmentSlot?[] tabValues = { null, EquipmentSlot.Hat,
                EquipmentSlot.Gloves, EquipmentSlot.Boots, EquipmentSlot.Suit,
                EquipmentSlot.Consumable };
            for (int i = 0; i < tabNames.Length; i++)
            {
                EquipmentSlot? value = tabValues[i];
                // Tabs: 182 wide, 195 pitch, y=292/60 — 33px inside
                // both card edges, 40px below the card top.
                Button tab = BlockFallUI.ChunkyButton(rootT, "Tab_" + tabNames[i],
                    tabNames[i], centre,
                    new Vector2(-226f + i * 195f, 292f),
                    new Vector2(182f, 60f), TabBg,
                    () => { filter = value; page = 0; RefreshAll(null); SelectFirstCard(); },
                    28);
                tabButtons.Add(tab);
                tabFilters.Add(value);
            }

            GameObject gridGo = new GameObject("BF_ShopGrid");
            gridGo.transform.SetParent(rootT, false);
            RectTransform grt = gridGo.AddComponent<RectTransform>();
            grt.anchorMin = centre; grt.anchorMax = centre;
            grt.anchoredPosition = Vector2.zero;
            grt.sizeDelta = new Vector2(1920f, 1080f);
            gridRoot = gridGo.transform;

            // Paging row y=-396/56, aligned to the card columns.
            prevButton = BlockFallUI.ChunkyButton(rootT, "PrevPage", "< PREV",
                centre, new Vector2(-128f, -396f), new Vector2(220f, 56f),
                TabBg, () => { page--; RefreshAll(null); SelectFirstCard(); }, 28);
            pageText = BlockFallUI.Label(rootT, "PageText", "", 28,
                BlockFallUI.Dim, centre, new Vector2(262f, -396f),
                new Vector2(240f, 48f));
            nextButton = BlockFallUI.ChunkyButton(rootT, "NextPage", "NEXT >",
                centre, new Vector2(652f, -396f), new Vector2(220f, 56f),
                TabBg, () => { page++; RefreshAll(null); SelectFirstCard(); }, 28);
        }

        // ---------- refresh ----------

        List<EquipmentItem> VisibleItems()
        {
            List<EquipmentItem> items = new List<EquipmentItem>();
            foreach (EquipmentItem item in EquipmentCatalog.All)
                if (filter == null || item.slot == filter.Value) items.Add(item);
            return items;
        }

        void RefreshAll(string keepSelectedId)
        {
            gearsText.text = "GEARS  " + EquipmentState.GearsBalance;
            RefreshPreview();
            RefreshTabs();
            RefreshGrid(keepSelectedId);
        }

        void RefreshTabs()
        {
            for (int i = 0; i < tabButtons.Count; i++)
            {
                Image img = tabButtons[i].GetComponent<Image>();
                if (img != null)
                    img.color = Nullable.Equals(tabFilters[i], filter)
                        ? BlockFallUI.Accent : TabBg;
                Text label = tabButtons[i].GetComponentInChildren<Text>();
                if (label != null)
                    label.color = Nullable.Equals(tabFilters[i], filter)
                        ? BlockFallUI.Ink : BlockFallUI.Cream;
            }
        }

        void RefreshPreview()
        {
            EquipmentItem hat = EquipmentState.EquippedItem(EquipmentSlot.Hat);
            EquipmentItem gloves = EquipmentState.EquippedItem(EquipmentSlot.Gloves);
            EquipmentItem boots = EquipmentState.EquippedItem(EquipmentSlot.Boots);
            EquipmentItem suit = EquipmentState.EquippedItem(EquipmentSlot.Suit);
            previewHat.color = hat != null ? hat.accent : new Color(1f, 0.78f, 0.10f);
            previewTorso.color = suit != null ? suit.accent : new Color(1f, 0.45f, 0.08f);
            Color gloveColor = gloves != null ? gloves.accent : new Color(0.55f, 0.38f, 0.20f);
            previewGloveL.color = gloveColor;
            previewGloveR.color = gloveColor;
            Color bootColor = boots != null ? boots.accent : new Color(0.35f, 0.20f, 0.10f);
            previewBootL.color = bootColor;
            previewBootR.color = bootColor;

            foreach (KeyValuePair<EquipmentSlot, Text> pair in loadoutTexts)
            {
                EquipmentItem item = EquipmentState.EquippedItem(pair.Key);
                pair.Value.text = "  " + EquipmentCatalog.SlotLabel(pair.Key) + ":  "
                    + (item != null ? item.displayName : "-");
                pair.Value.color = item != null ? BlockFallUI.Cream : BlockFallUI.Dim;
            }
            consumableText.text = "  EMP x" + EquipmentState.Count(EquipmentCatalog.EmpGrenadeId)
                + " [Q]    REPAIR x" + EquipmentState.Count(EquipmentCatalog.RepairKitId) + " [G]";
        }

        void RefreshGrid(string keepSelectedId)
        {
            for (int i = gridRoot.childCount - 1; i >= 0; i--)
                Destroy(gridRoot.GetChild(i).gameObject);
            cardButtons.Clear();
            firstCardButton = null;

            List<EquipmentItem> items = VisibleItems();
            int pageCount = Mathf.Max(1, Mathf.CeilToInt(items.Count / (float)PageSize));
            page = Mathf.Clamp(page, 0, pageCount - 1);
            pageText.text = "Page " + (page + 1) + " / " + pageCount;
            prevButton.interactable = page > 0;
            nextButton.interactable = page < pageCount - 1;

            Vector2 centre = new Vector2(0.5f, 0.5f);
            int start = page * PageSize;
            for (int i = 0; i < PageSize && start + i < items.Count; i++)
            {
                EquipmentItem item = items[start + i];
                int col = i % 3, row = i / 3;
                // Cards 370x184, 390/198 pitch, 37px card margins;
                // rows 144 / -54 / -252, clear of tabs (262) and
                // paging row top (-368).
                float x = -128f + col * 390f;
                float y = 144f - row * 198f;
                BuildCard(item, centre, new Vector2(x, y));
            }

            if (keepSelectedId != null)
            {
                Button keep;
                if (cardButtons.TryGetValue(keepSelectedId, out keep)
                    && keep.interactable)
                    BlockFallUI.SelectFirst(keep);
            }
        }

        void BuildCard(EquipmentItem item, Vector2 centre, Vector2 pos)
        {
            Image card = BlockFallUI.Card(gridRoot, "Card_" + item.id,
                centre, pos, new Vector2(370f, 184f), CardBg, item.accent);
            Transform cardT = card.transform;
            Vector2 cc = new Vector2(0.5f, 0.5f);

            bool owned = EquipmentState.IsOwned(item.id);
            bool equipped = EquipmentState.IsEquipped(item.id);
            int count = EquipmentState.Count(item.id);
            bool afford = EquipmentState.GearsBalance >= item.priceGears;

            // Inner bands (184 high): name 50/40, meta+price 20/32,
            // desc -12/48, hint -48/24, action -74/32.
            BlockFallUI.WrappedLabel(cardT, "Name", item.displayName, 29,
                BlockFallUI.Cream, cc, new Vector2(0f, 50f),
                new Vector2(336f, 40f), TextAnchor.MiddleLeft,
                FontStyle.Bold);
            BlockFallUI.WrappedLabel(cardT, "Meta",
                "[" + item.iconTag + "] " + EquipmentCatalog.SlotLabel(item.slot)
                    + (item.IsConsumable ? "  x" + count : owned ? "  OWNED" : ""),
                22, item.accent, cc, new Vector2(-73f, 20f),
                new Vector2(190f, 32f), TextAnchor.MiddleLeft,
                FontStyle.Bold);
            BlockFallUI.Label(cardT, "Price", item.priceGears + " G",
                26, afford || owned && !item.IsConsumable
                    ? BlockFallUI.Accent : CantAfford,
                cc, new Vector2(123f, 20f), new Vector2(90f, 32f),
                TextAnchor.MiddleRight, FontStyle.Bold);

            Text desc = BlockFallUI.WrappedLabel(cardT, "Desc", item.description, 20,
                BlockFallUI.Dim, cc, new Vector2(0f, -12f),
                new Vector2(336f, 48f), TextAnchor.UpperLeft, FontStyle.Normal);
            _ = desc;
            BlockFallUI.WrappedLabel(cardT, "Hint", item.stageHint, 20,
                new Color(0.55f, 0.75f, 0.95f), cc, new Vector2(0f, -48f),
                new Vector2(336f, 24f), TextAnchor.MiddleLeft, FontStyle.Italic);

            string actionLabel;
            Color actionColor;
            bool interactable = true;
            if (item.IsConsumable)
            {
                if (count >= EquipmentCatalog.MaxConsumableStack)
                { actionLabel = "MAX x" + count; actionColor = TabBg; interactable = false; }
                else
                { actionLabel = "BUY  " + item.priceGears; actionColor = BlockFallUI.Accent; interactable = afford; }
            }
            else if (equipped)
            { actionLabel = "EQUIPPED - UNEQUIP"; actionColor = OwnedGreen; }
            else if (owned)
            { actionLabel = "EQUIP"; actionColor = BlockFallUI.AccentBlue; }
            else
            { actionLabel = "BUY  " + item.priceGears; actionColor = BlockFallUI.Accent; interactable = afford; }

            string id = item.id;
            Button action = BlockFallUI.ChunkyButton(cardT, "Action", actionLabel,
                cc, new Vector2(0f, -74f), new Vector2(330f, 32f),
                actionColor, () => OnCardAction(id), 24);
            action.interactable = interactable;
            cardButtons[item.id] = action;
            if (firstCardButton == null && interactable) firstCardButton = action;
        }

        void OnCardAction(string id)
        {
            EquipmentItem item = EquipmentCatalog.Get(id);
            if (item == null) return;
            if (!item.IsConsumable && EquipmentState.IsEquipped(id))
            {
                EquipmentState.Unequip(item.slot);
                SetStatus(item.displayName + " unequipped.");
                AudioManager.Sfx(SfxId.CatchPop, 0.7f, 0.85f);
            }
            else if (!item.IsConsumable && EquipmentState.IsOwned(id))
            {
                EquipmentState.Equip(id);
                SetStatus(item.displayName + " equipped.");
                AudioManager.Sfx(SfxId.CatchPop, 0.8f, 1.1f);
            }
            else
            {
                string error;
                if (EquipmentState.TryBuy(id, out error))
                {
                    SetStatus(item.IsConsumable
                        ? item.displayName + " bought. Carrying x"
                            + EquipmentState.Count(id) + "."
                        : item.displayName + " bought and equipped.");
                    AudioManager.Sfx(SfxId.DeliverGears, 0.9f, 1.15f);
                }
                else
                {
                    SetStatus(error);
                    AudioManager.Sfx(SfxId.WarningTick, 0.6f, 0.7f);
                }
            }
            RefreshAll(id);
        }

        void SetStatus(string message)
        {
            if (statusText != null) statusText.text = message;
        }

        void SelectFirstCard()
        {
            if (firstCardButton != null && firstCardButton.interactable)
                BlockFallUI.SelectFirst(firstCardButton);
            else
                BlockFallUI.SelectFirst(backButton);
        }
    }
}
