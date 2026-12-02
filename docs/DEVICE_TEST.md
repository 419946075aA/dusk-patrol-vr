# 真机验收手册 · PICO Space Pro / PICO 4

本文件记录在 **PICO Space Pro（B3110，PICO OS 6.3.0，Android 16，arm64）** 上的实测流程与坑。

---

## 1. 连接设备

```powershell
$adb = "F:\dusk-patrol-vr\.tools\UnityEditors\2022.3.62f3c1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe"
& $adb devices
# 期望看到: PB32...  device product:swan model:B3110
```

没设备时依次排查：
1. 头显里 **设置 → 通用 → 开发者选项 → USB 调试** 打开；
2. 数据线插好（能识别到 `USB\VID_2D40&PID_00C5`）；
3. `adb kill-server; adb start-server`。

---

## 2. 启动应用（无需手柄）

系统 VR Guardian 只在**头显被佩戴 / 安全区就绪**时才允许启动 VR 应用，否则日志里是
`VR_GUARDIAN_STARTUP_DEBUG defer pending app: ... safeZoneReady=false`，应用会停在后台。

戴上头显后：

```powershell
& $adb shell am start -n com.duskpatrol.vr/com.unity3d.player.UnityPlayerActivity `
    -e dusk_autostart quick -e dusk_capture 1
```

- `dusk_autostart=quick`：跳过菜单直接 3v3
- `dusk_autostart=mission`：跳过菜单但走完整任务（航点→侦察→空战→返航）
- `dusk_capture=1`：在第 2/6/12/20/30/45 秒把眼缓冲截图写到
  `/sdcard/Android/data/com.duskpatrol.vr/files/shot_XX.png`

拉取截图与日志：

```powershell
& $adb pull /sdcard/Android/data/com.duskpatrol.vr/files/ .\devshots
& $adb logcat -d -v time | Select-String 'DUSK_'
```

正常启动的日志顺序：

```
DUSK_DEBUG_INTENT autostart=quick capture=True
DUSK_SQUAD_ORDER 攻击
DUSK_FLIGHT_START
DUSK_WAVE_START 1 count=2
DUSK_WORLD_READY
DUSK_PERF fps=...
```

---

## 3. 打包的坑（重要）

### 3.1 `level0 is corrupted` → 应用一启动就 SIGTRAP

```
E/Unity: The file '.../assets/bin/Data/level0' is corrupted!
```

**成因**：场景里存在 **missing script** 引用（MonoBehaviour 的 `m_Script` GUID 在工程中不存在）。
构建时会把坏引用写进 level0，运行时序列化越界直接崩溃。本项目的触发源是
`PlayerAircraftVisual`（定义在 `AircraftVisuals.cs` 里的第二个 MonoBehaviour）——它的 .meta GUID 变过。

**排查方法**：把场景里所有 `m_Script` 的 GUID 与工程/包内 `.meta` 比对，出现 `UNKNOWN` 就是它。

**修复**：不要在一个非同名 .cs 里放 MonoBehaviour 并挂到场景；每个 MonoBehaviour 单独一个同名文件。

### 3.2 增量构建会复用坏产物

场景改动后，**先删 Android 构建产物再打包**：

```powershell
Remove-Item F:\dusk-patrol-vr\Library\Bee\artifacts\Android -Recurse -Force
Remove-Item F:\dusk-patrol-vr\Library\PlayerDataCache -Recurse -Force
Unity.exe -batchmode -quit -projectPath F:\dusk-patrol-vr `
  -executeMethod DuskPatrol.Editor.DuskPatrolSetup.BuildAll -logFile Logs\flight-build.log
```

### 3.3 不要在应用运行时 `install -r`

先 `adb shell am force-stop com.duskpatrol.vr`，否则旧进程会以 SIGTRAP 崩溃，日志看起来像新包崩了。

---

## 4. 实测结果（2026-12-02）

| 项 | 结果 |
|---|---|
| 启动 | 正常，世界生成 ~1.3s（`DUSK_WORLD_READY`） |
| 帧率 | 90Hz 屏幕下 **稳定 90 fps**（渲染比例锁定 0.70） |
| 第 1 波 | `DUSK_WAVE_START 1 count=2`，敌机正常出现 |
| 锁定 | `DUSK_LOCK_CONFIRM BANDIT-2`（视线锁定生效） |
| 内存 | PSS ≈ 545 MB，无增长异常 |
| 崩溃 | 无（修复 level0 之后连续多次启动/运行无异常） |

