using System;

namespace PoolKit
{
    /// <summary>
    /// 池的唯一标识。用 struct + 预计算哈希，保证 Get 路径零 GC。
    /// 允许从 string 隐式转换，所以可以直接写 Pool.Get&lt;Bullet&gt;("Bullet")。
    /// </summary>
    public readonly struct PoolKey : IEquatable<PoolKey>
    {
        private readonly string _id;
        private readonly int _hash;

        public PoolKey(string id)
        {
            if (string.IsNullOrEmpty(id))
                throw new ArgumentException("PoolKey 不能为空字符串", nameof(id));

            _id = id;
            _hash = StringComparer.Ordinal.GetHashCode(id);
        }

        public string Id => _id;
        public bool IsValid => !string.IsNullOrEmpty(_id);

        public static PoolKey Of(string id) => new PoolKey(id);

        public static implicit operator PoolKey(string id) => new PoolKey(id);

        public bool Equals(PoolKey other)
        {
            return _hash == other._hash && string.Equals(_id, other._id, StringComparison.Ordinal);
        }

        public override bool Equals(object obj) => obj is PoolKey other && Equals(other);

        public override int GetHashCode() => _hash;

        public override string ToString() => _id ?? "<invalid>";

        public static bool operator ==(PoolKey a, PoolKey b) => a.Equals(b);
        public static bool operator !=(PoolKey a, PoolKey b) => !a.Equals(b);
    }
}
