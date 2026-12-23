using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine;

namespace BlockFall.UI
{

    /// <summary>
    /// Code-built UI factory: canvas (1920x1080 reference), chunky rounded
    /// buttons with hover/selected scale+colour, labels, sliders, toggles.
    /// Legacy UI Text with the built-in font — zero asset dependencies
    /// (TMP is in the project but its font assets are not guaranteed set up).
    /// Controller/keyboard: standard EventSystem navigation; callers set
    /// initial selection so a gamepad works from the first frame.
    /// </summary>
    public static class BlockFallUI
    {
        // Industrial Toybox palette (exact hex, Gemini spec 2026-12-23).
        static Color Hex(string h, float a = 1f)
        {
            ColorUtility.TryParseHtmlString(h, out Color c); c.a = a; return c;
        }
        public static readonly Color Ink = Hex("#141824");          // outlines/shadow, never pure black
        public static readonly Color Panel = Hex("#161C2A", 0.92f);
        public static readonly Color Accent = Hex("#FF9F1C");       // safety amber, primary focus
        public static readonly Color Teal = Hex("#2EC4B6");         // interactive/confirm
        public static readonly Color Danger = Hex("#E71D36");       // hazard crimson
        public static readonly Color Border = Hex("#38445E");
        public static readonly Color AccentBlue = Teal;
        public static readonly Color Cream = Hex("#F2F5FA");        // primary text
        public static readonly Color Dim = Hex("#9AA7BD");          // secondary text
        public static readonly Color Secondary = Hex("#232C42");
        public static readonly Color CardBg = Panel;
        public static readonly Color CardBorder = Border;
        public static readonly Color Gold = Accent;

        static Font font;
        static Sprite roundedSprite;

        public static Font Font
        {
            get
            {
                if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return font;
            }
        }

        public static Sprite Rounded
        {
            get
            {
                if (roundedSprite != null) return roundedSprite;
                // Chamfered industrial plate: 8px bevel top-left +
                // bottom-right, 6px radius on the other corners.
                const int size = 64, radius = 6, chamfer = 8;
                Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        // texture y=0 is bottom: TL chamfer = high y, low x
                        float a = 1f;
                        int tl = (chamfer - x) + (y - (size - 1 - chamfer));
                        if (x < chamfer && y > size - 1 - chamfer)
                            a = Mathf.Clamp01(chamfer - tl + 0.5f);
                        int br = (x - (size - 1 - chamfer)) + (chamfer - y);
                        if (x > size - 1 - chamfer && y < chamfer)
                            a = Mathf.Min(a, Mathf.Clamp01(chamfer - br + 0.5f));
                        int dx = Mathf.Max(radius - x, x - (size - 1 - radius), 0);
                        int dy = Mathf.Max(radius - y, y - (size - 1 - radius), 0);
                        // only round TR/BL corners
                        if ((x > size - 1 - radius && y > size - 1 - radius) ||
                            (x < radius && y < radius))
                        {
                            float d = Mathf.Sqrt(dx * dx + dy * dy);
                            a = Mathf.Min(a, Mathf.Clamp01(radius - d + 0.5f));
                        }
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                tex.Apply();
                roundedSprite = Sprite.Create(tex, new Rect(0, 0, size, size),
                    new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                    new Vector4(radius, radius, radius, radius));
                return roundedSprite;
            }
        }

        public static Canvas MakeCanvas(string name, int sortingOrder = 10)
        {
            GameObject go = new GameObject(name);
            Canvas canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            CanvasScaler scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            // Balanced fit: neither axis is sacrificed, so the 1920x1080
            // layout stays fully on-screen in wide AND narrow Free Aspect
            // (width-only fit clipped the title top/bottom in wide views).
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            EnsureEventSystem();
            return canvas;
        }

        public static void EnsureEventSystem()
        {
            if (Object.FindAnyObjectByType<EventSystem>() != null) return;
            GameObject go = new GameObject("BF_EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<StandaloneInputModule>();
        }

        public static RectTransform Rect(Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 size)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            return rt;
        }

        public static Image PanelImage(Transform parent, string name, Color color,
            Vector2 anchor, Vector2 pos, Vector2 size)
        {
            RectTransform rt = Rect(parent, name, anchor, anchor, pos, size);
            Image img = rt.gameObject.AddComponent<Image>();
            img.sprite = Rounded;
            img.type = Image.Type.Sliced;
            img.color = color;
            return img;
        }

