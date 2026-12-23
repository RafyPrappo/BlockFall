using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// One-click setup: BlockFall > Apply Everything (Menu+Game).
/// Idempotent — safe to run twice. Removes its own previous BF_ objects,
/// hides the old hand-built UI, attaches the new builders/components,
/// retunes the playfield sizing, and fixes Build Settings order
/// (MainMenu first, GameScene second, SampleScene removed).
///
/// Sizing (Arrafy's correction — drop zone neither too small nor big):
/// 8 columns x 1.2 = 9.6 units wide, blockHeight 1.2, maxRows 7,
/// block visual 1.14, spawnY 8.2, camera design 16 x 9.6 focus y 4.8,
/// delivery zones centred x=+/-6.3 (~2.2 wide), ground resized to match.
/// </summary>
public static class BlockFallSetup
{
    const string MenuScene = "Assets/Scenes/MainMenu.unity";
    const string GameScene = "Assets/Scenes/GameScene.unity";

    [MenuItem("BlockFall/Apply Everything (Menu+Game)")]
    public static void ApplyEverything()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        ApplyMenu();
        ApplyGame();
        FixBuildSettings();
        EditorSceneManager.OpenScene(MenuScene);
        Debug.Log("[BlockFall] Apply Everything done. Press Play from MainMenu. " +
                  "Drop zone 8x1.2=9.6 wide, zones at x=+/-6.3, spawnY 8.2.");
        EditorUtility.DisplayDialog("BlockFall",
            "Setup applied to MainMenu + GameScene.\n\n" +
            "Press Play (MainMenu is open). Play/Settings/Quit, HUD, pause, " +
            "game over, background and gameplay wiring are live.\n\n" +
            "Safe to run this menu again any time.", "OK");
    }

    [MenuItem("BlockFall/Apply Main Menu Only")]
    public static void ApplyMenuOnly()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        ApplyMenu();
        EditorSceneManager.OpenScene(MenuScene);
    }

    [MenuItem("BlockFall/Apply Game Scene Only")]
    public static void ApplyGameOnly()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        ApplyGame();
        EditorSceneManager.OpenScene(GameScene);
    }

    // ---------- MainMenu ----------

    static void ApplyMenu()
    {
        Scene scene = EditorSceneManager.OpenScene(MenuScene);
        CleanBFObjects();
        HideByName("Canvas");       // old hand-built menu UI
        HideByName("MenuManager");  // old MainMenu.cs driver

        GameObject bg = new GameObject("BF_Background");
        WarehouseBackground warehouse = bg.AddComponent<WarehouseBackground>();
        warehouse.showZonePads = false; // menu: eye + shelves, no delivery pads

        GameObject menu = new GameObject("BF_MainMenu");
        menu.AddComponent<MainMenuUI>();

        Camera cam = Camera.main;
        if (cam != null)
        {
            cam.orthographic = true;
            cam.orthographicSize = 4.8f;
            cam.transform.position = new Vector3(0f, 4.8f, -10f);
            cam.backgroundColor = new Color(0.10f, 0.13f, 0.19f);
        }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    // ---------- GameScene ----------

    static void ApplyGame()
    {
        Scene scene = EditorSceneManager.OpenScene(GameScene);
        CleanBFObjects();
        HideByName("Canvas"); // old HUD skeleton (Score/Gears hardcoded)

        // Playfield sizing: single source of truth on GridManager.
        GridManager grid = Object.FindFirstObjectByType<GridManager>();
        if (grid != null)
        {
            grid.columns = 8;
            grid.maxRows = 7;
            grid.columnWidth = 1.2f;
            grid.blockHeight = 1.2f;
            grid.groundY = 0.15f;
            EditorUtility.SetDirty(grid);
        }

        BlockSpawner spawner = Object.FindFirstObjectByType<BlockSpawner>();
        if (spawner != null)
        {
            spawner.spawnY = 8.2f;
            spawner.spawnInterval = 2f;
            EditorUtility.SetDirty(spawner);
        }

        CameraFitter fitter = Object.FindFirstObjectByType<CameraFitter>();
        if (fitter != null)
        {
            fitter.designWidth = 16f;
            fitter.designHeight = 9.6f;
            fitter.focusPoint = new Vector2(0f, 4.8f);
            EditorUtility.SetDirty(fitter);
        }
        Camera cam = Camera.main;
        if (cam != null) cam.backgroundColor = new Color(0.10f, 0.13f, 0.19f);

        // Ground: span the 16-wide design rect, top face at y=0.15.
        GameObject ground = GameObject.Find("Ground");
        if (ground != null)
        {
            ground.transform.position = new Vector3(0f, 0f, 0f);
            ground.transform.localScale = new Vector3(16.4f, 0.3f, 1f);
        }

        // Delivery zones: centred +/-6.3, ~2.2 wide, visuals resized.
        PlaceZone("LeftZone", -6.3f);
        PlaceZone("RightZone", 6.3f);

        // Player: Sorter visual + animator + status + interactor.
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            SorterVisualBuilder visual = Ensure<SorterVisualBuilder>(player);
            visual.hideExistingRenderers = true;
            Ensure<SorterAnimator>(player);
            Ensure<PlayerStatus>(player);
            PlayerInteractor interactor = Ensure<PlayerInteractor>(player);
            interactor.zoneHalfWidth = 1.15f;
            PlayerController controller = player.GetComponent<PlayerController>();
            if (controller != null)
            {
                controller.jumpForce = 7.6f; // clears 2 blocks (2.4u)
                controller.groundCheckDistance = 0.9f; // scene value 0.75 is too short: jump/catch/push never register grounded
                EditorUtility.SetDirty(controller);
            }
            // Keep the player inside the 16-wide field.
            Rigidbody rb = player.GetComponent<Rigidbody>();
            if (rb != null) rb.constraints = RigidbodyConstraints.FreezePositionZ
                                           | RigidbodyConstraints.FreezeRotation;
        }

        GameObject gm = new GameObject("BF_GameManager");
        gm.AddComponent<GameManager>();
        GameObject hud = new GameObject("BF_HUD");
        hud.AddComponent<GameHUD>();
        GameObject bg = new GameObject("BF_Background");
        WarehouseBackground warehouse = bg.AddComponent<WarehouseBackground>();
        warehouse.showZonePads = true;
        warehouse.zoneCenterX = 6.3f;
        warehouse.zoneWidth = 2.2f;
        warehouse.dropZoneHalfWidth = 4.8f;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    static void PlaceZone(string name, float x)
    {
        GameObject zone = GameObject.Find(name);
        if (zone == null)
        {
            zone = new GameObject(name);
        }
        zone.transform.position = new Vector3(x, 0f, 0f);
        BoxCollider zoneCol = zone.GetComponent<BoxCollider>();
        if (zoneCol != null)
        {
            zoneCol.isTrigger = true;
            zoneCol.size = new Vector3(2.2f, 3f, 1f);
            EditorUtility.SetDirty(zoneCol);
        }
        foreach (Transform child in zone.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == "ZoneVisual")
            {
                child.localPosition = new Vector3(0f, 0.05f, 0f);
                child.localScale = new Vector3(2.2f, 0.1f, 1f);
            }
        }
    }

    // ---------- helpers ----------

    static T Ensure<T>(GameObject go) where T : Component
    {
        T c = go.GetComponent<T>();
        return c != null ? c : go.AddComponent<T>();
    }

    static void HideByName(string name)
    {
        GameObject go = GameObject.Find(name);
        if (go != null) go.SetActive(false);
    }

    /// <summary>Remove objects from a previous Apply run (BF_ prefix).</summary>
    static void CleanBFObjects()
    {
        foreach (GameObject go in Object.FindObjectsByType<GameObject>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (go != null && go.name.StartsWith("BF_")
                && go.transform.parent == null)
                Object.DestroyImmediate(go);
        }
    }

    static void FixBuildSettings()
    {
        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(MenuScene, true),
            new EditorBuildSettingsScene(GameScene, true),
        };
    }
}
