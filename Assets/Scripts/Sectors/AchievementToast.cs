using System.Collections.Generic;
using BlockFall.UI;
using UnityEngine;
using UnityEngine.UI;

namespace BlockFall.Sectors
{
    /// <summary>
    /// Achievement unlock toast: small pill bottom-right (clear of the
    /// top HUD row, the carried pill and the co-op/equipment corner),
    /// slides up, holds, fades. Uses unscaled time so it still plays
    /// over the sector-complete freeze and the pause panel.
    /// Queue-backed, so back-to-back unlocks show one at a time.
    /// Ensure() once (SectorRuntime and the sector select screen both
    /// call it); survives scene loads.
    /// </summary>
    public class AchievementToast : MonoBehaviour
    {
        public static AchievementToast Instance { get; private set; }

        readonly Queue<AchievementDef> queue = new Queue<AchievementDef>();
        RectTransform card;
        CanvasGroup group;
        Text titleText;
        Text bodyText;
        float showUntil;   // unscaled time
        bool showing;

        const float HoldSeconds = 3.2f;
        const float SlideSeconds = 0.35f;
        // Bottom-right corner on the HUD's 32px safe margin; pivot is
        // bottom-right, so these are the card's corner positions.
        static readonly Vector2 HiddenPos = new Vector2(-32f, -116f);
        static readonly Vector2 ShownPos = new Vector2(-32f, 32f);

        public static AchievementToast Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("BF_AchievementToast");
            DontDestroyOnLoad(go);
            return go.AddComponent<AchievementToast>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            Build();
            Achievements.Unlocked += OnUnlocked;
        }

        void OnDestroy()
        {
            Achievements.Unlocked -= OnUnlocked;
            if (Instance == this) Instance = null;
        }

        void OnUnlocked(AchievementDef def)
        {
            queue.Enqueue(def);
        }

        void Build()
        {
            Canvas canvas = BlockFallUI.MakeCanvas("BF_ToastCanvas", 40);
            canvas.transform.SetParent(transform, false);
            Vector2 br = new Vector2(1f, 0f);
            Image cardImage = BlockFallUI.PanelImage(canvas.transform,
                "ToastCard", new Color(0.08f, 0.10f, 0.14f, 0.88f), br,
                HiddenPos, new Vector2(430f, 100f));
            cardImage.raycastTarget = false;
            card = cardImage.rectTransform;
            card.pivot = br;
            card.anchoredPosition = HiddenPos;
            group = card.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            group.alpha = 0f;
            // Gold edge strip so it reads as a reward, not a warning.
            Image strip = BlockFallUI.PanelImage(card, "ToastStrip",
                new Color(1f, 0.82f, 0.20f), new Vector2(0f, 0.5f),
                new Vector2(12f, 0f), new Vector2(6f, 72f));
            strip.raycastTarget = false;
            titleText = BlockFallUI.Label(card, "ToastTitle",
                "ACHIEVEMENT UNLOCKED", 20, new Color(1f, 0.82f, 0.20f),
                new Vector2(0.5f, 0.5f), new Vector2(8f, 30f),
                new Vector2(372f, 28f), TextAnchor.MiddleLeft);
            titleText.raycastTarget = false;
            bodyText = BlockFallUI.Label(card, "ToastBody", "", 25,
                BlockFallUI.Cream, new Vector2(0.5f, 0.5f),
                new Vector2(8f, -14f), new Vector2(372f, 56f),
                TextAnchor.UpperLeft);
            bodyText.raycastTarget = false;
            bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bodyText.verticalOverflow = VerticalWrapMode.Overflow;
            foreach (Text t in new[] { titleText, bodyText })
            {
                Shadow shadow = t.GetComponent<Shadow>();
                if (shadow != null) Destroy(shadow);
            }
            card.gameObject.SetActive(false);
        }

        void Update()
        {
            float now = Time.unscaledTime;
            if (!showing && queue.Count > 0)
            {
                AchievementDef def = queue.Dequeue();
                bodyText.text = def.Name + " - " + def.Description;
                card.gameObject.SetActive(true);
                card.anchoredPosition = HiddenPos;
                showing = true;
                showUntil = now + SlideSeconds + HoldSeconds;
            }
            if (!showing) return;

            float remaining = showUntil - now;
            if (remaining <= 0f)
            {
                showing = false;
                card.gameObject.SetActive(false);
                return;
            }
            // Slide in, hold, slide out over the last SlideSeconds.
            float t = remaining > HoldSeconds
                ? 1f - (remaining - HoldSeconds) / SlideSeconds
                : remaining / SlideSeconds;
            t = Mathf.Clamp01(t);
            float eased = t * t * (3f - 2f * t);
            card.anchoredPosition = Vector2.Lerp(HiddenPos, ShownPos, eased);
            if (group != null) group.alpha = eased;
        }
    }
}
