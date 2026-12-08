# PoolKit — Unity 通用对象池

按「一个内核、多种对象」设计：`ObjectPool<T>` 只管栈 + 活跃集 + 计数，所有引擎差异（Instantiate / Destroy / SetActive / 假 null 判定）收敛在 `IObjectFactory<T>`。所以同一个池既能管 prefab 实例，也能管 `List<T>`、协议包这类纯 C# 对象。

适用 Unity 2020.3 及以上（C# 8）。无第三方依赖。

## 目录

```
Assets/PoolKit/
├── Runtime/
│   ├── Core/
│   │   ├── PoolKey.cs            池标识（struct，零 GC 查找）
│   │   ├── PoolOptions.cs        容量参数 + OverflowPolicy + PoolStats
│   │   ├── IPoolable.cs          四个生命周期回调 + PooledBehaviour 基类
│   │   ├── IPool.cs              IPoolBase（非泛型视图）/ IPool<T>
│   │   ├── IObjectFactory.cs     创建/销毁/激活/判活 + 两种实现
│   │   ├── ObjectPool.cs         池内核
│   │   ├── PoolRegistry.cs       注册表、归属反查、作用域、统一 Tick
│   │   ├── Pool.cs               对外门面
│   │   ├── PoolLease.cs          using 作用域自动归还
│   │   ├── PoolRoot.cs           容器根节点 + 心跳（自动创建，DontDestroyOnLoad）
│   │   ├── PoolScope.cs          场景级作用域
│   │   └── ReferenceComparer.cs  引用相等比较
│   ├── Config/
│   │   ├── PoolDefinition.cs     单类型配置资产
│   │   └── PoolCatalog.cs        配置集合，按 prefab 上的 IPoolable 自动推断类型
│   └── Demo/PoolQuickStart.cs    最小示例
├── Editor/PoolDiagnosticsWindow.cs   诊断面板（Tools/PoolKit/池诊断面板）
├── Runtime/PoolKit.Runtime.asmdef
└── Editor/PoolKit.Editor.asmdef
```

`TypeCheck~/` 在工程根目录，是本地编译校验用的 Unity API 垫片，Unity 会忽略带 `~` 的目录，不属于交付内容。

## 三种注册方式

**1. prefab（推荐，需挂 `PooledBehaviour`）**

```csharp
Pool.Register<Bullet>("Game.Bullet", bulletPrefab, new PoolOptions
{
    prewarm = 64, softCap = 128, maxSize = 512, idleTtlSeconds = 30f
});
```

**2. ScriptableObject 配置（策划可调）**

`Create > PoolKit > Pool Definition` 配好 prefab 与容量，再放进 `PoolCatalog`，启动时 `catalog.RegisterAll()`。组件类型由 prefab 上的 `IPoolable` 自动推断，不用为每个类型写注册代码。

**3. 纯 C# 对象**

```csharp
Pool.RegisterPooled<List<Vector3>>("Temp.Path", new PoolOptions { maxSize = 8 });
// 或自定义工厂
Pool.Register("Proto.Packet", () => new Packet(), p => p.Dispose());
```

## 取用与归还

```csharp
// 短生命周期：租约，异常也不会漏还
using (PoolLease<Bullet> lease = Pool.Rent<Bullet>("Game.Bullet"))
{
    if (!lease.IsValid) return;
    lease.Value.Launch(origin, direction);
}

// 生命周期由外部事件决定：手动归还
Bullet b = Pool.Get<Bullet>("Game.Bullet");
b.OnHit += () => Pool.Return(b);
```

`Pool.Return` 会按对象反查所属池，传基类引用也没问题。返回 `false` 表示重复归还 / 非本池对象 / 对象已销毁。

## 生命周期顺序

```
Instantiate → Awake → OnEnable → OnDisable(工厂置为失活) → OnPoolCreate
取出 → SetActive(true) → OnSpawn
归还 → OnDespawn → SetActive(false) → 入栈
销毁 → OnPoolDestroy → Destroy
```