### 4.1 「每隔几秒黑一下」的根因

`PerformanceMonitor` 原来每 2.5 秒调整一次 `XRSettings.eyeTextureResolutionScale`。
**改动这个值会重建眼纹理交换链，产生一帧黑屏**，在 90Hz 下看起来就是规律性眨眼。

修复：飞行中只采样 FPS，**分辨率只在暂停/菜单时应用**（此时换交换链不可见）。
稳定后 `DUSK_PERF` 会看到 `scale=0.70 desired=0.75` 这样的日志——desired 在变、scale 不变。

### 4.2 座舱外观

为了排查"糊屏"曾把座舱几何全删掉，真正遮挡视野的其实是**手柄方块模型**。
现在 `CockpitShell.cs` 在运行时搭出：

- 座舱 A 柱 + 顶棚横梁 + 斜撑（位于 ±38°，只框住边缘）
- 左右侧窗台、侧控制台
- 仪表台遮光罩 + 三颗告警灯（Master Caution / Lock / Sys）
- 操纵杆与油门握把

全部放在视线下方或视野边缘，中央视野保持通透。

### 4.3 交战距离与舒适度（VR 手感）

| 项 | 旧 | 新 |
|---|---|---|
| 敌机出生距离 | 前方 1100m | **前方 2400m**（横向 ±320m，高度 +120m） |
| 追击型最小距离 | 130m 才脱离 | **360m 就脱离**（1.6s 脱离后重新交战） |
| 狙击型最小距离 | 无 | 520m |
| 王牌最小距离 | 130m | 280m |
| 开火最近距离 | 无限制 | **220m 内不开火** |
| 敌机巡航速度 | 155–188 | 150–182（比玩家慢，能甩开） |
| 僚机伤害 | 14 / 1.5s | 9 / 1.8s（避免僚机替玩家清场） |

设计意图：把「贴脸狗斗」变成「中距离对头 → 交错 → 拉开再进」的空战节奏，VR 里不容易晕、也不容易一直看到机头糊脸。

### 4.4 座舱与 HUD 动效

- **告警灯**（仪表台遮光罩上 3 颗）实时反映状态：
  - 橙灯：结构 <35% 急速闪 / 燃油 <25% 慢闪
  - 黄灯：正在锁定；绿灯：锁定成功，呼吸闪
  - 青灯：加力燃烧室开启
- **准星**：锁定后呼吸脉动；发射导弹时向外"踢"一下；结构危险时变红并加快脉动
- **加载遮罩**：世界生成 1.3s 内显示深色遮罩 +「正在生成世界…」，生成完成后 0.8s 淡出
- **座舱细节**：左控制台 3 个旋钮、右控制台 2 个拨杆、操纵杆/油门握把

### 4.5 双视角：座舱 / 追尾

| 视角 | 相机 | 适合 |
|---|---|---|
| **座舱**（默认） | 相机坐在座舱里，随机体完整 Roll | 沉浸、录 Demo 用 |
| **追尾**（第三人称） | 机身后上方 42m / 高 12m，**只跟 Yaw/Pitch、忽略 Roll**，带阻尼平滑 | 容易晕的人、先熟悉操作 |

切换：**右摇杆按下**（随时）或 设置 → 视角。切到追尾时会显示自己的战机模型，座舱框架与仪表盘自动隐藏，
屏幕下方出现一条状态带（速度 / 高度 / 结构 / 挂弹）。

追尾相机的关键点是"忽略 Roll"——如果把横滚也传给相机，整个世界会绕着头转，那才是 VR 眩晕的主要来源。
相机位置与朝向都做了 `1-exp(-k·dt)` 阻尼，急转时不会甩镜头。

### 4.6 清晰度与渲染比例

眼纹理分辨率（`XRSettings.eyeTextureResolutionScale`）直接决定画面锐利度。默认 **0.9**，
并且会 **记住设置**（PlayerPrefs `dusk_render_scale` / `dusk_render_mode`）：

