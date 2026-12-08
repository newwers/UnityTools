namespace PoolKit
{
    /// <summary>
    /// 对象的池化生命周期回调。由池在正确的时机调用，
    /// 顺序：OnPoolCreate（仅一次）→ OnSpawn → OnDespawn → …… → OnPoolDestroy。
    /// </summary>
    public interface IPoolable
    {
        /// <summary>对象首次被创建时调用一次（此时 Awake/OnEnable 已执行完）。</summary>
        void OnPoolCreate();

        /// <summary>每次取出时调用，且在 SetActive(true) 之后 —— 在这里重置状态是安全的。</summary>
        void OnSpawn();

        /// <summary>每次归还时调用，且在 SetActive(false) 之前 —— 在这里停协程、退订事件。</summary>
        void OnDespawn();

        /// <summary>对象被真正销毁之前调用，用于释放非托管资源。</summary>
        void OnPoolDestroy();
    }

    /// <summary>
    /// 池化管理的行为基类。挂到 prefab 上并实现需要的回调即可。
    /// 不要用 Awake/OnEnable 做「每次取用」的初始化 —— 它们只在首个实例上跑一次，
    /// 且 SetActive(true) 会先触发 OnEnable，早于 OnSpawn。
    /// </summary>
    public abstract class PooledBehaviour : UnityEngine.MonoBehaviour, IPoolable
    {
        public virtual void OnPoolCreate() { }
        public virtual void OnSpawn() { }
        public virtual void OnDespawn() { }
        public virtual void OnPoolDestroy() { }

        /// <summary>把自身归还给所属池。等价于 Pool.Return(this)。</summary>
        protected void Despawn()
        {
            Pool.Return(this);
        }
    }
}
