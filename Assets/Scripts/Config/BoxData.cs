using BlockFall.Boxes;
using UnityEngine;

namespace BlockFall.Config
{
    /// <summary>
    /// Per-box-type tuning as a ScriptableObject asset (one per BoxType,
    /// Assets/_Project/Config/BoxData_&lt;Type&gt;.asset, created by
    /// BlockFall > Apply Everything if missing, seeded from the
    /// BoxTypes table).
    ///
    /// MIGRATION STATUS: BoxTypes.Get() in BoxType.cs is still the
    /// runtime source of truth — Block / PlayerInteractor / GameHUD
    /// read the table, not these assets. These assets exist so tuning
    /// can move to the Inspector without a flag day: the next step is
    /// a BoxData lookup (array on GameConfig or a registry asset)
    /// injected where BoxTypes.Get is called today, then deleting the
    /// switch. Until then, editing a BoxData asset alone changes
    /// nothing in game — edit BoxType.cs, or do both.
    /// </summary>
    [CreateAssetMenu(fileName = "BoxData", menuName = "BlockFall/Box Data")]
    public class BoxData : ScriptableObject
    {
        public BoxType type;
        public string displayName;
        public int fallingDamage;
        public HeadbuttResult headbutt;
        public int headbuttSelfDamage;
        public CatchEffect catchEffect;
        public bool isHazard;
        public int scoreValue;
        public int gearValue;

        /// <summary>Seed this asset from the code table (editor setup).</summary>
        public void CopyFrom(BoxTypeData d)
        {
            type = d.type;
            displayName = d.displayName;
            fallingDamage = d.fallingDamage;
            headbutt = d.headbutt;
            headbuttSelfDamage = d.headbuttSelfDamage;
            catchEffect = d.catchEffect;
            isHazard = d.isHazard;
            scoreValue = d.scoreValue;
            gearValue = d.gearValue;
        }

        /// <summary>Runtime struct form, identical shape to BoxTypes.Get().</summary>
        public BoxTypeData ToData()
        {
            return new BoxTypeData
            {
                type = type,
                displayName = displayName,
                fallingDamage = fallingDamage,
                headbutt = headbutt,
                headbuttSelfDamage = headbuttSelfDamage,
                catchEffect = catchEffect,
                isHazard = isHazard,
                scoreValue = scoreValue,
                gearValue = gearValue,
            };
        }
    }
}
