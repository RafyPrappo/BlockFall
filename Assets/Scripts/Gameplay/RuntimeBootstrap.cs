using BlockFall.Character;
using BlockFall.Companions;
using BlockFall.Environment;
using BlockFall.Input;
using BlockFall.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BlockFall.Gameplay
{
    /// <summary>
    /// Play must work from a fresh/reset checkout WITHOUT running
    /// BlockFall > Apply Everything first. The committed scenes contain
    /// no BF_ objects (Apply creates them in the editor and that scene
    /// state is not in git), so pressing Play after a reset used to show
    /// the raw scene: brown clear colour, white capsule Player, the old
    /// hand-built Canvas HUD (heart / 154 / 86), no backdrop, no
    /// companions. This bootstrap creates every core object at runtime
    /// if (and only if) it is missing, so Apply-applied scenes are
    /// untouched and un-applied scenes still play correctly.
    /// </summary>
    public static class RuntimeBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Bootstrap(SceneManager.GetActiveScene());
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Bootstrap(scene);
        }

        static void Bootstrap(Scene scene)
        {
            bool isGame = Object.FindFirstObjectByType<GridManager>() != null
                          || GameObject.FindGameObjectWithTag("Player") != null;
            bool isMenu = !isGame && scene.name.Contains("Menu");
            if (!isGame && !isMenu) return;

            // Old hand-built UI never shows over the real HUD/menu.
            Hide("Canvas");
            Hide("MenuManager");

            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.orthographic = true;
                cam.orthographicSize = 4.5f; // 16x9 arena framing
                cam.transform.position = new Vector3(0f, 4.35f, -10f);
                cam.backgroundColor = new Color(0.10f, 0.13f, 0.19f);
            }

            EnsureBackground(showPads: isGame);

            if (isMenu)
            {
                if (Object.FindFirstObjectByType<MainMenuUI>() == null)
                    new GameObject("BF_MainMenu").AddComponent<MainMenuUI>();
                return;
            }

            // Game scene core, only what is missing.
            if (Object.FindFirstObjectByType<GameManager>() == null)
                new GameObject("BF_GameManager").AddComponent<GameManager>();
            if (Object.FindFirstObjectByType<GameHUD>() == null)
                new GameObject("BF_HUD").AddComponent<GameHUD>();

            // Ground/zone visuals are collider-only; the dark floor and
            // pads are drawn by WarehouseBackground. Their default-white
            // renderers were the white band / pale slabs.
            HideRenderers("Ground");
            foreach (string zone in new[] { "LeftZone", "RightZone" })
            {
                GameObject z = GameObject.Find(zone);
                if (z == null) continue;
                // Delivery zones move outward with the companions:
                // more play space, no dead strip behind them.
                Vector3 zp = z.transform.position;
                zp.x = zone == "LeftZone" ? -7.30f : 7.30f;
                z.transform.position = zp;
                foreach (Transform child in
                         z.GetComponentsInChildren<Transform>(true))
                    if (child.name == "ZoneVisual")
                        foreach (Renderer r in
                                 child.GetComponentsInChildren<Renderer>(true))
                            r.enabled = false;
            }

            EnsurePlayer();
            EnsureCompanion<RustyVisualBuilder, RustyCompanion>(
                "BF_Rusty", new Vector3(-7.50f, 0.15f, 0.55f), -16f);
            EnsureCompanion<BoltsVisualBuilder, BoltsCompanion>(
                "BF_Bolts", new Vector3(7.50f, 0.15f, 0.55f), 16f);
            if (Object.FindFirstObjectByType<DroneController>() == null)
            {
                GameObject drone = new GameObject("BF_Drone");
                drone.transform.position = new Vector3(0f, 7.6f, 0.3f);
                drone.AddComponent<DroneController>();
            }
        }

        static void EnsureBackground(bool showPads)
        {
            if (Object.FindFirstObjectByType<WarehouseBackground>() != null)
                return;
            // Inactive first so fields are set before Awake builds.
            GameObject bg = new GameObject("BF_Background");
            bg.SetActive(false);
            WarehouseBackground warehouse =
                bg.AddComponent<WarehouseBackground>();
            warehouse.showZonePads = showPads;
            warehouse.zoneCenterX = 7.30f;
            warehouse.zoneWidth = 1.6f;
            warehouse.dropZoneHalfWidth = 5.225f;
            bg.SetActive(true);
        }

        static void EnsurePlayer()
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player == null) return;

            if (player.GetComponent<SorterVisualBuilder>() == null)
            {
                // Inactive first: hideExistingRenderers/visualScale must
                // be set before Awake builds, or the white capsule shows
                // through/behind the sprite.
                bool wasActive = player.activeSelf;
                player.SetActive(false);
                SorterVisualBuilder visual =
                    player.AddComponent<SorterVisualBuilder>();
                visual.hideExistingRenderers = true;
                visual.visualScale = 1.18f;
                player.SetActive(wasActive);
            }
            else
            {
                // Applied scene: capsule renderer must stay hidden even
                // if a stale serialized flag left it on.
                foreach (Renderer r in player.GetComponents<Renderer>())
                    r.enabled = false;
            }

            if (player.GetComponent<SorterAnimator>() == null)
                player.AddComponent<SorterAnimator>();
            if (player.GetComponent<PlayerStatus>() == null)
                player.AddComponent<PlayerStatus>();
            if (player.GetComponent<PlayerInputReader>() == null)
                player.AddComponent<PlayerInputReader>();
            if (player.GetComponent<PlayerInteractor>() == null)
                player.AddComponent<PlayerInteractor>();
        }

        static void EnsureCompanion<TVisual, TCompanion>(
            string name, Vector3 pos, float yaw)
            where TVisual : Component where TCompanion : Component
        {
            TVisual existing = Object.FindFirstObjectByType<TVisual>();
            if (existing != null)
            {
                // Applied scenes keep old companion positions; always
                // pin them to the current outward spots.
                existing.transform.position = pos;
                return;
            }
            GameObject go = new GameObject(name);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            go.AddComponent<TVisual>();
            go.AddComponent<CompanionAnimator>();
            go.AddComponent<TCompanion>();
        }

        static void Hide(string name)
        {
            GameObject go = GameObject.Find(name);
            if (go != null) go.SetActive(false);
        }

        static void HideRenderers(string name)
        {
            GameObject go = GameObject.Find(name);
            if (go == null) return;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
                r.enabled = false;
        }
    }
}
