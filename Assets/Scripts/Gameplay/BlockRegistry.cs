using System.Collections.Generic;
namespace BlockFall.Gameplay
{
    /// <summary>Live registry of active blocks. Replaces per-frame
    /// FindObjectsByType<Block>() scans (allocating, O(scene)).</summary>
    public static class BlockRegistry
    {
        static readonly List<Block> active = new List<Block>(64);
        public static IReadOnlyList<Block> ActiveBlocks => active;
        public static int Count => active.Count;
        public static void Register(Block b){ if(b!=null && !active.Contains(b)) active.Add(b); }
        public static void Unregister(Block b){ if(b!=null) active.Remove(b); }
        public static int CountFalling(){ int n=0; for(int i=0;i<active.Count;i++){ var b=active[i]; if(b!=null && !b.isLanded && !b.IsHeld) n++; } return n; }
        public static Block[] Snapshot(){ return active.ToArray(); }
    }
}
