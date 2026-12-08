using UnityEngine;

namespace PoolKit.Demo
{
    /// <summary>被池化的纯 C# 数据（不是 MonoBehaviour，说明同一内核也能管托管对象）。</summary>
    public sealed class DamagePopupData
    {
        public Vector3 position;
        public int amount;
        public float life;
    }

    /// <summary>
    /// 最小可用示例：按下空格取一个对象，出 using 作用域自动归还。
    /// </summary>
    public sealed class PoolQuickStart : MonoBehaviour
    {
        private static readonly PoolKey PopupKey = PoolKey.Of("Demo.DamagePopup");

        private void Awake()
        {
            if (Pool.IsRegistered(PopupKey)) return;

            Pool.RegisterPooled<DamagePopupData>(PopupKey, new PoolOptions
            {
                prewarm = 16,
                softCap = 32,
                maxSize = 128,
                idleTtlSeconds = 10f,
                overflow = OverflowPolicy.Grow
            });
        }

        private void Update()
        {
            if (!Input.GetKeyDown(KeyCode.Space)) return;

            using (PoolLease<DamagePopupData> lease = Pool.Rent<DamagePopupData>(PopupKey))
            {
                if (!lease.IsValid) return;

                lease.Value.amount = Random.Range(1, 999);
                lease.Value.position = transform.position;
                lease.Value.life = 1f;
            }
        }

        private void OnGUI()
        {
            GUILayout.Label(Pool.GetStats<DamagePopupData>(PopupKey).ToString());
        }
    }
}
