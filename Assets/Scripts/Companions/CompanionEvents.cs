using System;
using System.Collections.Generic;
using BlockFall.Boxes;

namespace BlockFall.Companions
{
    /// <summary>Which delivery zone / companion a thing belongs to.</summary>
    public enum CompanionSide
    {
        Left,   // Rusty, x = -6.6, useful boxes -> Score
        Right,  // Bolts, x = +6.6, hazard boxes -> Gears
    }

    /// <summary>
    /// Static event hub so gameplay systems never hard-reference each other.
    /// PlayerInteractor raises OnDelivered; companions subscribe and react.
    /// BlockSpawner raises OnBoxSpawnWarning / OnBoxReleased when a
    /// delivery drone departs gripping the next box / drops it over
    /// its column (the fleet itself is called directly by the
    /// spawner; sector telegraphs subscribe here). Companions raise
    /// hurt/offline/
    /// rebooted for HUD/audio to consume later.
    ///
    /// The hub also carries the online registry: companions report their
    /// state here so PlayerInteractor can halve rewards while a companion
    /// is offline without finding the companion objects. A side with no
    /// registered companion counts as ONLINE, so the game plays exactly as
    /// before if setup was never run.
    /// </summary>
    public static class CompanionEvents
    {
        /// <summary>A box was delivered: side, box data, correct zone?,
        /// was that companion online at the time?</summary>
        public static event Action<CompanionSide, BoxTypeData, bool, bool> OnDelivered;

        /// <summary>A companion took damage: side, amount, health 0..1 after.</summary>
        public static event Action<CompanionSide, int, float> OnCompanionHurt;

        /// <summary>A companion's health hit zero; it is offline until reboot.</summary>
        public static event Action<CompanionSide> OnCompanionOffline;

        /// <summary>An offline companion finished its cooldown and woke up.</summary>
        public static event Action<CompanionSide> OnCompanionRebooted;

        /// <summary>The spawner picked the next box: column, world X, type,
        /// seconds until release. A delivery drone flies in from far
        /// off-screen gripping the box bound for that column.</summary>
        public static event Action<int, float, BoxType, float> OnBoxSpawnWarning;

        /// <summary>The spawner released the box: column, world X, type.
        /// The drone opened its grip over the column and flies away.</summary>
        public static event Action<int, float, BoxType> OnBoxReleased;

        // ---- raisers (call these, never invoke the events directly) ----

        public static void RaiseDelivered(CompanionSide side, BoxTypeData data,
                                          bool correctZone, bool companionOnline)
        {
            if (OnDelivered != null) OnDelivered(side, data, correctZone, companionOnline);
        }

        public static void RaiseCompanionHurt(CompanionSide side, int amount, float health01)
        {
            if (OnCompanionHurt != null) OnCompanionHurt(side, amount, health01);
        }

        public static void RaiseCompanionOffline(CompanionSide side)
        {
            if (OnCompanionOffline != null) OnCompanionOffline(side);
        }

        public static void RaiseCompanionRebooted(CompanionSide side)
        {
            if (OnCompanionRebooted != null) OnCompanionRebooted(side);
        }

        public static void RaiseBoxSpawnWarning(int column, float worldX,
                                                BoxType type, float leadSeconds)
        {
            if (OnBoxSpawnWarning != null) OnBoxSpawnWarning(column, worldX, type, leadSeconds);
        }

        public static void RaiseBoxReleased(int column, float worldX, BoxType type)
        {
            if (OnBoxReleased != null) OnBoxReleased(column, worldX, type);
        }

        // ---- online registry ----

        static readonly Dictionary<CompanionSide, bool> OnlineBySide =
            new Dictionary<CompanionSide, bool>();

        /// <summary>Companions call this on spawn / offline / reboot / destroy.</summary>
        public static void SetCompanionOnline(CompanionSide side, bool online)
        {
            OnlineBySide[side] = online;
        }

        /// <summary>True unless a registered companion reported itself offline.
        /// Unregistered (setup never run) defaults to online = old behaviour.</summary>
        public static bool IsCompanionOnline(CompanionSide side)
        {
            bool online;
            return !OnlineBySide.TryGetValue(side, out online) || online;
        }
    }
}
