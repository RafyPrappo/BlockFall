using UnityEngine;

namespace BlockFall.Character
{
    /// <summary>
    /// Session + persistent flags for unlockable movement abilities.
    ///
    /// This is the contract for the upgrades/shop stream: to grant the
    /// double jump, set <see cref="DoubleJumpUnlocked"/> = true (it saves
    /// itself to PlayerPrefs under "bf_unlock_doublejump"). To grant it
    /// for one run only without persisting, set
    /// <see cref="DoubleJumpSessionUnlocked"/> instead.
    /// PlayerController reads both: its public doubleJumpUnlocked field
    /// (Inspector, default false) OR either flag here enables the move,
    /// so an upgrade bought mid-run works immediately and a purchased
    /// unlock survives scene reloads and restarts.
    /// </summary>
    public static class MovementUnlocks
    {
        public const string DoubleJumpPrefsKey = "bf_unlock_doublejump";

        static bool doubleJumpLoaded;
        static bool doubleJumpUnlocked;

        /// <summary>Persistent unlock (PlayerPrefs). Setting it saves.</summary>
        public static bool DoubleJumpUnlocked
        {
            get
            {
                if (!doubleJumpLoaded)
                {
                    doubleJumpLoaded = true;
                    doubleJumpUnlocked =
                        PlayerPrefs.GetInt(DoubleJumpPrefsKey, 0) != 0;
                }
                return doubleJumpUnlocked;
            }
            set
            {
                doubleJumpLoaded = true;
                doubleJumpUnlocked = value;
                PlayerPrefs.SetInt(DoubleJumpPrefsKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        /// <summary>Run-only unlock (never written to PlayerPrefs).
        /// Cleared automatically when the app restarts; the upgrades
        /// stream may clear it on run start if it wants per-run grants.</summary>
        public static bool DoubleJumpSessionUnlocked { get; set; }

        /// <summary>True if either the persistent or session flag is set.</summary>
        public static bool HasDoubleJump
        {
            get { return DoubleJumpUnlocked || DoubleJumpSessionUnlocked; }
        }
    }
}
