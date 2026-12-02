# 暮色巡航 VR · Dusk Patrol VR

> 一款 PICO 4 / Neo3 上的 **VR 座舱空战**游戏：整片群岛由 GPU 光线步进实时生成，你坐在双发双垂尾战机的座舱里，带着两架 AI 僚机执行侦察、拦截与返航任务。

参赛方向：**PICO Space Program 2026 · 沉浸内容创作（Unity / OpenXR）**

---

## 1. 项目亮点

| 亮点 | 说明 |
|---|---|
| **全程序化世界** | 2048×2048 无缝高度场 + 512×512 云场由 CPU 多线程生成，地形 / 海面 / 云层 / 机影都由 `DuskSky.shader` 逐像素光线步进，不依赖任何外部贴图资源 |
| **真座舱** | 抬头符号、姿态仪、罗盘、真实接触点雷达、燃油 / 结构 / 挂弹 / 发动机仪表，全部由代码实时绘制在座舱面板上 |
| **3V3 编队空战** | 玩家 + 2 架 AI 僚机 vs 三波敌机（拦截 / 编队突击 / 王牌对决），敌机有追击、狙击、王牌三种战术行为 |
| **僚机指令** | 左摇杆按下在「攻击 / 掩护 / 编队」之间循环，僚机实时改变战术 |
| **头盔显示器** | 视线锁定、屏幕外敌机边缘箭头、方位 / 距离提示、命中与爆炸特效、手柄震动反馈 |
| **任务闭环** | 航点 → 低空侦察 → 三波空战 → 返航 → 结算（S/A/B/C 评分）→ 无尽巡逻；HUD 内置实时任务清单与目标标记 |

---

## 2. 玩法

1. **航点**：跟随三个金色环穿越峡谷空域。
2. **侦察**：在青色信标区降到 220m 以下保持 3.5 秒。
3. **空战**：击落三波敌机。敌机分三种：
   - `BANDIT` 追击型：贴身缠斗，火力一般；
   - `VIPER` 狙击型：保持 600m 距离点射，命中率高；
   - `ACE` 王牌：更快、更耐打、会蛇形机动躲避锁定。
4. **返航**：回到绿色信标结算得分与评分。
5. **无尽模式**：通关后可继续巡逻，波次不断增强，用于长时间稳定性验证。

---

## 3. 操作

| 输入 | 功能 |
|---|---|
| 左摇杆 | 转向 / 俯仰（左右横滚随动；默认开启「左右反转」，设置里可关） |
| 左摇杆按下 | 切换僚机指令：攻击 / 掩护 / 编队 |
| 右摇杆按下 | 切换**座舱 / 追尾**视角（默认追尾；追尾视角不动 Roll，不易晕） |
| 右扳机 | 加力（消耗燃油，松开回充） |
| A 键 | 发射导弹（4 发，2 秒自动补挂） |
| B 键 | 360° 横滚特技 |
| 左 X 键 | 180° 倒飞切换 |
| 左 Y 键 | 重置视角 |
| 左扳机 | 手动切换锁定目标 |
| MENU 键 | 暂停 / 继续 |
| 右手柄指向 + 扳机 / A | 菜单点击 |

锁定：把敌机保持在准星 20° 锥角内约 1.3 秒即可锁定，锁定后导弹追踪；未锁定则朝准星方向直射。

---

## 4. 构建

环境：Unity 2022.3.62f3c1 + PICO Unity Integration SDK 6.2.0，Android ARM64 / IL2CPP / OpenGLES3。

```powershell
# 1. 配置工程（PICO loader、图形 API、包名）
Unity.exe -batchmode -quit -projectPath F:\dusk-patrol-vr `
  -executeMethod DuskPatrol.Editor.DuskPatrolSetup.Configure -logFile Logs\configure.log

# 2. 重新生成主场景（场景是脚本生成的）
Unity.exe -batchmode -quit -projectPath F:\dusk-patrol-vr `
  -executeMethod DuskPatrol.Editor.DuskPatrolSetup.CreateFlightScene -logFile Logs\flight-scene.log

# 3. 打包 APK
Unity.exe -batchmode -quit -projectPath F:\dusk-patrol-vr `
  -executeMethod DuskPatrol.Editor.DuskPatrolSetup.BuildAndroid -logFile Logs\flight-build.log
