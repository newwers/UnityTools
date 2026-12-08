using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace PoolKit
{
    /// <summary>
    /// 引用相等比较器。池内一律用引用比较，
    /// 避免业务类型重写 Equals/GetHashCode 后把两个「值相等」的对象当成同一个。
    /// </summary>
    internal sealed class ReferenceComparer<T> : IEqualityComparer<T> where T : class
    {
        public static readonly ReferenceComparer<T> Instance = new ReferenceComparer<T>();

        public bool Equals(T x, T y) => ReferenceEquals(x, y);

        public int GetHashCode(T obj) => obj == null ? 0 : RuntimeHelpers.GetHashCode(obj);
    }
}
