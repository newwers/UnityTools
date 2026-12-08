using UnityEngine;

namespace PoolKit
{
    /// <summary>
    /// 一种可池化对象的配置资产。策划在 Inspector 里调参数，不用改代码。
    /// prefab 上必须挂一个实现 IPoolable 的组件（推荐继承 PooledBehaviour）。
    /// </summary>
    [CreateAssetMenu(menuName = "PoolKit/Pool Definition", fileName = "PoolDefinition")]
    public sealed class PoolDefinition : ScriptableObject
    {
        [Header("标识")]
        [Tooltip("全局唯一。同一个 key 只能对应一种对象")]
        public string poolKey = "NewPool";

        [Tooltip("对象的 prefab，需挂 PooledBehaviour 或实现 IPoolable")]
        public GameObject prefab;

        [Header("容量")]
        [Tooltip("建池时的预生成数量，建议约为峰值并发 × 0.7")]
        public int prewarm = 0;

        [Tooltip("软水位：空闲数超过它开始淘汰")]
        public int softCap = 32;

        [Tooltip("硬上限：池内对象总数绝对不超过它")]
        public int maxSize = 128;

        [Tooltip("单次扩容批大小，1 = 逐个创建")]
        public int growthStep = 1;

        [Tooltip("空闲超过该秒数即可销毁，0 = 不按时间淘汰")]
        public float idleTtlSeconds = 0f;

        public OverflowPolicy overflow = OverflowPolicy.Grow;

        [Header("其他")]
        [Tooltip("所属作用域，配合 PoolScope 做场景级清理；留空 = 全局池")]
        public string scope = string.Empty;

        [Tooltip("归还时是否复位 transform")]
        public bool resetTransformOnReturn = true;

        public PoolOptions ToOptions()
        {
            return new PoolOptions
            {
                prewarm = prewarm,
                softCap = softCap,
                maxSize = maxSize,
                growthStep = growthStep,
                idleTtlSeconds = idleTtlSeconds,
                overflow = overflow,
                scope = scope,
                resetTransformOnReturn = resetTransformOnReturn
            };
        }
    }
}
