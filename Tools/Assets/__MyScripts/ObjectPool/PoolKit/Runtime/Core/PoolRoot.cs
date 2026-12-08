using System.Collections.Generic;
using UnityEngine;

namespace PoolKit
{
    /// <summary>
    /// 池对象容器与统一心跳。场景中只应存在一个（DontDestroyOnLoad）。
    /// 被打包进 DontDestroyOnLoad 的池对象不会随场景卸载而销毁，
    /// 这也是「场景切换后仍在使用的对象」不会凭空失效的原因。
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class PoolRoot : MonoBehaviour
    {
        /// <summary>闲置淘汰的检查间隔（秒）。低频即可，不必每帧跑。</summary>
        public const float TickInterval = 0.5f;

        private static PoolRoot s_Instance;

        private readonly Dictionary<PoolKey, Transform> _containers = new Dictionary<PoolKey, Transform>();
        private float _nextTick;

        public static PoolRoot Instance => s_Instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            Ensure();
        }

        public static PoolRoot Ensure()
        {
            if (s_Instance != null) return s_Instance;

            var go = new GameObject("[PoolKit]");
            if (Application.isPlaying) DontDestroyOnLoad(go);

            s_Instance = go.AddComponent<PoolRoot>();
            return s_Instance;
        }

        public static Transform ContainerFor(PoolKey key)
        {
            PoolRoot root = Ensure();
            if (root == null) return null;

            if (root._containers.TryGetValue(key, out Transform existing) && existing != null)
                return existing;

            var go = new GameObject("[Pool] " + key);
            go.transform.SetParent(root.transform, false);

            Transform container = go.transform;
            root._containers[key] = container;
            return container;
        }

        private void Awake()
        {
            if (s_Instance != null && s_Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            s_Instance = this;
            if (Application.isPlaying) DontDestroyOnLoad(gameObject);
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            if (now < _nextTick) return;

            _nextTick = now + TickInterval;
            PoolRegistry.Tick(now);
        }

        private void OnDestroy()
        {
            if (s_Instance == this) s_Instance = null;
        }
    }
}