```

也可以在 Unity 菜单里依次点 **Dusk Patrol → 1. Configure Project / 2. Rebuild Flight Scene / 3. Build APK**。
产物：`Build/DuskPatrolVR-Flight.apk`。

> ⚠️ 工程路径必须是纯英文（`F:\dusk-patrol-vr`），中文路径下 Unity Android 打包会失败。
> ⚠️ **场景改动后要先删 `Library/Bee/artifacts/Android` 与 `Library/PlayerDataCache` 再打包**，否则增量产物可能损坏，表现为启动即 `level0 is corrupted` 崩溃。详见 [docs/DEVICE_TEST.md](docs/DEVICE_TEST.md)。

---

## 5. 目录

```
Assets/
  Scripts/
    FlightModel.cs          飞行状态机（无 MonoBehaviour、无每帧分配）
    FlightController.cs     XR 输入、生命值、渲染根同步
    EnemyManager.cs         敌机池 + 三种 AI + 波次生成
    EscortManager.cs        AI 僚机与指令
    MissileSystem.cs        导弹池、追踪、近炸
    TargetLockSystem.cs     视线锁定与锁定框
    EnemyIndicatorSystem.cs HUD 敌机标识 / 边缘箭头 / 方位摘要
    MissionController.cs    任务阶段机、波次、计分
    GameFlowController.cs   中文世界空间菜单（标题 / 简报 / 设置 / 暂停 / 结算）
    CockpitDisplay.cs       座舱仪表与真实雷达
    CombatFx.cs  AudioDirector.cs  SquadCommandSystem.cs
    WorldData.cs  WorldEnvironment.cs  JetFactory.cs  AircraftVisuals.cs
    PerformanceMonitor.cs   自适应渲染比例
  Editor/DuskPatrolSetup.cs 一键配置 / 生成场景 / 打包
  Shaders/DuskSky.shader    地形 + 云 + 海面的光线步进天空盒
  Shaders/CombatFx.shader   特效（加色 / 透明）
  Shaders/CombatFxHud.shader HUD 专用（ZTest Always）
```

---

## 6. 技术要点

- **渲染坐标系**：所有玩法坐标都是「虚拟世界坐标」。`World Objects` 根节点每帧移动到 `-玩家位置`，主相机保持在原点，天空盒着色器用 `_CameraWorldPos = 相机位置 + 玩家位置` 反推真实位置。因此场景内的敌机、导弹、爆炸必须用 **localPosition** 放在根节点下——这也是本次修复的关键缺陷之一。
- **性能**：对象全部池化（敌机 8、导弹 6、特效 56 球 / 40 线），每帧零 GC；网格与材质只构建一次；`PerformanceMonitor` 按 FPS 自动调节 `eyeTextureResolutionScale`（0.62–1.0）。
- **音频**：启动时用 `AudioClip.Create` 合成引擎、发射、爆炸、锁定音、警告音与胜负音，无外部音频资源；爆炸按距离做 3D 衰减。
- **输入**：直接读 `UnityEngine.XR.InputDevices`，不依赖 XRI 的交互组件，避免 PICO 手柄映射差异。

---

## 7. 已知限制 / 下一步

- [x] 真机启动 / 90fps / 世界生成 / 波次 / 锁定 —— 已在 PICO Space Pro（B3110）上通过（见 `docs/DEVICE_TEST.md`）
- [ ] 30 分钟连续游玩验收（内存、FPS、发热）尚未跑满
- [ ] 手部追踪（需要 `com.unity.xr.hands`）未接入，目前只有手柄
- [ ] 海面 / 岛屿目前是程序化着色，没有可交互的实体对象
- [ ] 难度只有三档，没有难度自适应

---

## 8. 第三方素材与许可

- 中文字体 Noto Sans SC（SIL OFL 1.1），菜单按钮贴图与 KenneyFuture 字体见 `Assets/Resources/Menu/License.txt`。
- 背景音乐（CC0）来源见 `Assets/Audio/CREDITS.md`。
- 其余程序化地形、云层、机体网格、音效与 UI 均由本项目代码生成。
