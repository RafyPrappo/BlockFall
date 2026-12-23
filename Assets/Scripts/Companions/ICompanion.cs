using UnityEngine;
using BlockFall.Boxes;

namespace BlockFall.Companions
{
    /// <summary>
    /// One delivery companion (Rusty left / Bolts right). Gameplay code
    /// normally talks through CompanionEvents instead of holding a direct
    /// reference; this interface is for anything that legitimately needs
    /// the object itself (HUD health pips, debug tools, future upgrades).
    /// </summary>
    public interface ICompanion
    {
        CompanionSide Side { get; }
        string DisplayName { get; }
        int Health { get; }
        int MaxHealth { get; }
        float Health01 { get; }
        bool IsOnline { get; }

        /// <summary>Seconds until reboot; 0 while online.</summary>
        float OfflineTimeRemaining { get; }

        /// <summary>
        /// Accept a delivered box. Returns false if offline (box is still
        /// consumed by the caller, just at reduced reward). Correct-zone
        /// deliveries heal a little and excite the companion; wrong-zone
        /// deliveries get a head shake (and a hazard handed to Rusty
        /// damages him — he is not built for hazards).
        /// </summary>
        bool Deliver(BoxTypeData data, bool correctZone);

        /// <summary>Damage from a launched box or other hazard.
        /// fromPosition is where the hit came from (recoil direction).</summary>
        void TakeDamage(int amount, Vector3 fromPosition);

        /// <summary>Wake up now at half health (also fires automatically
        /// when the offline cooldown ends).</summary>
        void Reboot();
    }
}
