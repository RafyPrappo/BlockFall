using System.Collections.Generic;
using BlockFall.Gameplay;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BlockFall.Enemies
{
    public enum EnemyKind { Sweeper, MagnetCrane, Forklift, FastDropper, Sniper }

    /// <summary>
    /// Schedules the Optimizer's machines against stage/time, with
    /// concurrency caps and difficulty scaling. No scene wiring: a
    /// bootstrap (below) creates BF_EnemyDirector in any scene that
    /// looks like gameplay (GridManager + Player + BlockSpawner) and
    /// never in the menu. Each enemy carries its own telegraphs; the
    /// director only decides who shows up and when, and enforces a
    /// minimum gap so spawns never stack unfairly.
    ///
    /// Static flags for other systems (sector/boss streams):
    ///   SuppressSpawns     — sector system can pause all enemy spawns.
    ///   BossModeActive     — set by BossEncounter; pauses normal enemy
    ///                        spawns (the boss also disables BlockSpawner
    ///                        itself, since it has no pause API).
    ///   DifficultyMultiplier — scales the GameManager difficulty ramp.
    /// SpawnXNow() forces a spawn (respecting caps unless told not to);
    /// ClearAllEnemies() dismisses everything on the field.
    /// </summary>
    public class EnemyDirector : MonoBehaviour
    {
        public static EnemyDirector Instance { get; private set; }

        // ---- static flags other streams may set ----
        public static bool SuppressSpawns;
        public static bool BossModeActive;
        public static float DifficultyMultiplier = 1f;

        [Header("Pacing")]
        [Tooltip("No enemies before this many seconds into a run.")]
        public float graceSeconds = 20f;
        [Tooltip("Minimum seconds between any two enemy spawns.")]
        public float minSpawnGap = 5f;

        class Slot
        {
            public EnemyKind kind;
            public float timer;          // countdown to next spawn attempt
            public float baseInterval;   // seconds between spawns at diff 0
            public int minStage;
            public float minElapsed;
        }

        class Active
        {
            public EnemyKind kind;
            public IEnemyMachine machine;
            public MonoBehaviour behaviour;
        }

        readonly List<Slot> slots = new List<Slot>();
        readonly List<Active> active = new List<Active>();
        float lastSpawnElapsed = -100f;
        bool autoBossFired;

        public int ActiveCount { get { Prune(); return active.Count; } }

        /// <summary>Concurrency cap grows slowly with stage: 2 early,
        /// up to 4 deep into a run. Per-kind cap is always 1.</summary>
        public int ConcurrencyCap
        {
            get { return 2 + Mathf.Min(2, EnemyContext.Stage / 4); }
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            slots.Add(new Slot { kind = EnemyKind.Sweeper, timer = 6f,
                                 baseInterval = 52f, minStage = 2, minElapsed = 25f });
            slots.Add(new Slot { kind = EnemyKind.FastDropper, timer = 18f,
                                 baseInterval = 58f, minStage = 3, minElapsed = 45f });
            slots.Add(new Slot { kind = EnemyKind.MagnetCrane, timer = 30f,
                                 baseInterval = 68f, minStage = 3, minElapsed = 55f });
            slots.Add(new Slot { kind = EnemyKind.Sniper, timer = 42f,
                                 baseInterval = 72f, minStage = 4, minElapsed = 70f });
            slots.Add(new Slot { kind = EnemyKind.Forklift, timer = 55f,
                                 baseInterval = 82f, minStage = 4, minElapsed = 80f });
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public static EnemyDirector Ensure()
        {
            if (Instance != null) return Instance;
            EnemyDirector found = FindFirstObjectByType<EnemyDirector>();
            if (found != null) return found;
            GameObject go = new GameObject("BF_EnemyDirector");
            return go.AddComponent<EnemyDirector>();
        }

        void Update()
        {
            Prune();
            if (!EnemyContext.GameRunning) return;
            if (SuppressSpawns || BossModeActive) return;

            CheckAutoBoss();

            float elapsed = EnemyContext.Elapsed;
            if (elapsed < graceSeconds) return;
            int stage = EnemyContext.Stage;
            float difficulty = EnemyContext.Difficulty01;

            for (int i = 0; i < slots.Count; i++)
            {
                Slot slot = slots[i];
                if (stage < slot.minStage || elapsed < slot.minElapsed)
                    continue;
                slot.timer -= Time.deltaTime;
                if (slot.timer > 0f) continue;

                if (!CanSpawn(slot.kind))
                {
                    slot.timer = 3f;   // retry soon, caps/gap may clear
                    continue;
                }
                // The crane is pointless if the player never carries:
                // wait for a carried box instead of wasting the spawn.
                if (slot.kind == EnemyKind.MagnetCrane && !PlayerCarrying())
                {
                    slot.timer = 5f;
                    continue;
                }
                if (Spawn(slot.kind))
                {
                    float scale = 1f + difficulty * 0.55f;
                    slot.timer = slot.baseInterval
                        * Random.Range(0.82f, 1.22f) / scale;
                }
                else slot.timer = 4f;
            }
        }

        void CheckAutoBoss()
        {
            if (autoBossFired) return;
            int threshold = BossEncounter.AutoTriggerStage;
            if (threshold <= 0) return;              // default: off
            if (EnemyContext.Stage < threshold) return;
            if (BossEncounter.IsActive) return;
            autoBossFired = true;
            BossEncounter.StartBoss();
        }

        bool PlayerCarrying()
        {
            PlayerInteractor interactor = EnemyContext.Interactor;
            return interactor != null && interactor.IsCarrying;
        }

        bool CanSpawn(EnemyKind kind)
        {
            Prune();
            if (active.Count >= ConcurrencyCap) return false;
            if (EnemyContext.Elapsed - lastSpawnElapsed < minSpawnGap)
                return false;
            for (int i = 0; i < active.Count; i++)
                if (active[i].kind == kind) return false;
            return true;
        }

        void Prune()
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                if (active[i].behaviour == null || active[i].machine.IsFinished)
                    active.RemoveAt(i);
            }
        }

        // ---------- spawning ----------

        bool Spawn(EnemyKind kind)
        {
            float difficulty = EnemyContext.Difficulty01;
            int side = Random.value < 0.5f ? -1 : 1;
            GameObject go = new GameObject("BF_Enemy_" + kind);
            IEnemyMachine machine = null;

            switch (kind)
            {
                case EnemyKind.Sweeper:
                {
                    SweeperBot bot = go.AddComponent<SweeperBot>();
                    bot.Configure(difficulty);
                    // Enter opposite the player so it crosses their view.
                    side = EnemyContext.PlayerPos.x >= 0f ? -1 : 1;
                    bot.Begin(side);
                    machine = bot;
                    break;
                }
                case EnemyKind.MagnetCrane:
                {
                    MagnetCrane crane = go.AddComponent<MagnetCrane>();
                    crane.Configure(difficulty);
                    crane.Begin(side);
                    machine = crane;
                    break;
                }
                case EnemyKind.Forklift:
                {
                    RogueForklift lift = go.AddComponent<RogueForklift>();
                    lift.Configure(difficulty);
                    lift.Begin(side);
                    machine = lift;
                    break;
                }
                case EnemyKind.FastDropper:
                {
                    FastDropperDrone drone = go.AddComponent<FastDropperDrone>();
                    drone.Configure(difficulty);
                    drone.Begin(side);
                    machine = drone;
                    break;
                }
                case EnemyKind.Sniper:
                {
                    SniperDrone drone = go.AddComponent<SniperDrone>();
                    drone.Configure(difficulty);
                    drone.Begin(side);
                    machine = drone;
                    break;
                }
            }

            if (machine == null) { Destroy(go); return false; }
            active.Add(new Active
            {
                kind = kind,
                machine = machine,
                behaviour = (MonoBehaviour)machine,
            });
            lastSpawnElapsed = EnemyContext.Elapsed;
            return true;
        }

        // ---------- public API for other systems ----------

        /// <summary>Force a spawn now. Respects caps/gap unless
        /// ignoreCaps is set (scripted sector events).</summary>
        public bool SpawnNow(EnemyKind kind, bool ignoreCaps = false)
        {
            if (!ignoreCaps && !CanSpawn(kind)) return false;
            return Spawn(kind);
        }

        public bool SpawnSweeperNow(bool ignoreCaps = false)
        { return SpawnNow(EnemyKind.Sweeper, ignoreCaps); }

        public bool SpawnMagnetCraneNow(bool ignoreCaps = false)
        { return SpawnNow(EnemyKind.MagnetCrane, ignoreCaps); }

        public bool SpawnForkliftNow(bool ignoreCaps = false)
        { return SpawnNow(EnemyKind.Forklift, ignoreCaps); }

        public bool SpawnFastDropperNow(bool ignoreCaps = false)
        { return SpawnNow(EnemyKind.FastDropper, ignoreCaps); }

        public bool SpawnSniperNow(bool ignoreCaps = false)
        { return SpawnNow(EnemyKind.Sniper, ignoreCaps); }

        /// <summary>Dismiss everything on the field (boss intro, sector
        /// transition, game over cleanup).</summary>
        public void ClearAllEnemies(bool instant)
        {
            Prune();
            for (int i = 0; i < active.Count; i++)
                if (active[i].behaviour != null)
                    active[i].machine.Dismiss(instant);
            if (instant) active.Clear();
        }
    }

    /// <summary>
    /// Scene bootstrap: creates the director (and only the director) in
    /// gameplay scenes so no editor setup or scene edit is required.
    /// A scene counts as gameplay when it has a GridManager, a Player
    /// and a BlockSpawner; the menu has none of those and is also
    /// excluded by name. Runs on every scene load (restart/menu trips
    /// included) and is idempotent via Ensure().
    /// </summary>
    static class EnemyBootstrap
    {
        static bool registered;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            if (registered) return;
            registered = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!IsGameplayScene(scene)) return;
            EnemyDirector.Ensure();
        }

        public static bool IsGameplayScene(Scene scene)
        {
            if (scene.name == "MainMenu") return false;
            if (Object.FindFirstObjectByType<GridManager>() == null) return false;
            if (Object.FindFirstObjectByType<BlockSpawner>() == null) return false;
            return GameObject.FindGameObjectWithTag("Player") != null;
        }
    }
}
