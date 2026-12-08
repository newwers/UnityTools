using System;
using UnityEngine;

namespace PoolKit
{
    /// <summary>
    /// 把「创建 / 销毁 / 激活 / 判活」这四个与引擎绑定的动作从池内核里隔离出来。
    /// GameObject 池与纯 C# 对象池共用同一个 ObjectPool&lt;T&gt;，差异全部落在这一层。
    /// </summary>
    public interface IObjectFactory<T> where T : class
    {
        T Create();
        void Destroy(T item);

        /// <summary>取出时调用（GameObject：SetActive(true)）。</summary>
        void Activate(T item);

        /// <summary>归还时调用（GameObject：SetActive(false) + 复位 transform）。</summary>
        void Deactivate(T item);

        /// <summary>
        /// 对象是否仍然有效。必须由工厂实现，因为 Unity 的「假 null」
        /// （对象已 Destroy 但引用非空）只有 UnityEngine.Object 的 == 重载才能识别。
        /// </summary>
        bool IsAlive(T item);
    }

    /// <summary>纯 C# 对象（List、协议包、临时计算节点等）的工厂。</summary>
    public sealed class PureObjectFactory<T> : IObjectFactory<T> where T : class
    {
        private readonly Func<T> _create;
        private readonly Action<T> _destroy;
        private readonly Action<T> _reset;

        /// <param name="create">创建实例，通常传 () =&gt; new T()</param>
        /// <param name="destroy">销毁实例，可空</param>
        /// <param name="reset">取出时清空上一次的状态，可空</param>
        public PureObjectFactory(Func<T> create, Action<T> destroy = null, Action<T> reset = null)
        {
            _create = create ?? throw new ArgumentNullException(nameof(create));
            _destroy = destroy;
            _reset = reset;
        }

        public T Create() => _create();
        public void Destroy(T item) => _destroy?.Invoke(item);

        public void Activate(T item)
        {
            if (item != null) _reset?.Invoke(item);
        }

        public void Deactivate(T item) { }

        public bool IsAlive(T item) => item != null;
    }

    /// <summary>Component / prefab 的工厂，所有 UnityEngine 相关处理都收敛在这里。</summary>
    public sealed class GameObjectPoolFactory<T> : IObjectFactory<T> where T : Component
    {
        private readonly T _prefab;
        private readonly Transform _container;
        private readonly bool _resetTransform;

        public GameObjectPoolFactory(T prefab, Transform container, bool resetTransformOnReturn = true)
        {
            _prefab = prefab;
            _container = container;
            _resetTransform = resetTransformOnReturn;
        }

        public T Create()
        {
            if ((UnityEngine.Object)_prefab == null)
            {
                Debug.LogError("[PoolKit] prefab 已被销毁，无法创建对象：" + typeof(T).Name);
                return null;
            }

            T instance = UnityEngine.Object.Instantiate(_prefab, _container, false);
            if (instance == null)
            {
                Debug.LogError("[PoolKit] Instantiate 失败：" + _prefab.name);
                return null;
            }

            instance.name = _prefab.name;
            instance.gameObject.SetActive(false);
            return instance;
        }

        public void Destroy(T item)
        {
            if (!IsAlive(item)) return;
            UnityEngine.Object.Destroy(item.gameObject);
        }

        public void Activate(T item)
        {
            if (!IsAlive(item)) return;
            item.gameObject.SetActive(true);
        }

        public void Deactivate(T item)
        {
            if (!IsAlive(item)) return;

            item.gameObject.SetActive(false);

            if (!_resetTransform) return;

            Transform t = item.transform;
            t.SetParent(_container, false);
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one;
        }

        // 关键：(UnityEngine.Object) 强转后才能用上 Unity 的 == 重载，识别已被销毁的假 null。
        public bool IsAlive(T item)
        {
            return (object)item != null && (UnityEngine.Object)item != null;
        }
    }
}
