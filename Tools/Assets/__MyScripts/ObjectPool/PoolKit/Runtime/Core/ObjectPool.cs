using System;
using System.Collections.Generic;
using UnityEngine;

namespace PoolKit
{
    /// <summary>
    /// 单类型池内核。GameObject 与纯 C# 类共用这套逻辑，引擎差异由 IObjectFactory 承担。
    ///
    /// 数据结构说明：
    /// - _idle 是「归还顺序」的列表，末尾是最近归还的（Get 从末尾取，LIFO，缓存友好）。
    /// - 前端是最久未使用的，Trim / IdleTtl 淘汰一律从前端开始，顺序天然正确。
    /// - _active 是 HashSet（引用比较），负责归还时的归属校验与重复归还检测。
    /// </summary>
    public sealed class ObjectPool<T> : IPool<T> where T : class
    {
        private static readonly bool s_Poolable = typeof(IPoolable).IsAssignableFrom(typeof(T));

        private readonly PoolKey _key;
        private readonly PoolOptions _options;
        private readonly IObjectFactory<T> _factory;

        private readonly List<T> _idle = new List<T>(16);
        private readonly List<float> _idleSince = new List<float>(16);
        private readonly HashSet<T> _active = new HashSet<T>(ReferenceComparer<T>.Instance);
        private readonly List<T> _scratch = new List<T>(16);

        private bool _initialized;
        private bool _disposed;
        private bool _overflowWarned;

        private int _created;
        private int _destroyed;
        private int _peakActive;
        private long _totalGet;
        private long _totalReturn;

        internal ObjectPool(PoolKey key, IObjectFactory<T> factory, PoolOptions options)
        {
            _key = key;
            _factory = factory ?? throw new ArgumentNullException(nameof(factory));
            _options = (options ?? new PoolOptions()).Clone();
            _options.Validate();
        }

        public PoolKey Key => _key;
        public string Scope => _options.scope;
        public PoolOptions Options => _options;
        public bool IsDisposed => _disposed;

        // ------------------------------------------------------------------ 获取

        public T Get()
        {
            ThrowIfDisposed();
            EnsureInitialized();

            // 最多重试几次：RecycleOldest 回收后会重新走一遍出栈。
            for (int attempt = 0; attempt < 4; attempt++)
            {
                T idle = TryPopIdle();
                if (idle != null) return Spawn(idle);

                int live = _idle.Count + _active.Count;
                if (live < _options.maxSize) return CreateAndSpawn();

                switch (_options.overflow)
                {
                    case OverflowPolicy.Throw:
                        throw new InvalidOperationException(
                            "[PoolKit] 池 " + _key + " 已达 maxSize(" + _options.maxSize + ")，OverflowPolicy = Throw");

                    case OverflowPolicy.RecycleOldest:
                        if (TryRecycleOldest()) continue;
                        break;
                }

                WarnOverflowOnce();
                return null;
            }

            return null;
        }

        public bool TryGet(out T item)
        {
            item = Get();
            return item != null;
        }

        private T TryPopIdle()
        {
            while (_idle.Count > 0)
            {
                int last = _idle.Count - 1;
                T candidate = _idle[last];
                _idle.RemoveAt(last);
                _idleSince.RemoveAt(last);

                // 对象可能被外部 Destroy 了（假 null），这里必须剔除并补建。
                if (_factory.IsAlive(candidate)) return candidate;

                _destroyed++;
            }

            return null;
        }

        private T CreateAndSpawn()
        {
            int live = _idle.Count + _active.Count;
            int room = _options.maxSize - live;
            int batch = room <= 0 ? 1 : Mathf.Clamp(_options.growthStep, 1, room);

            T first = null;
            for (int i = 0; i < batch; i++)
            {
                T item = CreateOne();
                if (item == null) break;

                if (first == null)
                {
                    first = item;
                }
                else
                {
                    // 批量扩容的额外对象直接进空闲栈，不做 Activate/OnSpawn。
                    _factory.Deactivate(item);
                    PushIdle(item);
                }
            }

            if (first == null) return null;

            _overflowWarned = false;
            return Spawn(first);
        }

        private T CreateOne()
        {
            T item = _factory.Create();
            if (item == null)
            {
                Debug.LogError("[PoolKit] 工厂返回 null：" + _key);
                return null;
            }

            _created++;

            if (s_Poolable)
            {
                try { ((IPoolable)(object)item).OnPoolCreate(); }
                catch (Exception e) { Debug.LogException(e); }
            }

            return item;
        }

        private T Spawn(T item)
        {
            _factory.Activate(item);

            if (s_Poolable)
            {
                try { ((IPoolable)(object)item).OnSpawn(); }
                catch (Exception e) { Debug.LogException(e); }
            }

            _active.Add(item);
            PoolRegistry.RegisterOwner(item, this);

            _totalGet++;
            if (_active.Count > _peakActive) _peakActive = _active.Count;

            return item;
        }

        private bool TryRecycleOldest()
        {
            if (_active.Count == 0) return false;

            _scratch.Clear();
            _scratch.AddRange(_active);

            for (int i = 0; i < _scratch.Count; i++)
            {
                if (TryReturn(_scratch[i])) return true;
            }

            return false;
        }

        private void WarnOverflowOnce()
        {
            if (_overflowWarned) return;
            _overflowWarned = true;

            Debug.LogWarning("[PoolKit] 池 " + _key + " 已达 maxSize(" + _options.maxSize +
                             ")，Get 返回 null。请调大 maxSize，或改用 RecycleOldest / 分批释放压力。");
        }