要点：
- `OnPoolCreate` 整个生命周期只触发一次，**不要**在里面做「每次取用」的初始化。
- `OnEnable` 早于 `OnSpawn`，且只在实例创建时跑一次 —— 每次取用的逻辑必须写在 `OnSpawn`。
- GameObject 池在 `Instantiate` 后会立刻 `SetActive(false)`，因此每个实例会经历一次 `OnEnable → OnDisable`。有副作用的话请放在 `OnSpawn` / `OnDespawn`。

## 参数标定

| 参数 | 含义 | 建议 |
|---|---|---|
| `prewarm` | 建池预生成数量 | 峰值并发 × 0.7，把创建开销摊到加载期 |
| `softCap` | 软水位，空闲超过即淘汰 | ≈ 峰值并发 |
| `maxSize` | 硬上限（空闲 + 活跃） | ≈ 峰值 × 1.5 |
| `growthStep` | 单次扩容批大小 | 1 = 逐个建；4~16 适合高爆发场景 |
| `idleTtlSeconds` | 空闲多久可销毁 | 10~30s；0 = 只按软水位裁 |

峰值怎么测：先跑一轮压力场景，看诊断面板里的「峰值」列。

## 闲置回收

`PoolRoot` 每 0.5s 调一次 `PoolRegistry.Tick`，每个池从**最旧的一端**（空闲列表头部）开始淘汰，单次全局销毁预算 64 个，避免一次性 `Destroy` 造成尖峰。淘汰顺序：空闲超时 → 超出软水位。

过场/加载界面是回收的最佳窗口：`Pool.TrimAll()`（按各池 softCap 裁剪）或 `Pool.TrimAll(0)`（清空空闲）。

## 边界行为

| 场景 | 实际行为 |
|---|---|
| 重复归还 | 活跃集判定失败 → 返回 false 并告警，**不会二次入栈** |
| 归还不属于本池的对象 | 拒绝并告警；若该对象归属别的池，日志会指出正确目标 |
| 对象被外部 `Destroy` | 出栈时用工厂的 `IsAlive` 剔除空壳并补建；归还时只清记账 |
| `OnDespawn` 抛异常 | 对象状态不可信 → 直接销毁，不带坏状态回池 |
| 达到 `maxSize` | `Grow`/`Block` 返回 null 并只告警一次；`RecycleOldest` 抢回一个活跃对象；`Throw` 抛异常 |
| 场景切换 | 池对象挂在 `DontDestroyOnLoad` 的 `PoolRoot` 下，不随场景销毁；场景专属池配 `scope` + 场景内放 `PoolScope`，卸载时整体 Dispose |
| 池被 Dispose 时仍有活跃对象 | 先 `ForceRecycleAll` 触发 `OnDespawn`，再统一销毁 |
| 回调中归还会打乱迭代 | 回收遍历用的是活跃集快照，不受影响 |
| 编辑器关闭 Domain Reload | 注册表在 `SubsystemRegistration` 阶段重置 |
| 多线程 | 主线程专用；编辑器与 Development Build 下访问会告警 |

## API 速查

```csharp
// 注册
IPool<T> Register<T>(PoolKey key, T prefab, PoolOptions options = null)      // T : Component
IPool<T> Register<T>(PoolKey key, Func<T> create, Action<T> destroy = null, PoolOptions options = null)
IPool<T> RegisterPooled<T>(PoolKey key, PoolOptions options = null)          // T : class, new()
IPool<T> Register<T>(PoolDefinition definition)                              // T : Component

// 取用
T  Get<T>(PoolKey key)
bool TryGet<T>(PoolKey key, out T item)
PoolLease<T> Rent<T>(PoolKey key)

// 归还
bool Return<T>(T item)

// 批量
void PrewarmAll(); void TrimAll(int retain = -1); void DisposeScope(string scope); void DisposeAll();
PoolStats GetStats<T>(PoolKey key);
```

`PoolRegistry.Pools` 可直接遍历所有池做自定义统计。

## 与 Unity 内置池的关系

`UnityEngine.Pool`（2021.1+）只提供泛型栈容器，没有场景感知、配置资产、生命周期回调和诊断面板。需要这些能力时用本方案；只想要一个 `Stack<T>` 包装的话，内置的够用。
