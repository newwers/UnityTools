using System;

namespace PoolKit
{
    /// <summary>
    /// 作用域租约：出 using 作用域自动归还，异常路径也不会漏还。
    /// 因为归还本身是幂等的（依赖池内活跃集判定），所以重复 Dispose 是安全的。
    /// </summary>
    public readonly struct PoolLease<T> : IDisposable where T : class
    {
        private readonly IPool<T> _pool;

        public T Value { get; }

        public bool IsValid => _pool != null && Value != null;

        internal PoolLease(IPool<T> pool, T value)
        {
            _pool = pool;
            Value = value;
        }

        public void Dispose()
        {
            if (_pool == null || Value == null) return;
            _pool.TryReturn(Value);
        }

        public static PoolLease<T> Empty => default(PoolLease<T>);
    }
}
