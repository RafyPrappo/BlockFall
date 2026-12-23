using System;
using BlockFall.Boxes;
using UnityEngine;

namespace BlockFall.Sectors
{
    /// <summary>
    /// One day's challenge: a date-seeded modifier plus a score goal.
    /// Deterministic from the local date, so every player sees the
    /// same challenge and the menu can preview it without a server.
    ///
    /// The modifier reweights spawns through the two levers available
    /// without touching BlockSpawner: GameManager's hazard share, and
    /// featured-type conversion on release (SectorRuntime swaps a
    /// share of released boxes to FeaturedType, visual included).
    /// </summary>
    public class DailyChallenge
    {
        public string DateKey { get; private set; }      // yyyy-MM-dd
        public string Name { get; private set; }
        public string Description { get; private set; }
        public BoxType FeaturedType { get; private set; }
        public float FeaturedConversion { get; private set; }
        public bool ConvertFromHazardsOnly { get; private set; }
        public float HazardWeightDelta { get; private set; }
        public float SpawnIntervalScale { get; private set; }
        public int ScoreGoal { get; private set; }
        public int GearsReward { get; private set; }

        public static DailyChallenge Today
        {
            get { return ForDate(DateTime.Now); }
        }

        public static DailyChallenge ForDate(DateTime date)
        {
            // Stable seed from the calendar date alone.
            int seed = date.Year * 10000 + date.Month * 100 + date.Day;
            var rng = new System.Random(seed);
            var daily = new DailyChallenge
            {
                DateKey = date.ToString("yyyy-MM-dd"),
                ScoreGoal = 350 + rng.Next(0, 5) * 50, // 350..550
                GearsReward = 25,
                ConvertFromHazardsOnly = true,
            };

            switch (rng.Next(0, 6))
            {
                case 0:
                    daily.Name = "Ice Rain";
                    daily.Description = "Ice boxes everywhere. " +
                        "Bolts is going to be busy.";
                    daily.FeaturedType = BoxType.Ice;
                    daily.FeaturedConversion = 0.50f;
                    daily.HazardWeightDelta = 0.05f;
                    daily.SpawnIntervalScale = 0.95f;
                    break;
                case 1:
                    daily.Name = "Iron Rush";
                    daily.Description = "Heavy Iron keeps coming. " +
                        "Do not try to catch it.";
                    daily.FeaturedType = BoxType.HeavyIron;
                    daily.FeaturedConversion = 0.35f;
                    daily.HazardWeightDelta = 0.05f;
                    daily.SpawnIntervalScale = 1f;
                    break;
                case 2:
                    daily.Name = "Fire Sale";
                    daily.Description = "Everything must go, " +
                        "preferably while on fire. Faster drops.";
                    daily.FeaturedType = BoxType.Fire;
                    daily.FeaturedConversion = 0.45f;
                    daily.HazardWeightDelta = 0.05f;
                    daily.SpawnIntervalScale = 0.85f;
                    break;
                case 3:
                    daily.Name = "Magnet Storm";
                    daily.Description = "Magnetic boxes short out " +
                        "the suit and pull Heavy Iron around.";
                    daily.FeaturedType = BoxType.Magnetic;
                    daily.FeaturedConversion = 0.45f;
                    daily.HazardWeightDelta = 0.08f;
                    daily.SpawnIntervalScale = 0.92f;
                    break;
                case 4:
                    daily.Name = "Radiation Leak";
                    daily.Description = "The stripes mean it today. " +
                        "More hazards across the board.";
                    daily.FeaturedType = BoxType.Radiation;
                    daily.FeaturedConversion = 0.30f;
                    daily.HazardWeightDelta = 0.12f;
                    daily.SpawnIntervalScale = 0.95f;
                    break;
                default:
                    daily.Name = "Useful Surge";
                    daily.Description = "A generous day: plain boxes " +
                        "keep turning up Useful. Feed Rusty.";
                    daily.FeaturedType = BoxType.Useful;
                    daily.FeaturedConversion = 0.45f;
                    daily.ConvertFromHazardsOnly = false;
                    daily.HazardWeightDelta = -0.05f;
                    daily.SpawnIntervalScale = 0.92f;
                    break;
            }
            return daily;
        }

        /// <summary>Best score recorded for this date (0 if unplayed).</summary>
        public int BestScore
        {
            get
            {
                return SaveSystem.Data.dailyBestDate == DateKey
                    ? SaveSystem.Data.dailyBestScore : 0;
            }
        }

        public bool Cleared
        {
            get { return SaveSystem.Data.dailyClearedDate == DateKey; }
        }

        public string SummaryLine
        {
            get
            {
                return "DAILY: " + Name + " - score " + ScoreGoal
                    + (Cleared ? " (cleared)"
                       : BestScore > 0 ? " (best " + BestScore + ")" : "");
            }
        }
    }
}
