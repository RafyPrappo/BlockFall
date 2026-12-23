using BlockFall.Sectors;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BlockFall.Upgrades
{
    /// <summary>
    /// Zero-wiring entry point: creates the UpgradeApplier and
    /// RunUpgradeSystem in every scene, so permanent upgrades, run
    /// choices and meta-Gear banking work without editor setup or
    /// GameManager edits. Both are per-scene singletons (Ensure()
    /// de-duplicates if setup ever adds them explicitly), and both
    /// idle harmlessly in scenes with no player/GameManager (menu).
    /// Also runs the one-time legacy wallet migration
    /// (GearsWallet.EnsureMigrated) before any shop can open.
    /// </summary>
    public static class UpgradeBootstrap
    {
        static bool hooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            if (!hooked)
            {
                hooked = true;
                SceneManager.sceneLoaded += OnSceneLoaded;
            }
            EnsureSystems();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            EnsureSystems();
        }

        static void EnsureSystems()
        {
            GearsWallet.EnsureMigrated();
            UpgradeApplier.Ensure();
            RunUpgradeSystem.Ensure();
        }
    }
}
