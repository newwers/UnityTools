using System;
using System.Reflection;
using UnityEngine;

namespace PoolKit
{
    /// <summary>
    /// 一组 PoolDefinition 的集合。启动时调用 RegisterAll() 一次性注册，
    /// 组件类型由 prefab 上的 IPoolable 自动推断，不需要为每个类型写注册代码。
    /// </summary>
    [CreateAssetMenu(menuName = "PoolKit/Pool Catalog", fileName = "PoolCatalog")]
    public sealed class PoolCatalog : ScriptableObject
    {
        [SerializeField] private PoolDefinition[] definitions = new PoolDefinition[0];

        public void RegisterAll()
        {
            for (int i = 0; i < definitions.Length; i++) Register(definitions[i]);
        }

        public static void Register(PoolDefinition definition)
        {
            if (definition == null) return;

            if (definition.prefab == null)
            {
                Debug.LogError("[PoolKit] PoolDefinition 未指定 prefab：" + definition.name);
                return;
            }

            MonoBehaviour poolable = FindPoolable(definition.prefab);
            if (poolable == null)
            {
                Debug.LogError("[PoolKit] prefab 上找不到 IPoolable 组件：" + definition.prefab.name);
                return;
            }

            Type type = poolable.GetType();
            s_RegisterByType
                .MakeGenericMethod(type)
                .Invoke(null, new object[] { definition });
        }

        private static MonoBehaviour FindPoolable(GameObject prefab)
        {
            MonoBehaviour[] behaviours = prefab.GetComponents<MonoBehaviour>();
            for (int i = 0; i < behaviours.Length; i++)
            {
                if (behaviours[i] is IPoolable) return behaviours[i];
            }

            return null;
        }

        private static readonly MethodInfo s_RegisterByType =
            typeof(PoolCatalog).GetMethod(nameof(RegisterGeneric), BindingFlags.NonPublic | BindingFlags.Static);

        private static void RegisterGeneric<T>(PoolDefinition definition) where T : Component
        {
            Pool.Register<T>(definition);
        }
    }
}
