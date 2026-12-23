using System;
namespace BlockFall.Gameplay
{
    /// <summary>Decoupled event bus: gameplay raises, UI/audio listen.
    /// Replaces UI polling gameplay components every frame.</summary>
    public static class GameEvents
    {
        public static event Action<int> ScoreChanged;
        public static event Action<int> GearsChanged;
        public static event Action<int> StageChanged;
        public static event Action GameOver;
        public static event Action<bool> PausedChanged;
        public static event Action<Block> BlockSpawned;
        public static event Action<Block> BlockLanded;
        public static event Action<Block> BlockRemoved;
        public static void RaiseScore(int v){ ScoreChanged?.Invoke(v); }
        public static void RaiseGears(int v){ GearsChanged?.Invoke(v); }
        public static void RaiseStage(int v){ StageChanged?.Invoke(v); }
        public static void RaiseGameOver(){ GameOver?.Invoke(); }
        public static void RaisePaused(bool v){ PausedChanged?.Invoke(v); }
        public static void RaiseBlockSpawned(Block b){ BlockSpawned?.Invoke(b); }
        public static void RaiseBlockLanded(Block b){ BlockLanded?.Invoke(b); }
        public static void RaiseBlockRemoved(Block b){ BlockRemoved?.Invoke(b); }
    }
}
