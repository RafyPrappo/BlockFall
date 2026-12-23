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
        public static readonly Color Ink = new Color(0.10f, 0.12f, 0.16f, 0.92f);
        public static readonly Color Panel = new Color(0.13f, 0.17f, 0.24f, 0.95f);
        public static readonly Color Accent = new Color(1f, 0.62f, 0.16f);      // hi-vis orange
        public static readonly Color AccentBlue = new Color(0.30f, 0.65f, 1f);  // Bolts blue
        public static readonly Color Cream = new Color(0.98f, 0.95f, 0.88f);
        public static readonly Color Dim = new Color(0.75f, 0.80f, 0.88f);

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
                const int size = 64, radius = 18;
                Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        int dx = Mathf.Max(radius - x, x - (size - 1 - radius), 0);
                        int dy = Mathf.Max(radius - y, y - (size - 1 - radius), 0);
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        float a = Mathf.Clamp01(radius - d + 0.5f);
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
            scaler.matchWidthOrHeight = 0f; // width-fit: HUD never clips sides in Free Aspect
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
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            Shadow shadow = rt.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.55f);
            shadow.effectDistance = new Vector2(2f, -3f);
            return t;
        }

        /// <summary>Chunky button: hover/select scales up + brightens.</summary>
        public static Button ChunkyButton(Transform parent, string name, string label,
            Vector2 anchor, Vector2 pos, Vector2 size, Color baseColor, UnityAction onClick,
            int fontSize = 40)
        {
            Image img = PanelImage(parent, name, baseColor, anchor, pos, size);
            Button btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            ColorBlock colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f);
            colors.selectedColor = new Color(1.15f, 1.15f, 1.15f);
            colors.pressedColor = new Color(0.85f, 0.85f, 0.85f);
            colors.fadeDuration = 0.08f;
            btn.colors = colors;
            // Every chunky button clicks (UI bus, throttled in AudioManager
            // so pause-toggle + button in the same frame don't double).
            btn.onClick.AddListener(() => BlockFall.Audio.AudioManager.UiClick());
            if (onClick != null) btn.onClick.AddListener(onClick);

            Label(img.transform, "Label", label, fontSize,
                baseColor == Accent ? Ink : Cream,
                new Vector2(0.5f, 0.5f), Vector2.zero, size);

            // Scale pop on hover/select (mouse + controller alike).
            EventTrigger trigger = img.gameObject.AddComponent<EventTrigger>();
            AddTrigger(trigger, EventTriggerType.PointerEnter,
                () => { img.transform.localScale = Vector3.one * 1.06f; btn.Select(); });
            AddTrigger(trigger, EventTriggerType.PointerExit,
                () => img.transform.localScale = Vector3.one);
            AddTrigger(trigger, EventTriggerType.Select,
                () => img.transform.localScale = Vector3.one * 1.06f);
            AddTrigger(trigger, EventTriggerType.Deselect,
                () => img.transform.localScale = Vector3.one);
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
            Label(parent, name + "Label", label, 32, Cream, anchor,
                pos + new Vector2(-330f, 0f), new Vector2(300f, 50f), TextAnchor.MiddleRight);
            RectTransform rt = Rect(parent, name, anchor, anchor,
                pos + new Vector2(60f, 0f), new Vector2(420f, 36f));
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
            return slider;
        }

        public static Button CycleButton(Transform parent, string name, string label,
            Vector2 anchor, Vector2 pos, System.Func<string> valueText, UnityAction onCycle)
        {
            Label(parent, name + "Label", label, 32, Cream, anchor,
                pos + new Vector2(-330f, 0f), new Vector2(300f, 50f), TextAnchor.MiddleRight);
            Button btn = ChunkyButton(parent, name, valueText(), anchor,
                pos + new Vector2(60f, 0f), new Vector2(420f, 64f),
                new Color(0.22f, 0.28f, 0.38f), null, 32);
            btn.onClick.AddListener(() =>
            {
                onCycle();
                Text t = btn.GetComponentInChildren<Text>();
                if (t != null) t.text = valueText();
            });
            return btn;
        }

        public static void SelectFirst(params Selectable[] selectables)
        {
            foreach (Selectable s in selectables)
            {
                if (s != null && s.gameObject.activeInHierarchy)
                {
                    EventSystem.current.SetSelectedGameObject(s.gameObject);
                    return;
                }
            }
        }
    }
}
