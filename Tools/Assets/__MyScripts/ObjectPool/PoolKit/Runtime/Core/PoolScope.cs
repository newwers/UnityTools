using UnityEngine;

namespace PoolKit
{
    /// <summary>
    /// 场景级池作用域。把某个场景专属的池注册时带上相同的 scope，
    /// 该物体随场景卸载销毁时，这些池会被整体 Dispose（先强制回收活跃对象）。
    ///
    /// 用法：在场景里放一个空物体挂上本组件，PoolOptions.scope = 同一个字符串。
    /// 全局池不要设 scope，否则会被误清理。
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("PoolKit/Pool Scope")]
    public sealed class PoolScope : MonoBehaviour
    {
        [SerializeField] private string scopeId = "Scene";
        [SerializeField] private bool disposeOnDestroy = true;

        public string ScopeId => scopeId;

        /// <summary>运行时创建一个绑定当前场景的作用域。</summary>
        public static PoolScope Create(string id, bool disposeOnDestroy = true)
        {
            var go = new GameObject("[PoolScope] " + id);
            PoolScope scope = go.AddComponent<PoolScope>();
            scope.scopeId = id;
            scope.disposeOnDestroy = disposeOnDestroy;
            return scope;
        }

        private void OnDestroy()
        {
            if (!disposeOnDestroy) return;
            PoolRegistry.DisposeScope(scopeId);
        }
    }
}
