using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace PoolKit
{
    /// <summary>
    /// 全局池注册表：key → 池的路由、活跃对象的归属反查、作用域清理、统一 Tick。
    /// 所有成员都是静态的，在 SubsystemRegistration 阶段重置，兼容「关闭 Domain Reload」的编辑器。
    /// </summary>
    public static class PoolRegistry
    {
        /// <summary>单次 Tick 允许销毁的对象总数上限，避免场景切换时一次性 Destroy 造成尖峰。</summary>
        public const int DestroyBudgetPerTick = 64;

        private static readonly Dictionary<PoolKey, IPoolBase> s_Pools =
            new Dictionary<PoolKey, IPoolBase>(32);

        private static readonly Dictionary<object, IPoolBase> s_Owners =
            new Dictionary<object, IPoolBase>(ReferenceComparer<object>.Instance);

        private static readonly Dictionary<string, HashSet<PoolKey>> s_Scopes =
            new Dictionary<string, HashSet<PoolKey>>(StringComparer.Ordinal);

        private static int s_MainThreadId = -1;

        public static int PoolCount => s_Pools.Count;

        public static IEnumerable<IPoolBase> Pools => s_Pools.Values;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_Pools.Clear();
            s_Owners.Clear();
            s_Scopes.Clear();
            s_MainThreadId = Thread.CurrentThread.ManagedThreadId;
        }

        // ------------------------------------------------------------------ 注册

        internal static void Add(PoolKey key, IPoolBase pool)
        {
            if (s_Pools.ContainsKey(key))
            {
                throw new InvalidOperationException(
                    "[PoolKit] 池 key 重复注册：" + key + "。常见原因是两个 prefab 用了同一个 key。");
            }

            s_Pools.Add(key, pool);

            string scope = pool.Scope;
            if (string.IsNullOrEmpty(scope)) return;

            if (!s_Scopes.TryGetValue(scope, out HashSet<PoolKey> keys))
            {
                keys = new HashSet<PoolKey>();
                s_Scopes.Add(scope, keys);
            }

            keys.Add(key);
        }

        internal static void Remove(PoolKey key, IPoolBase pool)
        {
            if (s_Pools.TryGetValue(key, out IPoolBase current) && ReferenceEquals(current, pool))
                s_Pools.Remove(key);

            string scope = pool.Scope;
            if (string.IsNullOrEmpty(scope)) return;

            if (s_Scopes.TryGetValue(scope, out HashSet<PoolKey> keys))
            {
                keys.Remove(key);
                if (keys.Count == 0) s_Scopes.Remove(scope);
            }
        }

        public static bool TryGetPool(PoolKey key, out IPoolBase pool) => s_Pools.TryGetValue(key, out pool);

        public static bool TryGetPool<T>(PoolKey key, out IPool<T> pool) where T : class
        {
            pool = null;
            if (!s_Pools.TryGetValue(key, out IPoolBase raw)) return false;
            pool = raw as IPool<T>;
            return pool != null;
        }

        // ------------------------------------------------------------------ 归属反查

        public static void RegisterOwner(object item, IPoolBase pool)
        {
            if (item == null || pool == null) return;
            s_Owners[item] = pool;
        }

        public static void UnregisterOwner(object item)
        {
            if (item == null) return;
            s_Owners.Remove(item);
        }

        public static bool TryGetOwner(object item, out IPoolBase pool)
        {
            pool = null;
            return item != null && s_Owners.TryGetValue(item, out pool);
        }

        // ------------------------------------------------------------------ 批量操作

        /// <summary>按当前时间驱动所有池的闲置淘汰。由 PoolRoot 定期调用。</summary>
        public static void Tick(float now)
        {
            if (s_Pools.Count == 0) return;

            // 预算按池均分，避免少数大池吃光配额、导致其余池永远轮不到回收。
            int perPool = Mathf.Max(1, DestroyBudgetPerTick / s_Pools.Count);

            foreach (KeyValuePair<PoolKey, IPoolBase> pair in s_Pools)
                pair.Value.Tick(now, perPool);
        }

        public static void PrewarmAll()
        {
            foreach (KeyValuePair<PoolKey, IPoolBase> pair in s_Pools)
                pair.Value.Prewarm(pair.Value.Options.prewarm);
        }

        /// <summary>retain &lt; 0 表示按各池自己的 softCap 裁剪。</summary>
        public static void TrimAll(int retain)
        {
            foreach (KeyValuePair<PoolKey, IPoolBase> pair in s_Pools)
            {
                IPoolBase pool = pair.Value;
                pool.TrimExcess(retain < 0 ? pool.Options.softCap : retain);
            }
        }

        /// <summary>销毁某个作用域下的所有池（先强制回收活跃对象）。</summary>
        public static void DisposeScope(string scope)
        {
            if (string.IsNullOrEmpty(scope)) return;
            if (!s_Scopes.TryGetValue(scope, out HashSet<PoolKey> keys)) return;

            var snapshot = new List<PoolKey>(keys);
            for (int i = 0; i < snapshot.Count; i++)
            {
                if (s_Pools.TryGetValue(snapshot[i], out IPoolBase pool)) pool.Dispose();
            }

            s_Scopes.Remove(scope);
        }

        public static void DisposeAll()
        {
            var snapshot = new List<IPoolBase>(s_Pools.Values);
            for (int i = 0; i < snapshot.Count; i++) snapshot[i].Dispose();

            s_Pools.Clear();
            s_Owners.Clear();
            s_Scopes.Clear();
        }

        // ------------------------------------------------------------------ 线程

        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        public static void AssertMainThread()
        {
            if (s_MainThreadId < 0) return;
            if (Thread.CurrentThread.ManagedThreadId == s_MainThreadId) return;

            Debug.LogError("[PoolKit] 池不是线程安全的，请在主线程调用 Get/Return。当前线程：" +
                           Thread.CurrentThread.ManagedThreadId);
        }
    }
}
