using UnityEngine;
using UnityEngine.UI;

public class PlayerHealth : MonoBehaviour
{
    public int maxHP = 10;
    public int currentHP;

    [Header("HUD")]
    public Image[] hpBoxes;
    public Color fullColor  = new Color(0.3f, 1f, 0.4f);
    public Color emptyColor = new Color(0.15f, 0.15f, 0.15f, 0.5f);

    private void Start()
    {
        currentHP = maxHP;
        UpdateHUD();
    }

    public void TakeDamage(int amount)
    {
        if (amount <= 0 || currentHP <= 0) return;
        currentHP = Mathf.Max(0, currentHP - amount);
        UpdateHUD();
        SorterAnimator anim = GetComponent<SorterAnimator>();
        if (anim != null) anim.PlayHurt();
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
    }

    private void UpdateHUD()
    {
        if (hpBoxes == null) return;
        for (int i = 0; i < hpBoxes.Length; i++)
        {
            hpBoxes[i].color = (i < currentHP) ? fullColor : emptyColor;
        }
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
