using System;
using UnityEngine;

namespace PoolKit
{
    /// <summary>
    /// 唯一对外入口。业务代码只需要碰这个类：
    /// Pool.Register / Pool.Get / Pool.Rent / Pool.Return / Pool.TrimAll。
    /// </summary>
    public static class Pool
    {
        // ------------------------------------------------------------------ 注册

        /// <summary>注册 GameObject 池（prefab 需挂 PooledBehaviour 或实现 IPoolable）。</summary>
        public static IPool<T> Register<T>(PoolKey key, T prefab, PoolOptions options = null) where T : Component
        {
            if ((UnityEngine.Object)prefab == null)
                throw new ArgumentNullException(nameof(prefab), "[PoolKit] prefab 不能为空：" + key);

            PoolRoot.Ensure();
            Transform container = PoolRoot.ContainerFor(key);
            bool resetTransform = options == null || options.resetTransformOnReturn;

            var factory = new GameObjectPoolFactory<T>(prefab, container, resetTransform);
            return CreateInternal(key, factory, options);
        }

        /// <summary>注册纯 C# 对象池。</summary>
        public static IPool<T> Register<T>(PoolKey key, Func<T> create,
                                           Action<T> destroy = null, PoolOptions options = null) where T : class
        {
            if (create == null) throw new ArgumentNullException(nameof(create));
            var factory = new PureObjectFactory<T>(create, destroy);
            return CreateInternal(key, factory, options);
        }

        /// <summary>注册纯 C# 对象池的快捷方式（要求无参构造）。</summary>
        public static IPool<T> RegisterPooled<T>(PoolKey key, PoolOptions options = null)
            where T : class, new()
        {
            var factory = new PureObjectFactory<T>(() => new T());
            return CreateInternal(key, factory, options);
        }

        /// <summary>按 ScriptableObject 配置注册（GameObject 类型）。</summary>
        public static IPool<T> Register<T>(PoolDefinition definition) where T : Component
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            if (definition.prefab == null)
                throw new InvalidOperationException("[PoolKit] PoolDefinition 未指定 prefab：" + definition.name);

            T prefab = definition.prefab.GetComponent<T>();
            if (prefab == null)
            {
                throw new InvalidOperationException("[PoolKit] prefab 上没有 " + typeof(T).Name +
                                                    " 组件：" + definition.prefab.name);
            }

            return Register(PoolKey.Of(definition.poolKey), prefab, definition.ToOptions());
        }

        private static IPool<T> CreateInternal<T>(PoolKey key, IObjectFactory<T> factory,
                                                  PoolOptions options) where T : class
        {
            if (!key.IsValid) throw new ArgumentException("[PoolKit] PoolKey 无效", nameof(key));

            if (PoolRegistry.TryGetPool(key, out IPoolBase existing))
            {
                throw new InvalidOperationException(
                    "[PoolKit] 池 key 已存在：" + key + "（现有类型 " + existing.GetType().Name +
                    "）。同一个 key 只能对应一种对象。");
            }

            var pool = new ObjectPool<T>(key, factory, options);
            PoolRegistry.Add(key, pool);
            return pool;
        }

        // ------------------------------------------------------------------ 取用

        public static IPool<T> GetPool<T>(PoolKey key) where T : class
        {
            PoolRegistry.AssertMainThread();

            if (!PoolRegistry.TryGetPool(key, out IPoolBase raw))
            {
                throw new InvalidOperationException(
                    "[PoolKit] 池未注册：" + key + "。请先调用 Pool.Register 或 PoolCatalog.RegisterAll。");
            }

            if (raw is IPool<T> typed) return typed;

            throw new InvalidOperationException(
                "[PoolKit] 池 " + key + " 的实际类型是 " + raw.GetType().Name +
                "，与请求的 " + typeof(T).Name + " 不匹配。");
        }

        public static T Get<T>(PoolKey key) where T : class
        {
            return GetPool<T>(key).Get();
        }

        public static bool TryGet<T>(PoolKey key, out T item) where T : class
        {
            item = null;
            if (!PoolRegistry.TryGetPool(key, out IPoolBase raw)) return false;
            if (!(raw is IPool<T> typed)) return false;

            item = typed.Get();
            return item != null;
        }

        /// <summary>取用并返回租约，配合 using 使用。</summary>
        public static PoolLease<T> Rent<T>(PoolKey key) where T : class
        {
            IPool<T> pool = GetPool<T>(key);
            T item = pool.Get();
            return item == null ? PoolLease<T>.Empty : new PoolLease<T>(pool, item);
        }

        // ------------------------------------------------------------------ 归还

        /// <summary>
        /// 按对象反查所属池并归还。参数是基类引用也没问题（内部走 object 通道）。
        /// 返回 false 表示：重复归还 / 非本池对象 / 对象已被销毁。
        /// </summary>
        public static bool Return<T>(T item) where T : class
        {
            if (item == null) return false;

            PoolRegistry.AssertMainThread();

            if (!PoolRegistry.TryGetOwner(item, out IPoolBase owner))
            {
                Debug.LogError("[PoolKit] 归还的对象不属于任何池（可能已归还、或从未由池创建）：" +
                               item.GetType().Name);
                return false;
            }

            return owner.TryReturnObject(item);
        }

        // ------------------------------------------------------------------ 批量

        public static void PrewarmAll() => PoolRegistry.PrewarmAll();

        /// <summary>retain &lt; 0 表示按各池 softCap 裁剪；0 表示清空所有空闲对象。</summary>
        public static void TrimAll(int retain = -1) => PoolRegistry.TrimAll(retain);

        public static void DisposeScope(string scope) => PoolRegistry.DisposeScope(scope);

        public static void DisposeAll() => PoolRegistry.DisposeAll();

        public static PoolStats GetStats<T>(PoolKey key) where T : class
        {
            return GetPool<T>(key).GetStats();
        }

        public static bool IsRegistered(PoolKey key) => PoolRegistry.TryGetPool(key, out _);
    }
}
