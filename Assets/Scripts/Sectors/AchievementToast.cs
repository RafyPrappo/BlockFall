using System.Collections.Generic;
using BlockFall.UI;
using UnityEngine;
using UnityEngine.UI;

namespace BlockFall.Sectors
{
    /// <summary>
    /// Achievement unlock toast: slides in at top-centre, holds, fades.
    /// Uses unscaled time so it still plays over the sector-complete
    /// freeze and the pause panel. Queue-backed, so back-to-back
    /// unlocks show one at a time. Ensure() once (SectorRuntime and
    /// the sector select screen both call it); survives scene loads.
    /// </summary>
    public class AchievementToast : MonoBehaviour
    {
        public static AchievementToast Instance { get; private set; }

        readonly Queue<AchievementDef> queue = new Queue<AchievementDef>();
        RectTransform card;
        Text titleText;
        Text bodyText;
        float showUntil;   // unscaled time
        bool showing;

        const float HoldSeconds = 3.2f;
        const float SlideSeconds = 0.35f;
        static readonly Vector2 HiddenPos = new Vector2(0f, 90f);
        static readonly Vector2 ShownPos = new Vector2(0f, -120f);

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
            Vector2 tc = new Vector2(0.5f, 1f);
            Image cardImage = BlockFallUI.PanelImage(canvas.transform,
                "ToastCard", BlockFallUI.Panel, tc, HiddenPos,
                new Vector2(640f, 130f));
            cardImage.raycastTarget = false;
            card = cardImage.rectTransform;
            // Gold edge strip so it reads as a reward, not a warning.
            Image strip = BlockFallUI.PanelImage(card, "ToastStrip",
                new Color(1f, 0.82f, 0.20f), new Vector2(0f, 0.5f),
                new Vector2(14f, 0f), new Vector2(16f, 104f));
            strip.raycastTarget = false;
            titleText = BlockFallUI.Label(card, "ToastTitle",
                "ACHIEVEMENT UNLOCKED", 26, new Color(1f, 0.82f, 0.20f),
                new Vector2(0.5f, 0.5f), new Vector2(10f, 38f),
                new Vector2(560f, 36f));
            bodyText = BlockFallUI.Label(card, "ToastBody", "", 34,
                BlockFallUI.Cream, new Vector2(0.5f, 0.5f),
                new Vector2(10f, -18f), new Vector2(580f, 52f));
            bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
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
        }
    }
}
