# 第三方素材说明

## 背景音乐

- 曲目：**5 Chiptunes (Action)** — Juhani Junkala（OpenGameArt 用户 SubspaceAudio）
- 页面：https://opengameart.org/content/5-chiptunes-action
- 授权：**CC0 1.0（公有领域）**，可商用、可修改、无需署名（此处仍保留署名，出于礼貌）
- 本项目使用：`Assets/Audio/theme.wav`（44.1kHz / 16bit / 立体声，峰值归一化到 -3dB，首尾静音已裁剪）

其余音效（引擎、导弹发射、爆炸、锁定提示、警告、胜负提示）全部由 `AudioDirector.cs` 在运行时程序化合成，
不依赖任何外部音频文件。

## 字体与 UI 贴图

- Noto Sans SC：SIL Open Font License 1.1，见 `Assets/Resources/Menu/Noto-License.txt`
- 菜单按钮贴图与 KenneyFuture 字体：Kenney「UI Pack: Sci-fi」，CC0，见 `Assets/Resources/Menu/License.txt`