        // ------------------------------------------------------------------ 归还

        public bool TryReturn(T item)
        {
            if (item == null) return false;

            if (_disposed)
            {
                SafeDestroy(item);
                return false;
            }

            // 1. 对象已被外部销毁：只清理记账，不入栈。
            if (!_factory.IsAlive(item))
            {
                if (_active.Remove(item))
                {
                    PoolRegistry.UnregisterOwner(item);
                    _destroyed++;
                }
                return false;
            }

            // 2. 归属校验。活跃集里没有 = 重复归还或非本池对象，一律拒绝。
            if (!_active.Remove(item))
            {
                ReportInvalidReturn(item);
                return false;
            }

            PoolRegistry.UnregisterOwner(item);
            _totalReturn++;

            // 3. 回调抛异常时对象状态不可信，直接销毁而不是带着坏状态回池。
            if (s_Poolable)
            {
                try
                {
                    ((IPoolable)(object)item).OnDespawn();
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    SafeDestroy(item);
                    return false;
                }
            }

            _factory.Deactivate(item);
            PushIdle(item);

            if (_idle.Count > _options.softCap) TrimExcess(_options.softCap);

            return true;
        }

        public bool TryReturnObject(object item)
        {
            return item is T typed && TryReturn(typed);
        }

        private void ReportInvalidReturn(T item)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (PoolRegistry.TryGetOwner(item, out IPoolBase owner) && !ReferenceEquals(owner, this))
            {
                Debug.LogError("[PoolKit] 对象归还到了错误的池：目标 " + _key + "，实际归属 " + owner.Key);
            }
            else
            {
                Debug.LogError("[PoolKit] 重复归还或非本池对象：" + _key + "（已忽略，未入栈）");
            }
#endif
        }

        private void PushIdle(T item)
        {
            _idle.Add(item);
            _idleSince.Add(Time.unscaledTime);
        }

        private void SafeDestroy(T item)
        {
            if (s_Poolable)
            {
                try { ((IPoolable)(object)item).OnPoolDestroy(); }
                catch (Exception e) { Debug.LogException(e); }
            }

            _factory.Destroy(item);
            _destroyed++;
        }

        // ------------------------------------------------------------------ 容量

        private void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            int count = Mathf.Clamp(_options.prewarm, 0, _options.maxSize);
            for (int i = 0; i < count; i++)
            {
                T item = CreateOne();
                if (item == null) break;

                _factory.Deactivate(item);
                PushIdle(item);
            }
        }

        public void Prewarm(int count)
        {
            ThrowIfDisposed();
            EnsureInitialized();

            int room = _options.maxSize - (_idle.Count + _active.Count);
            if (room <= 0) return;

            count = Mathf.Clamp(count, 0, room);
            for (int i = 0; i < count; i++)
            {
                T item = CreateOne();
                if (item == null) break;

                _factory.Deactivate(item);
                PushIdle(item);
            }
        }

        public void TrimExcess(int retain)
        {
            if (retain < 0) retain = 0;

            int removeCount = _idle.Count - retain;
            if (removeCount <= 0) return;

            for (int i = 0; i < removeCount; i++) SafeDestroy(_idle[i]);

            _idle.RemoveRange(0, removeCount);
            _idleSince.RemoveRange(0, removeCount);
        }

        public void Clear()
        {
            TrimExcess(0);
        }

        public void ForceRecycleAll()
        {
            if (_active.Count == 0) return;

            _scratch.Clear();
            _scratch.AddRange(_active);

            for (int i = 0; i < _scratch.Count; i++) TryReturn(_scratch[i]);

            _scratch.Clear();
        }

        /// <inheritdoc />
        public void Tick(float now, int destroyBudget)
        {
            if (_disposed || _idle.Count == 0 || destroyBudget <= 0) return;

            int target = _idle.Count;

            // 1) 按空闲时长淘汰：列表前端最旧，顺序扫描到第一个未过期即可停。
            if (_options.idleTtlSeconds > 0f)
            {
                int expired = 0;
                while (expired < _idle.Count && now - _idleSince[expired] >= _options.idleTtlSeconds) expired++;
                if (expired > 0) target = Mathf.Min(target, _idle.Count - expired);
            }

            // 2) 按软水位淘汰
            if (_idle.Count > _options.softCap) target = Mathf.Min(target, _options.softCap);

            int removeCount = _idle.Count - target;
            if (removeCount <= 0) return;

            // 3) 分帧预算，避免一次性 Destroy 造成尖峰
            if (removeCount > destroyBudget) removeCount = destroyBudget;

            for (int i = 0; i < removeCount; i++) SafeDestroy(_idle[i]);

            _idle.RemoveRange(0, removeCount);
            _idleSince.RemoveRange(0, removeCount);
        }

        public PoolStats GetStats()
        {
            return new PoolStats
            {
                key = _key,
                idle = _idle.Count,
                active = _active.Count,
                created = _created,
                destroyed = _destroyed,
                maxSize = _options.maxSize,
                peakActive = _peakActive,
                totalGet = _totalGet,
                totalReturn = _totalReturn
            };
        }

        // ------------------------------------------------------------------ 销毁

        public void Dispose()
        {
            if (_disposed) return;

            // 先回收活跃对象（此时 _disposed 仍为 false，TryReturn 才能正常入栈），再统一销毁。
            ForceRecycleAll();

            _disposed = true;

            TrimExcess(0);
            _idle.Clear();
            _idleSince.Clear();
            _active.Clear();

            PoolRegistry.Remove(_key, this);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException("[PoolKit] 池已销毁：" + _key);
        }
    }
}
