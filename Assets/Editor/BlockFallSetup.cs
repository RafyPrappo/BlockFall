using BlockFall.Audio;
using BlockFall.Boxes;
using BlockFall.Character;
using BlockFall.Companions;
using BlockFall.Config;
using BlockFall.Enemies;
using BlockFall.Environment;
using BlockFall.Equipment;
using BlockFall.Feel;
using BlockFall.Gameplay;
using BlockFall.Input;
using BlockFall.Sectors;
using BlockFall.UI;
using BlockFall.Upgrades;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace BlockFall.Editor
{

    /// <summary>
    /// One-click setup: BlockFall > Apply Everything (Menu+Game).
    /// Idempotent — safe to run twice. Removes its own previous BF_ objects,
    /// hides the old hand-built UI, attaches the new builders/components,
    /// retunes the playfield sizing, and fixes Build Settings order
    /// (MainMenu first, GameScene second, SampleScene removed).
    ///
    /// Sizing (depth pass — boxes smaller vs the Sorter, more space;
    /// arena-fills-screen pass — camera tightened from the 20.8 x 11.7
    /// spacious rect, grid/zones/clamp untouched):
    /// 11 columns x 0.95 = 10.45 units wide, blockHeight 0.95,
    /// maxRows 7, block visual/collider 0.88, spawnY 8.2, camera
    /// design 18.0 x 10.125 focus y 4.8125, Sorter visualScale 1.18,
    /// delivery zones centred x=+/-6.6 (~2.2 wide), companions
    /// x=+/-6.85, ground spans past the rect. Re-running Apply is the
    /// migration for old scenes: it rewrites the serialized
    /// CameraFitter (and menu camera) to the current rect; runtime
    /// PlayfieldWidthConfig.ApplyCameraFraming does the same on scene
    /// load even if Apply was never re-run.
    ///
    /// v2 (professional pass): also creates the ScriptableObject config
    /// assets under Assets/_Project/Config if missing (GameConfig +
    /// one BoxData per box type, seeded with today's tuning — assigning
    /// them changes no behaviour until deliberately tuned) and a global
    /// post-processing Volume (ColorAdjustments grade ONLY — Bloom /
    /// Vignette / DoF / MotionBlur / ChromaticAberration / FilmGrain are
    /// stripped on every Apply: they read as blur over the flat unlit
    /// art). Cameras get MSAA on and FXAA/TAA off (both smear edges),
    /// and the URP asset is pinned to render scale >= 1 with 4x MSAA.
    /// Renderer stays the URP 2D
    /// renderer this pass (see README "Renderer decision"); grounding
    /// shadows are blob shadows, not shadow maps.
    ///
    /// Companions/feel pass: also spawns Rusty + Bolts + the drop drone
    /// (BF_Rusty / BF_Bolts / BF_Drone), the audio + feel singletons
    /// (BF_AudioManager / BF_CameraShake / BF_HitStop / BF_ComboTracker /
    /// BF_FeelDirector, plus BF_AudioManager in the menu) and the
    /// PlayerInputReader on the Player. Every spawned object is BF_
    /// prefixed at scene root, so CleanBFObjects removes the previous
    /// run's copies and re-running stays idempotent; the singletons also
    /// auto-create at runtime via Ensure() if setup was never run.
    ///
    /// Expansion pass: GameScene also gets the co-op manager, enemy
    /// director + Optimizer taunts, sector runtime, upgrade applier +
    /// run-choice system and equipment effects; the menu gets the
    /// upgrade/equipment systems its shops need. All of these also
    /// self-bootstrap at runtime (Ensure()/scene hooks), so the scene
    /// copies are for visibility and Inspector tuning, and their
    /// Ensure() de-duplication keeps exactly one live instance.
    /// </summary>
    public static class BlockFallSetup
    {
        const string MenuScene = "Assets/Scenes/MainMenu.unity";
        const string GameScene = "Assets/Scenes/GameScene.unity";
        const string ConfigFolder = "Assets/_Project/Config";
        const string GameConfigPath = ConfigFolder + "/GameConfig.asset";
        const string PostProfilePath = ConfigFolder + "/BF_PostProfile.asset";

        [MenuItem("BlockFall/Apply Everything (Menu+Game)")]
        public static void ApplyEverything()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            ApplyMenu();
            ApplyGame();
            FixBuildSettings();
            EditorSceneManager.OpenScene(MenuScene);
            Debug.Log("[BlockFall] Apply Everything done. Press Play from MainMenu. " +
                      "Drop zone 11x0.95=10.45 wide, zones at x=+/-6.6, spawnY 8.2, " +
                      "camera 18.0x10.125 focus y 4.8125. " +
                      "Expansion systems wired (sectors, boss, enemies, " +
                      "upgrades, equipment, co-op).");
            EditorUtility.DisplayDialog("BlockFall",
                "Setup applied to MainMenu + GameScene.\n\n" +
                "Press Play (MainMenu is open). Play/Settings/Quit, HUD, pause, " +
                "game over, background, Rusty, Bolts, the drop drone, audio/feel " +
                "and gameplay wiring are live.\n\n" +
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
            DeleteStaleFloorGuides();
            HideByName("Canvas");       // old hand-built menu UI
            HideByName("MenuManager");  // old MainMenu.cs driver

            GameObject bg = new GameObject("BF_Background");
            WarehouseBackground warehouse = bg.AddComponent<WarehouseBackground>();
            warehouse.showZonePads = false; // menu: eye + shelves, no delivery pads

            GameObject menu = new GameObject("BF_MainMenu");
            menu.AddComponent<MainMenuUI>();

            // Menu music/ambience/clicks (DontDestroyOnLoad at runtime, so
            // it carries into GameScene; the game scene copy then dedupes).
            GameObject menuAudio = new GameObject("BF_AudioManager");
            menuAudio.AddComponent<AudioManager>();

            // Expansion systems the menu shops/flows use. Each also
            // self-bootstraps at runtime; scene copies keep them
            // visible/tunable and Ensure() de-duplicates. Equipment
            // effects/shop are DontDestroyOnLoad and carry into the run.
            AddSystem<UpgradeApplier>("BF_UpgradeApplier");
            AddSystem<RunUpgradeSystem>("BF_RunUpgradeSystem");
            AddSystem<EquipmentEffects>("BF_EquipmentEffects");
            AddSystem<EquipmentShopUI>("BF_EquipmentShop");

            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.orthographic = true;
                cam.orthographicSize = 5.0625f; // 18.0x10.125 arena framing, matches GameScene
                cam.transform.position = new Vector3(0f, 4.8125f, -10f);
                cam.backgroundColor = new Color(0.10f, 0.13f, 0.19f);
                SharpenCamera(cam);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        // ---------- GameScene ----------

        static void ApplyGame()
        {
            Scene scene = EditorSceneManager.OpenScene(GameScene);
            CleanBFObjects();
            DeleteStaleFloorGuides();
            HideByName("Canvas"); // old HUD skeleton (Score/Gears hardcoded)

            GameConfig config = EnsureConfigAssets();

            // Playfield sizing: GameConfig asset is the source of truth
            // (defaults = the settled 11 x 0.95 = 10.45 drop zone).
            GridManager grid = Object.FindFirstObjectByType<GridManager>();
            if (grid != null)
            {
                config.ApplyTo(grid);
                EditorUtility.SetDirty(grid);
            }

            BlockSpawner spawner = Object.FindFirstObjectByType<BlockSpawner>();
            if (spawner != null)
            {
                spawner.config = config;
                config.ApplyTo(spawner);
                EditorUtility.SetDirty(spawner);
            }

            CameraFitter fitter = Object.FindFirstObjectByType<CameraFitter>();
            if (fitter != null)
            {
                fitter.designWidth = 18.0f;
                fitter.designHeight = 10.125f;
                fitter.focusPoint = new Vector2(0f, 4.8125f);
                EditorUtility.SetDirty(fitter);
            }
            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.backgroundColor = new Color(0.10f, 0.13f, 0.19f);
                SharpenCamera(cam);
            }
            EnsureGlobalVolume();

            // Ground: span past the 18.0-wide design rect, top face
            // y=0.15. Collider only — the cube's default-white renderer
            // was the white band across the floor, so hide every
            // renderer on it; WarehouseBackground.BuildFloor draws the
            // actual (dark) floor behind gameplay.
            GameObject ground = GameObject.Find("Ground");
            if (ground != null)
            {
                ground.transform.position = new Vector3(0f, 0f, 0f);
                ground.transform.localScale = new Vector3(21.6f, 0.3f, 1f);
                foreach (Renderer r in
                         ground.GetComponentsInChildren<Renderer>(true))
                {
                    r.enabled = false;
                    EditorUtility.SetDirty(r);
                }
                EditorUtility.SetDirty(ground);
            }

            // Delivery zones: centred +/-6.6, ~2.2 wide, visuals resized.
            PlaceZone("LeftZone", -6.6f);
            PlaceZone("RightZone", 6.6f);

            // Player: Sorter visual + animator + status + interactor.
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player != null)
            {
                SorterVisualBuilder visual = Ensure<SorterVisualBuilder>(player);
                visual.hideExistingRenderers = true;
                // Smaller-vs-stage visual (feet stay planted, collider unchanged).
                // Set explicitly: an already-serialized component would
                // otherwise keep the old scale on re-run.
                visual.visualScale = 1.18f;
                EditorUtility.SetDirty(visual);
                Ensure<SorterAnimator>(player);
                Ensure<PlayerStatus>(player);
                Ensure<PlayerInputReader>(player); // Input System actions + rumble
                PlayerInteractor interactor = Ensure<PlayerInteractor>(player);
                interactor.zoneHalfWidth = 1.15f;
                PlayerController controller = player.GetComponent<PlayerController>();
                if (controller != null)
                {
                    controller.jumpForce = 7.6f; // clears 3 blocks (2.85u)
                    controller.groundCheckDistance = 0.9f; // scene value 0.75 is too short: jump/catch/push never register grounded
                    EditorUtility.SetDirty(controller);
                }
                // Keep the player inside the playfield (clamp x +/-7.825).
                Rigidbody rb = player.GetComponent<Rigidbody>();
                if (rb != null) rb.constraints = RigidbodyConstraints.FreezePositionZ
                                               | RigidbodyConstraints.FreezeRotation;
            }

            GameObject gm = new GameObject("BF_GameManager");
            GameManager gameManager = gm.AddComponent<GameManager>();
            gameManager.config = config;
            config.ApplyTo(gameManager);
            GameObject hud = new GameObject("BF_HUD");
            hud.AddComponent<GameHUD>();

            // Audio + feel singletons (each also auto-creates at runtime
            // via Ensure() if this setup was never run; CleanBFObjects
            // above removes previous copies, so re-running stays idempotent).
            GameObject audio = new GameObject("BF_AudioManager");
            audio.AddComponent<AudioManager>();
            GameObject shake = new GameObject("BF_CameraShake");
            shake.AddComponent<CameraShake>();
            GameObject hitStop = new GameObject("BF_HitStop");
            hitStop.AddComponent<HitStop>();
            GameObject combo = new GameObject("BF_ComboTracker");
            combo.AddComponent<ComboTracker>();
            GameObject feel = new GameObject("BF_FeelDirector");
            feel.AddComponent<FeelDirector>();

            GameObject bg = new GameObject("BF_Background");
            WarehouseBackground warehouse = bg.AddComponent<WarehouseBackground>();
            warehouse.showZonePads = true;
            warehouse.zoneCenterX = 6.6f;
            warehouse.zoneWidth = 2.2f;
            warehouse.dropZoneHalfWidth = 5.225f;

            // Companions + drop drone. BF_ prefixed, so CleanBFObjects above
            // removes the previous run's copies: re-running stays idempotent.
            // Companions stand just behind/outside their zone pads (z = 0.55)
            // so the player delivers in front of them, angled toward centre.
            GameObject rusty = new GameObject("BF_Rusty");
            rusty.transform.position = new Vector3(-6.85f, 0.15f, 0.55f);
            rusty.transform.rotation = Quaternion.Euler(0f, -16f, 0f);
            rusty.AddComponent<RustyVisualBuilder>();
            rusty.AddComponent<CompanionAnimator>();
            rusty.AddComponent<RustyCompanion>();

            GameObject bolts = new GameObject("BF_Bolts");
            bolts.transform.position = new Vector3(6.85f, 0.15f, 0.55f);
            bolts.transform.rotation = Quaternion.Euler(0f, 16f, 0f);
            bolts.AddComponent<BoltsVisualBuilder>();
            bolts.AddComponent<CompanionAnimator>();
            bolts.AddComponent<BoltsCompanion>();

            // Delivery-drone fleet: no visual of its own. Each box gets
            // a pooled courier that flies in from far off-screen
            // gripping it, drops it over its column and flies away.
            GameObject drone = new GameObject("BF_Drone");
            drone.transform.position = new Vector3(0f, 9.0f, 0.3f);
            drone.AddComponent<DroneController>();

            // Expansion systems. All BF_ roots, so CleanBFObjects
            // above keeps re-runs idempotent; every one also
            // self-bootstraps at runtime if setup was never run, and
            // Ensure()/singleton checks keep exactly one live copy.
            AddSystem<CoopManager>("BF_CoopManager");
            AddSystem<EnemyDirector>("BF_EnemyDirector");
            AddSystem<TauntSystem>("BF_TauntSystem");
            AddSystem<SectorRuntime>("BF_SectorRuntime");
            AddSystem<UpgradeApplier>("BF_UpgradeApplier");
            AddSystem<RunUpgradeSystem>("BF_RunUpgradeSystem");
            AddSystem<EquipmentEffects>("BF_EquipmentEffects");
            AddSystem<EquipmentShopUI>("BF_EquipmentShop");

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        // ---------- config assets + post-processing (v2) ----------

        /// <summary>
        /// Create Assets/_Project/Config/GameConfig.asset and one
        /// BoxData_&lt;Type&gt;.asset per box type if missing, seeded with
        /// the current tuning. Existing assets are never overwritten, so
        /// designer edits survive re-running setup.
        /// </summary>
        static GameConfig EnsureConfigAssets()
        {
            EnsureFolder("Assets/_Project");
            EnsureFolder(ConfigFolder);

            GameConfig config =
                AssetDatabase.LoadAssetAtPath<GameConfig>(GameConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<GameConfig>();
                AssetDatabase.CreateAsset(config, GameConfigPath);
            }
            else if (config.columns == 8
                     && Mathf.Approximately(config.columnWidth, 1.2f)
                     && Mathf.Approximately(config.blockHeight, 1.2f))
            {
                // Depth-pass migration: an asset still holding the OLD
                // settled geometry (8 x 1.2) exactly was never tuned by
                // hand, so move it to the new settled geometry
                // (11 x 0.95); any other values are designer tuning
                // and stay untouched.
                config.columns = 11;
                config.columnWidth = 0.95f;
                config.blockHeight = 0.95f;
                EditorUtility.SetDirty(config);
                Debug.Log("[BlockFall] GameConfig playfield migrated " +
                          "8x1.2 -> 11x0.95 (depth pass).");
            }

            foreach (BoxType type in System.Enum.GetValues(typeof(BoxType)))
            {
                string path = ConfigFolder + "/BoxData_" + type + ".asset";
                if (AssetDatabase.LoadAssetAtPath<BoxData>(path) != null) continue;
                BoxData data = ScriptableObject.CreateInstance<BoxData>();
                data.CopyFrom(BoxTypes.Get(type));
                AssetDatabase.CreateAsset(data, path);
            }

            AssetDatabase.SaveAssets();
            return config;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            AssetDatabase.CreateFolder(path.Substring(0, slash),
                                       path.Substring(slash + 1));
        }

        /// <summary>
        /// Crisp edges, no smear: post-processing stays ON only for the
        /// ColorAdjustments grade in the global Volume; the camera's
        /// FXAA/SMAA/TAA is forced off (all three soften the flat shapes
        /// and TAA ghosts moving boxes) and MSAA is allowed instead —
        /// MSAA resolves geometry edges without blurring the picture.
        /// Also pins the active URP asset to render scale >= 1 (never
        /// upscale a smaller buffer) and 4x MSAA, so a hand-lowered
        /// asset value cannot quietly soften the game. Idempotent.
        /// </summary>
        static void SharpenCamera(Camera cam)
        {
            cam.allowMSAA = true;
            UniversalAdditionalCameraData data =
                cam.GetUniversalAdditionalCameraData();
            if (data != null)
            {
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.None;
            }

            UniversalRenderPipelineAsset urp =
                GraphicsSettings.currentRenderPipeline
                    as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                bool dirty = false;
                if (urp.renderScale < 1f) { urp.renderScale = 1f; dirty = true; }
                if (urp.msaaSampleCount < 4) { urp.msaaSampleCount = 4; dirty = true; }
                if (dirty)
                {
                    EditorUtility.SetDirty(urp);
                    AssetDatabase.SaveAssets();
                }
            }
        }

        /// <summary>
        /// Global Volume with a ColorAdjustments-only profile (asset
        /// under _Project/Config). No Bloom/Vignette: over flat unlit
        /// primitives they only read as blur and edge darkening. An
        /// existing profile from before the sharpening pass is migrated
        /// in place on every Apply — blur-family overrides are disabled
        /// and the grade is re-pinned — so re-running setup on an old
        /// checkout actually removes the softness instead of leaving
        /// the stale asset in charge. The BF_ object is recreated each
        /// Apply run like the other BF_ objects; the profile persists.
        /// </summary>
        static void EnsureGlobalVolume()
        {
            EnsureFolder("Assets/_Project");
            EnsureFolder(ConfigFolder);

            VolumeProfile profile =
                AssetDatabase.LoadAssetAtPath<VolumeProfile>(PostProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, PostProfilePath);
            }

            // Strip anything that blurs, darkens edges or adds noise.
            DisableOverride<Bloom>(profile);
            DisableOverride<Vignette>(profile);
            DisableOverride<DepthOfField>(profile);
            DisableOverride<MotionBlur>(profile);
            DisableOverride<ChromaticAberration>(profile);
            DisableOverride<FilmGrain>(profile);
            DisableOverride<LensDistortion>(profile);

            ColorAdjustments grade;
            if (!profile.TryGet(out grade))
                grade = profile.Add<ColorAdjustments>(true);
            grade.active = true;
            grade.postExposure.overrideState = true;
            grade.postExposure.value = 0f;
            grade.contrast.overrideState = true;
            grade.contrast.value = 18f;
            grade.saturation.overrideState = true;
            grade.saturation.value = 10f;

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            GameObject go = new GameObject("BF_GlobalVolume");
            Volume volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 0f;
            volume.weight = 1f;
            volume.sharedProfile = profile;
        }

        static void DisableOverride<T>(VolumeProfile profile)
            where T : VolumeComponent
        {
            T component;
            if (profile.TryGet(out component)) component.active = false;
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
                    // Collider/trigger only: the hand-built visual cube
                    // (default material) sat on the pad as a pale slab.
                    // The low trapezoid pad is drawn by
                    // WarehouseBackground.BuildZonePad instead.
                    foreach (Renderer r in
                             child.GetComponentsInChildren<Renderer>(true))
                    {
                        r.enabled = false;
                        EditorUtility.SetDirty(r);
                    }
                }
            }
        }

        // ---------- helpers ----------

        static T Ensure<T>(GameObject go) where T : Component
        {
            T c = go.GetComponent<T>();
            return c != null ? c : go.AddComponent<T>();
        }

        /// <summary>Scene-root BF_ system object (cleaned on re-apply).</summary>
        static void AddSystem<T>(string name) where T : Component
        {
            GameObject go = new GameObject(name);
            go.AddComponent<T>();
        }

        static void HideByName(string name)
        {
            GameObject go = GameObject.Find(name);
            if (go != null) go.SetActive(false);
        }

        /// <summary>
        /// Delete floor-guide objects persisted into the scene by an
        /// older build (runtime copies under BF_Background are already
        /// removed by CleanBFObjects, and BuildFloor/BuildZonePad no
        /// longer create any of these): the converging lane lines and
        /// centre dashes, the yellow walkway guides, the segmented
        /// front edge plates, and the zone-pad corner posts / side
        /// edge beams that read as dashed vertical lines at the zone
        /// edges. Exact names only — nothing else is touched.
        /// </summary>
        static void DeleteStaleFloorGuides()
        {
            string[] stale =
            {
                "LaneLine", "LaneDash", "WalkwayLine", "FloorEdgePlate",
                "FloorEdgeRivet", "FloorSideEdge",
                "RustyPadPost", "RustyPadPostLight",
                "RustyPadEdgeL", "RustyPadEdgeR",
                "BoltsPadPost", "BoltsPadPostLight",
                "BoltsPadEdgeL", "BoltsPadEdgeR",
            };
            foreach (GameObject go in Object.FindObjectsByType<GameObject>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (go == null) continue;
                foreach (string name in stale)
                {
                    if (go.name != name) continue;
                    Object.DestroyImmediate(go);
                    break;
                }
            }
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
}
