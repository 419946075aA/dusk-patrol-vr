# 架构说明 · Dusk Patrol VR

这份文档记录**为什么这样写**，方便后续维护与答辩讲解。

---

## 1. 渲染坐标系：虚拟世界 vs 渲染空间

整片地形是天空盒着色器里逐像素光线步进的，而太阳方向、云层、海面都在「真实的」世界坐标里算。为了让 XR 相机永远待在原点（避免大坐标浮点抖动、也让座舱模型位置稳定），工程采用了一套**双坐标系**：

```
虚拟世界坐标 P  ──────────────►  渲染空间位置 P - PlayerPosition
```

- `FlightController.LateUpdate` 每帧执行：
  - `transform.SetPositionAndRotation(Vector3.zero, LookRotation(forward, up))` —— 飞行台座旋转到飞机姿态；
  - `worldRoot.position = -Model.Position` —— 世界根节点反向平移。
- 相机是飞行台的子节点，所以在渲染空间里永远靠近原点。
- `WorldEnvironment.SetPlaneState` 把 `_Plane = Model.Position`、`_CameraWorldPos = 相机世界位置 + Model.Position` 传给天空盒，着色器从**虚拟的**相机位置开始 raymarch。
- 于是：**所有虚拟世界里的物件（敌机、僚机、导弹、爆炸、航点）都必须是 `worldRoot` 的子节点，并用 `localPosition` 赋虚拟坐标**。用 `transform.position` 会多减一次根节点偏移，物件就会漂到 1800 单位以外——这是本次重构修掉的核心缺陷。

`CombatFx` 里所有特效、`MissileSystem` 的尾迹、`MissionController` 的航点环都遵守这条规则。

---

## 2. 世界生成（`WorldData`）

- 2048×2048 高度场，可平铺（周期噪声，双轴投影 `E1/E2` 与 shader 里一致）。
- CPU 端 `Parallel.For` 生成：高度、生物群系（森林密度）、烘焙阴影、云场 512×512。
- 生成后打包成两张纹理：
  - 地形 RGBA：`R/G` = 高度（16bit 打包），`B` = 烘焙山影，`A` = 生物群系；
  - 云层 R：Worley + FBM 组合。
- 高度采样 `SampleHeight` 用双线性插值，供飞行模型、敌机、导弹的地面判定使用。
- 纹理创建必须在主线程（Unity API），所以只有噪声计算放进 `Task.Run`。

---

## 3. 天空盒（`DuskSky.shader`）

逐像素 raymarch：地形高度查询 → 二分细化命中点 → 云层同样步进 → 水面深度分色 + 菲涅尔 + 太阳闪光 → 雾化 → 有序抖动（Bayer 4×4）做出像素风。

特殊效果：
- `_Blast[6]`：导弹命中点的冲击环、焦痕、余烬（最多 6 个同时在世）；
- `planeShadow`：飞机在云层与地面上的投影；
- `_PSpan`：横滚时投影随翼展变化。

---

## 4. 飞行模型（`FlightModel`）

纯 C# 状态机，不含 MonoBehaviour：

- 状态：`position / yaw / pitch / roll / omega / speed / boost / fuel / spin / flip`；
- 输入：`StickX/Y`（死区 + 1.25 次幂曲线）、`Boost`；
- 阻尼：`1 - exp(-rate * dt)`，帧率无关；
- 地形规避：沿速度方向采样 4 个前瞻点，低于安全高度就抬高目标俯仰；
- 高度限制：软天花板 1080m，硬顶 1300m，贴地/贴水强制拉起并减速；
- 特技：横滚（0.9s 一圈）、倒飞（0.7s 平滑翻转）。

**零每帧分配**：前瞻时间写成 `static readonly float[]`，不再每帧 `new`。

---

## 5. 敌机 AI（`EnemyManager`）

八架敌机对象池，`BeginWave(wave)` 按波次激活：

| 类型 | 行为 |
|---|---|
| Chaser | 提前量追击，近距离强制脱离，避免撞机 |
| Sniper | 保持 ~620m，进入距离带后点射 |
| Ace | 更高转向率 + 正弦蛇形机动，优先攻击玩家 |

- 转向用 `Vector3.RotateTowards` 限制角速度（可被玩家绕后）；
- 地形/高度护栏；
- 开火：`Accuracy × 距离系数` 掷骰决定命中，未命中时把弹道端点随机偏移——视觉上「打偏了」，而不是凭空扣血；
- 僚机分离力避免叠在一起。

---

## 6. 武器与锁定（`MissileSystem` / `TargetLockSystem`）

- 导弹对象池 6 发，挂架交替，2 秒自动补弹；
- 锁定：视线 20° 锥角内持续 1.3 秒，`TargetLockSystem` 提供锁定框（15m 深度 HUD，避免 VR 过近聚焦）；
- 锁定后导弹比例导引追踪；未锁定朝准星射线与地形交点直射；
- 近炸 48m + 溅射 95m；
- 命中/爆炸：`CombatFx` 池化火球、烟、碎片、冲击环、点光闪烁。

---

## 7. HUD / 座舱（`CockpitDisplay` / `EnemyIndicatorSystem`）

- 座舱仪表是 World Space Canvas（scale 0.001），固定绑在飞行台上，随座舱一起动；
- 雷达是**真实接触点**：把敌机相对位置投影到机体右/前方向，2200m 量程；
- 敌机标识画在相机前 20m：屏幕内是菱形 + 距离，屏幕外变成边缘箭头；
- 锁定框、准星、提示文字都用 `ZTest Always` 的 HUD 材质，避免被座舱框遮挡。

---

## 8. 音频（`AudioDirector`）

启动时用 `AudioClip.Create` 合成：

- 引擎循环（随速度变调、加力更响）；
- 导弹发射（噪声 + 扫频）、爆炸（近/远两版，按距离切换）、锁定提示音、锁定确认、警告音、命中、UI 点击、胜负音乐。

无外部音频资源，爆炸音用 `spatialBlend = 0.85` 做 3D 衰减。

---

## 9. 性能预算（PICO 4 / XR2，目标 72fps）

| 项 | 做法 |
|---|---|
| GC | 每个 Update 零 `new`（字符串只做成 4Hz 的 HUD 刷新） |
| 网格/材质 | `JetFactory` 与 `AircraftVisuals` 全局缓存，11 架飞机共享 |
| 对象池 | 敌机 8、导弹 6、特效球 56、线 40、UI 接触点 8 |
| 分辨率 | `PerformanceMonitor` 按 FPS 在 0.62–1.0 之间调 `eyeTextureResolutionScale` |
| 着色器 | 天空盒 raymarch 是唯一大开销；移动端用固定 64 步 + 二分细化 |

---

## 10. 踩坑记录

1. **坐标系漂移**：`transform.position` 与 `worldRoot` 偏移叠加，敌机全部漂走——统一改 `localPosition`。
2. **材质泄漏**：原实现每次开火 `new Material`，长时间游玩必然爆内存——改为池化 + 共享材质。
3. **每帧数组分配**：`float[] lookAhead = {...}` 每帧 GC——改静态数组。
4. **左摇杆 X 反向**：`StickX = -stick.x` 导致推右左转——改为正向，并在设置里提供「左右反转」。
5. **UI 文本每帧刷新**：Canvas 重建开销大——限流到 10–20Hz。
6. **编码事故**：用 PowerShell 5.1 的 `Get-Content/Set-Content` 批量改 UTF-8 中文脚本会按 GB2312 解码而损坏文件；脚本改动请只用 UTF-8 安全的方式（或 Unity/VS 直接编辑）。
