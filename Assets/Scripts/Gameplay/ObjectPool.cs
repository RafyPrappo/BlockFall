using System;
using System.Collections.Generic;
using UnityEngine;

namespace BlockFall.Gameplay
{
    /// <summary>
    /// Minimal generic component pool: reuse instead of Instantiate /
    /// Destroy churn for short-lived objects.
    ///
    /// Currently wired for floating-text popups (BlockFallEffects).
    /// Box pooling is deliberately NOT wired yet: Block destroys itself
    /// from three places, carries per-type visual children and animator
    /// state, and is registered in the grid — safe reuse needs a
    /// ResetForReuse pass on Block + BoxFallAnimator and a release
    /// callback replacing those Destroy calls. That is the documented
    /// next step; pooling boxes blind would leak grid/visual state.
    ///
    /// Pooled objects survive in the inactive stack across scene loads
    /// only if their GameObject does; destroyed entries are detected
    /// (Unity fake-null) and replaced on Get.
    /// </summary>
    public class ObjectPool<T> where T : Component
    {
        readonly Func<T> create;
        readonly Action<T> onGet;
        readonly Action<T> onRelease;
        readonly Stack<T> inactive = new Stack<T>();

        public ObjectPool(Func<T> create, Action<T> onGet = null,
                          Action<T> onRelease = null)
        {
            this.create = create;
            this.onGet = onGet;
            this.onRelease = onRelease;
        }

        public int CountInactive { get { return inactive.Count; } }

        public T Get()
        {
            T item = null;
            while (inactive.Count > 0 && item == null)
                item = inactive.Pop(); // skip entries destroyed by scene unload
            if (item == null) item = create();
            item.gameObject.SetActive(true);
            if (onGet != null) onGet(item);
            return item;
        }

        public void Release(T item)
        {
            if (item == null) return;
            if (onRelease != null) onRelease(item);
            item.gameObject.SetActive(false);
            inactive.Push(item);
        }

        public void Prewarm(int count)
        {
            for (int i = 0; i < count; i++)
            {
                T item = create();
                item.gameObject.SetActive(false);
                inactive.Push(item);
            }
        }
    }
}
