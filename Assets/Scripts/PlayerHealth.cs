using BlockFall.Audio;
using BlockFall.Effects;
using BlockFall.Feel;
using BlockFall.Gameplay;
using BlockFall.Input;
using UnityEngine.UI;
using UnityEngine;

namespace BlockFall.Character
{

    public class PlayerHealth : MonoBehaviour
    {
        public int maxHP = 10;
        public int currentHP;

        [Header("HUD (legacy scene boxes, hidden at runtime)")]
        [Tooltip("Old segmented HP boxes baked into GameScene. GameHUD's " +
                 "rounded health bar replaced them; Start hides these so " +
                 "only the new bar shows. Field kept for scene compat.")]
        public Image[] hpBoxes;
        public Color fullColor  = new Color(0.3f, 1f, 0.4f);
        public Color emptyColor = new Color(0.15f, 0.15f, 0.15f, 0.5f);

        float invulnUntil;
        public bool IsInvulnerable { get { return Time.time < invulnUntil; } }
        private void Start()
        {
            currentHP = maxHP;
            if (hpBoxes != null)
                for (int i = 0; i < hpBoxes.Length; i++)
                    if (hpBoxes[i] != null)
                        hpBoxes[i].gameObject.SetActive(false);
            UpdateHUD();
        }

        /// <summary>major=false for status ticks (burn, radiation bite):
        /// soft sting only, no hit-stop/shake/combo loss every second.</summary>
        public void TakeDamage(int amount, bool major = true)
        {
            if (amount <= 0 || currentHP <= 0) return;
            if (major && IsInvulnerable) return; // i-frames: one falling box, one hit
            if (major) invulnUntil = Time.time + 0.9f;
            currentHP = Mathf.Max(0, currentHP - amount);
            UpdateHUD();
            SorterAnimator anim = GetComponent<SorterAnimator>();
            if (anim != null) anim.PlayHurt();
            if (major)
            {
                AudioManager.SfxAt(SfxId.Hurt, transform.position, 1f);
                AudioManager.Ensure().DuckMusic(0.45f, 0.45f);
                CameraShake.AddTrauma(0.45f + 0.10f * Mathf.Max(0, amount - 1));
                HitStop.Freeze(0.06f, 0.08f);
                PlayerInputReader.RumbleNow(0.70f, 0.50f, 0.25f);
                ComboTracker.Ensure().ResetCombo(true, transform.position);
            }
            else
            {
                AudioManager.SfxAt(SfxId.Hurt, transform.position, 0.45f, 1.25f);
                CameraShake.AddTrauma(0.10f);
            }
            BlockFallEffects.HurtBurst(transform.position + Vector3.up * 0.8f);
            BlockFallEffects.FloatingText(transform.position + Vector3.up * 1.5f,
                "-" + amount, new Color(1f, 0.4f, 0.35f), 1f);
            if (currentHP <= 0)
                Die();
        }

        public void Heal(int amount)
        {
            currentHP = Mathf.Min(maxHP, currentHP + amount);
            UpdateHUD();
            AudioManager.SfxAt(SfxId.CompanionHappy, transform.position, 0.5f, 1.15f);
        }

        private void UpdateHUD()
        {
            // No-op: GameHUD polls currentHP/maxHP and paints the modern
            // health bar. Legacy hpBoxes are hidden in Start (above).
        }

        private void Die()
        {
            Debug.Log("Player died");
            GameManager gm = GameManager.Instance;
            if (gm != null) gm.GameOver(); // panel with Restart/Menu (GameHUD)
            else UnityEngine.SceneManagement.SceneManager.LoadScene(
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
        }
    }
}
