using UnityEngine.SceneManagement;
using UnityEngine;

namespace BlockFall.UI
{

    public class MainMenu : MonoBehaviour
    {
        [Header("Panels")]
        public GameObject mainMenuPanel;
        public GameObject settingsPanel;

        private void Start()
        {
            // Make sure settings is hidden when game starts
            if (settingsPanel != null) settingsPanel.SetActive(false);
        }

        public void PlayGame()
        {
            SceneManager.LoadScene("GameScene");
        }

        public void OpenSettings()
        {
            if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
            if (settingsPanel != null) settingsPanel.SetActive(true);
        }

        public void CloseSettings()
        {
            if (settingsPanel != null) settingsPanel.SetActive(false);
            if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
        }

        public void QuitGame()
        {
            Application.Quit();
            Debug.Log("Quit Game!");
        }
    }
}