        public static Text Label(Transform parent, string name, string text, int fontSize,
            Color color, Vector2 anchor, Vector2 pos, Vector2 size,
            TextAnchor align = TextAnchor.MiddleCenter, FontStyle style = FontStyle.Bold)
        {
            RectTransform rt = Rect(parent, name, anchor, anchor, pos, size);
            Text t = rt.gameObject.AddComponent<Text>();
            t.font = Font;
            t.text = text;
            t.fontSize = fontSize;
            t.fontStyle = style;
            t.color = color;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 16;
            t.resizeTextMaxSize = fontSize; // dynamic labels <=34 per spec; titles keep size
            t.raycastTarget = false; // labels never swallow button clicks
            Shadow shadow = rt.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(Ink.r, Ink.g, Ink.b, 0.9f);
            shadow.effectDistance = new Vector2(0f, -2f);
            return t;
        }

        /// <summary>Letter-spaced text (legacy Text has no tracking):
        /// "DAILY" -&gt; "D A I L Y". Short eyebrow/section labels only.</summary>
        public static string Spaced(string text)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(text[i]);
            }
            return sb.ToString();
        }

        /// <summary>Label that wraps inside its box and truncates instead
        /// of spilling over neighbours. Use for any dynamic/long text.</summary>
        public static Text WrappedLabel(Transform parent, string name, string text,
            int fontSize, Color color, Vector2 anchor, Vector2 pos, Vector2 size,
            TextAnchor align = TextAnchor.MiddleCenter,
            FontStyle style = FontStyle.Normal)
        {
            Text t = Label(parent, name, text, fontSize, color, anchor, pos,
                size, align, style);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        /// <summary>Full-bleed dim, oversized (2560x1440) so it still
        /// covers the corners at extreme Free Aspect ratios.</summary>
        public static Image DimOverlay(Transform parent, string name, float alpha)
        {
            Image dim = PanelImage(parent, name,
                new Color(0.04f, 0.06f, 0.09f, alpha),
                new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(2560f, 1440f));
            dim.raycastTarget = true;
            return dim;
        }

        /// <summary>Modern card: subtle 2px border peeking around a
        /// rounded panel, plus a short accent bar along the top edge.
        /// Returns the panel Image; add content as siblings positioned
        /// in the parent's coordinates (or as children, centred).</summary>
        public static Image Card(Transform parent, string name, Vector2 anchor,
            Vector2 pos, Vector2 size, Color fill, Color accent)
        {
            // Soft drop shadow first (behind everything): depth without
            // glow. Offset down only, so stacked cards keep their gaps.
            Image shadow = PanelImage(parent, name + "Shadow",
                new Color(0f, 0f, 0f, 0.35f), anchor,
                pos + new Vector2(0f, -8f), size + new Vector2(10f, 10f));
            shadow.raycastTarget = false;
            Image border = PanelImage(parent, name + "Border", CardBorder,
                anchor, pos, size + new Vector2(4f, 4f));
            border.raycastTarget = false;
            Image card = PanelImage(parent, name, fill, anchor, pos, size);
            card.raycastTarget = false;
            Image bar = PanelImage(card.transform, "TopAccent", accent,
                new Vector2(0.5f, 0.5f),
                new Vector2(0f, size.y * 0.5f - 7f),
                new Vector2(Mathf.Max(40f, size.x - 72f), 5f));
            bar.raycastTarget = false;
            return card;
        }

        public static Image Card(Transform parent, string name, Vector2 anchor,
            Vector2 pos, Vector2 size)
        {
            return Card(parent, name, anchor, pos, size, CardBg, Accent);
        }

        /// <summary>Small spaced accent eyebrow above a screen title,
        /// e.g. SectionTitle(..., "S E T T I N G S") via Spaced().</summary>
        public static Text SectionTitle(Transform parent, string name, string text,
            Vector2 anchor, Vector2 pos, Vector2 size,
            TextAnchor align = TextAnchor.MiddleCenter)
        {
            return Label(parent, name, Spaced(text), 26, Accent, anchor, pos,
                size, align, FontStyle.Bold);
        }

        /// <summary>Secondary (non-primary) button in the shared colour.</summary>
        public static Button SecondaryButton(Transform parent, string name,
            string label, Vector2 anchor, Vector2 pos, Vector2 size,
            UnityAction onClick, int fontSize = 34)
        {
            return ChunkyButton(parent, name, label, anchor, pos, size,
                Secondary, onClick, fontSize);
        }

        /// <summary>Chunky button: hover/select scales up + brightens.</summary>
        public static Button ChunkyButton(Transform parent, string name, string label,
            Vector2 anchor, Vector2 pos, Vector2 size, Color baseColor, UnityAction onClick,
            int fontSize = 40)
        {
            Image img = PanelImage(parent, name, baseColor, anchor, pos, size);
            Image edge = PanelImage(img.transform, "EdgeBar",
                baseColor == Accent ? Cream : Accent, new Vector2(0.5f, 0.5f),
                new Vector2(-size.x * 0.5f + 5f, 0f), new Vector2(6f, size.y - 14f));
            edge.raycastTarget = false;
            Button btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            ColorBlock colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f);
            colors.selectedColor = new Color(1.15f, 1.15f, 1.15f);
            colors.pressedColor = new Color(0.85f, 0.85f, 0.85f);
            colors.disabledColor = new Color(0.55f, 0.55f, 0.58f, 0.85f);
            colors.fadeDuration = 0.08f;
            btn.colors = colors;
            // Every chunky button clicks (UI bus, throttled in AudioManager
            // so pause-toggle + button in the same frame don't double).
            btn.onClick.AddListener(() => BlockFall.Audio.AudioManager.UiClick());
            if (onClick != null) btn.onClick.AddListener(onClick);

            // Inset + wrapping label: long text can never spill past
            // the button edge onto a neighbouring control.
            WrappedLabel(img.transform, "Label", label, fontSize,
                baseColor == Accent || baseColor == Gold ? Ink : Cream,
                new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(size.x - 28f, size.y - 10f),
                TextAnchor.MiddleCenter, FontStyle.Bold);

            // Focus ring: invisible until hovered/selected, then a
            // bright accent outline + gentle scale (controller + mouse).
            Outline outline = img.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(Accent.r, Accent.g, Accent.b, 0f);
            outline.effectDistance = new Vector2(3f, -3f);
            bool hovered = false, selected = false;
            System.Action refreshFocus = () =>
            {
                bool focused = hovered || selected;
                img.transform.localScale =
                    Vector3.one * (focused ? 1.06f : 1f); // spec focus spring scale
                outline.effectColor = new Color(Accent.r, Accent.g, Accent.b,
                    focused ? 0.95f : 0f);
            };
            Text chevron = Label(img.transform, "Chevron", ">", 34,
                Accent, new Vector2(0.5f, 0.5f),
                new Vector2(-size.x * 0.5f + 26f, 0f), new Vector2(32f, size.y - 10f));
            chevron.gameObject.SetActive(false);
            System.Action refreshChevron = () =>
                chevron.gameObject.SetActive(hovered || selected);
            EventTrigger trigger = img.gameObject.AddComponent<EventTrigger>();
            AddTrigger(trigger, EventTriggerType.PointerEnter,
                () => { hovered = true; refreshFocus(); refreshChevron(); btn.Select(); });
            AddTrigger(trigger, EventTriggerType.PointerExit,
                () => { hovered = false; refreshFocus(); refreshChevron(); });
            AddTrigger(trigger, EventTriggerType.Select,
                () => { selected = true; refreshFocus(); refreshChevron(); });
            AddTrigger(trigger, EventTriggerType.Deselect,
                () => { selected = false; refreshFocus(); refreshChevron(); });
            return btn;
        }

        static void AddTrigger(EventTrigger trigger, EventTriggerType type, UnityAction action)
        {
            EventTrigger.Entry entry = new EventTrigger.Entry { eventID = type };
            entry.callback.AddListener(_ => action());
            trigger.triggers.Add(entry);
        }

        public static Slider LabeledSlider(Transform parent, string name, string label,
            Vector2 anchor, Vector2 pos, float value, UnityAction<float> onChanged)
        {
            Label(parent, name + "Label", label, 30, Cream, anchor,
                pos + new Vector2(-260f, 0f), new Vector2(300f, 50f), TextAnchor.MiddleRight);
            RectTransform rt = Rect(parent, name, anchor, anchor,
                pos + new Vector2(140f, 0f), new Vector2(460f, 36f));
            Image bg = rt.gameObject.AddComponent<Image>();
            bg.sprite = Rounded; bg.type = Image.Type.Sliced;
            bg.color = new Color(0.25f, 0.30f, 0.38f);

            RectTransform fillArea = Rect(rt, "FillArea",
                Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-16f, -12f));
            Image fill = fillArea.gameObject.AddComponent<Image>();
            fill.sprite = Rounded; fill.type = Image.Type.Sliced; fill.color = Accent;

            RectTransform handleArea = Rect(rt, "HandleArea",
                Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-28f, 0f));
            RectTransform handle = Rect(handleArea, "Handle",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(34f, 48f));
            Image handleImg = handle.gameObject.AddComponent<Image>();
            handleImg.sprite = Rounded; handleImg.type = Image.Type.Sliced;
            handleImg.color = Cream;

            Slider slider = rt.gameObject.AddComponent<Slider>();
            slider.fillRect = fillArea;
            slider.handleRect = handle;
            slider.targetGraphic = handleImg;
            slider.minValue = 0f; slider.maxValue = 1f;
            slider.value = value;
            if (onChanged != null) slider.onValueChanged.AddListener(onChanged);

            // Live % readout right of the track (track ends at +370,
            // readout 380..470: inside the 980-wide settings card).
            Text pct = Label(parent, name + "Value",
                Mathf.RoundToInt(value * 100f) + "%", 28, Accent, anchor,
                pos + new Vector2(425f, 0f), new Vector2(90f, 44f),
                TextAnchor.MiddleCenter);
            slider.onValueChanged.AddListener(v =>
                pct.text = Mathf.RoundToInt(v * 100f) + "%");

            // Same focus language as ChunkyButton: accent ring +
            // brightened handle, held by hover OR selection.
            Outline outline = rt.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(Accent.r, Accent.g, Accent.b, 0f);
            outline.effectDistance = new Vector2(3f, -3f);
            bool hovered = false, selected = false;
            System.Action refreshFocus = () =>
            {
                bool focused = hovered || selected;
                outline.effectColor = new Color(Accent.r, Accent.g, Accent.b,
                    focused ? 0.95f : 0f);
                handleImg.color = focused ? Accent : Cream;
            };
            EventTrigger trigger = rt.gameObject.AddComponent<EventTrigger>();
            AddTrigger(trigger, EventTriggerType.PointerEnter,
                () => { hovered = true; refreshFocus(); slider.Select(); });
            AddTrigger(trigger, EventTriggerType.PointerExit,
                () => { hovered = false; refreshFocus(); });
            AddTrigger(trigger, EventTriggerType.Select,
                () => { selected = true; refreshFocus(); });
            AddTrigger(trigger, EventTriggerType.Deselect,
                () => { selected = false; refreshFocus(); });
            return slider;
        }

        public static Button CycleButton(Transform parent, string name, string label,
            Vector2 anchor, Vector2 pos, System.Func<string> valueText, UnityAction onCycle)
        {
            Label(parent, name + "Label", label, 30, Cream, anchor,
                pos + new Vector2(-260f, 0f), new Vector2(300f, 50f), TextAnchor.MiddleRight);
            Button btn = SecondaryButton(parent, name, valueText(), anchor,
                pos + new Vector2(160f, 0f), new Vector2(500f, 60f),
                null, 30);
            btn.onClick.AddListener(() =>
            {
                onCycle();
                Text t = btn.GetComponentInChildren<Text>();
                if (t != null) t.text = valueText();
            });
            return btn;
        }

        /// <summary>Explicit vertical navigation chain (Gemini
        /// Phase 4): D-pad/stick order never depends on geometry.</summary>
        public static void WireVertical(params Selectable[] items)
        {
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] == null) continue;
                Navigation nav = items[i].navigation;
                nav.mode = Navigation.Mode.Explicit;
                nav.selectOnUp = i > 0 ? items[i - 1] : items[items.Length - 1];
                nav.selectOnDown = i < items.Length - 1 ? items[i + 1] : items[0];
                items[i].navigation = nav;
            }
        }

        public static void SelectFirst(params Selectable[] selectables)
        {
            foreach (Selectable s in selectables)
            {
                if (s != null && s.gameObject.activeInHierarchy)
                {
                    EnsureEventSystem();
                    EventSystem.current.SetSelectedGameObject(s.gameObject);
                    return;
                }
            }
        }
    }
}
