using System;
using UnityEngine;

namespace PoolKit
{
    /// <summary>池达到 maxSize 之后的行为。</summary>
    public enum OverflowPolicy
    {
        /// <summary>按 growthStep 分批扩容，直到 maxSize；到顶后退化为 Block。</summary>
        Grow = 0,

        /// <summary>返回 null 并告警，调用方需自行判空。</summary>
        Block = 1,

        /// <summary>强行回收一个最久未使用的活跃对象（慎用：会打断业务逻辑）。</summary>
        RecycleOldest = 2,

        /// <summary>直接抛异常，用于调试期暴露「maxSize 配小了」。</summary>
        Throw = 3
    }

    /// <summary>
    /// 单个池的运行参数。注册时会被 Clone 一份，之后再改外部实例不会影响池。
    /// </summary>
    [Serializable]
    public sealed class PoolOptions
    {
        [Tooltip("建池时预生成数量，建议约为峰值并发 × 0.7")]
        public int prewarm = 0;

        [Tooltip("软水位：空闲数超过它就开始淘汰")]
        public int softCap = 32;

        [Tooltip("硬上限：池内对象总数（空闲 + 活跃）绝对不超过它")]
        public int maxSize = 128;

        [Tooltip("单次扩容的批大小。1 = 逐个创建")]
        public int growthStep = 1;

        [Tooltip("空闲超过该秒数即可销毁；0 = 不按时间淘汰")]
        public float idleTtlSeconds = 0f;

        public OverflowPolicy overflow = OverflowPolicy.Grow;

        [Tooltip("所属作用域，配合 PoolScope 做场景级清理；空 = 全局池")]
        public string scope = string.Empty;

        [Tooltip("归还时是否复位 transform（仅 GameObject 池生效）")]
        public bool resetTransformOnReturn = true;

        public PoolOptions Clone()
        {
            return (PoolOptions)MemberwiseClone();
        }

        internal void Validate()
        {
            if (maxSize < 1) maxSize = 1;
            if (growthStep < 1) growthStep = 1;
            if (prewarm < 0) prewarm = 0;
            if (prewarm > maxSize) prewarm = maxSize;
            if (softCap < 0) softCap = 0;
            if (softCap > maxSize) softCap = maxSize;
            if (idleTtlSeconds < 0f) idleTtlSeconds = 0f;
        }
    }

    /// <summary>某个池在某一时刻的统计快照。</summary>
    public struct PoolStats
    {
        public PoolKey key;
        public int idle;
        public int active;
        public int created;
        public int destroyed;
        public int maxSize;
        public int peakActive;
        public long totalGet;
        public long totalReturn;

        public int Total => idle + active;
        public int Leaked => active;

        public override string ToString()
        {
            return string.Format("{0}  空闲 {1} / 活跃 {2} / 总数 {3} / 上限 {4}  峰值 {5}  累计取用 {6}",
                key, idle, active, Total, maxSize, peakActive, totalGet);
        }
    }
}