- 菜单 → 系统设置 → **渲染比例** 依次为 `0.7 → 0.8 → 0.9 → 1.0 → 自动`
- 实测（PICO Space Pro 90Hz）：**0.9 渲染比例 + 2x MSAA**；4x MSAA 实测只有 50–78fps，已回退到 2x
- 「自动」模式只在**暂停时**调整，飞行中永不改分辨率（改分辨率会重建交换链，闪一帧）

> 之前有个 bug：手动选的比例会在暂停时被自适应逻辑弹回，且重启丢失。现已修复——
> `PerformanceMonitor` 现在用 `dusk_render_mode` 区分手动/自动，手动模式下自适应完全关闭。

### 4.7 摘下头显后再戴回：输入失效 / 视角乱

现象：放下头显一会儿再拿起来，视角异常，按 MENU 也叫不出菜单。

根因（日志证据）：

- 手柄休眠后，PICO 把同一 XRNode 交给**手势追踪**（`ActiveInputType is hand`）。我们原来把返回的设备
  当手柄读，摇杆/按键全是噪声，`menuButton` 读不到；
- 噪声输入会反复触发 `RecenterPressed`，日志里就是每 0.5 秒一条 `DUSK_VIEW_RECENTER`——视角被不停重置，
  所以"视角奇怪"；
- 设备句柄只在 `!isValid` 时才重新获取，而设备休眠后句柄仍然 valid，于是永远缓存了错误的设备。

修复：

- `Rig.IsController()` 只接受 `InputDeviceCharacteristics.Controller`（带 `trigger` 特征的回退）；
- 左右手设备**每秒重新获取**一次，手柄唤醒后自动接上；
- `OnApplicationFocus/OnApplicationPause`：摘下头显时冻结模拟（`Time.timeScale=0`），避免回来时飞机早已飞走；
  恢复时重新对准视角并清空按键边沿，防止一戴上就误触发；
- MENU 键改为一律可打开暂停菜单（任务失败后也能打开，以便重新开始）。

### 4.8 目标标记与任务清单（解决"找不到绿色信标"）

之前返航信标只是一个 80m 的细圆环，2km 外几乎不可见。现在：

- **返航信标**：180m 宽、1200m 高的绿色光柱 + 260m 大圆环 + 120m 内环，带轻微脉动，数公里外可见；
- **目标标记**（`ObjectiveMarker.cs`）：航点 / 侦察区 / 返航信标都会在 HUD 上显示菱形标记 + 距离；
  目标在视野外时自动变成**屏幕边缘箭头**并给出距离，跟着箭头飞就能找到；
- **任务清单**（HUD 左侧）：`任务 01 · 暮色巡航`，四行目标实时打勾：
  `✓ 航点 3/3 / ✓ 低空侦察 / ▶ 空战 1/3 / ○ 返航基地`；
- 任务简报与结算界面都改成同一份清单，结算能看到哪一条完成了。

### 4.9 VR 入场序列（替代黑屏加载）

参考两篇公开资料的做法——**先淡入环境音、再淡入画面，用世界内过渡代替平面 splash**：

- [Intel《Guidelines for Immersive VR Experiences》](https://www.thailand.intel.com/content/dam/develop/external/us/en/documents/guidelinesforimmersivevirtualrealityexperiences.pdf)
  （原文建议：startup 时先淡入环境声，再淡入画面，避免突兀的跳变）
- [Protecting presence in VR design: Killing the loading screen](https://ispr.info/2025/12/15/protecting-presence-in-vr-design-killing-the-loading-screen/)

实现（`CockpitDisplay.IntroSequence`）：

1. 黑幕 + 标题「暮 色 巡 航 / DUSK PATROL VR」，下方「正在生成世界…」；
2. 世界生成完成后播放合成的**系统上电音**（`AudioDirector.PlayIntro`：涡轮升调 + 上线提示音）；
3. 逐行打出启动自检：地形与云层 / 飞行控制 / 雷达与武器 / 僚机链路 → 「准备起飞」；
4. 1.2 秒淡出，音乐同步淡入（`musicFade`），进入菜单或直接开局。

待补：
- [ ] 30 分钟连续游玩（无尽模式）
- [ ] 手柄实机手感（摇杆方向、俯仰、加力、导弹、僚机指令）
- [ ] 中文 HUD 在头显内的可读性
