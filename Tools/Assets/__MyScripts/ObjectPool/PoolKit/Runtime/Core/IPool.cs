namespace PoolKit
{
    /// <summary>非泛型池视图，供注册表统一驱动（Tick / Trim / Dispose）与诊断面板遍历。</summary>
    public interface IPoolBase
    {
        PoolKey Key { get; }
        string Scope { get; }

        /// <summary>注意：返回的是池内部实例，只读使用，不要修改。</summary>
        PoolOptions Options { get; }

        bool IsDisposed { get; }

        PoolStats GetStats();

        /// <summary>预先创建 count 个对象放入空闲栈。</summary>
        void Prewarm(int count);

        /// <summary>保留 retain 个空闲对象，其余销毁。</summary>
        void TrimExcess(int retain);

        /// <summary>只清空空闲对象，池仍可继续使用。</summary>
        void Clear();

        /// <summary>强制回收所有活跃对象（场景切换 / 池销毁前）。</summary>
        void ForceRecycleAll();

        /// <summary>以 object 形式归还，用于「只知道基类引用」的场合（如 PooledBehaviour.Despawn）。</summary>
        bool TryReturnObject(object item);

        /// <summary>由 PoolRoot 统一驱动；从最旧的一端按预算销毁空闲对象。</summary>
        void Tick(float now, int destroyBudget);

        void Dispose();
    }

    /// <summary>单个类型的池。</summary>
    public interface IPool<T> : IPoolBase where T : class
    {
        /// <summary>取一个对象。达到上限且策略为 Block/Grow 时可能返回 null。</summary>
        T Get();

        /// <summary>Get 的不抛异常版本：取到返回 true。</summary>
        bool TryGet(out T item);

        /// <summary>归还对象。返回 false 表示「重复归还 / 非本池对象 / 对象已失效」。</summary>
        bool TryReturn(T item);
    }
}
