# 发布到 GitHub 并投稿 · 保姆级步骤

> 目标：把 `F:\dusk-patrol-vr` 推送到 GitHub，拿到仓库链接，再在
> <https://spaceprogram-cn.picoxr.com/> 提交作品。

---

## 0. 一页速查

| 步骤 | 做什么 | 结果 |
|---|---|---|
| 1 | 注册 / 登录 GitHub | 有账号 |
| 2 | 新建空仓库 `dusk-patrol-vr`（Public） | 拿到仓库地址 |
| 3 | 本地提交（本节第 3 步命令已帮你跑过） | 有 commit |
| 4 | `git push` 推上去 | 代码上线 |
| 5 | 上传 APK 到 Release | 评委可直接下载安装 |
| 6 | 在比赛官网填报 | 完成投稿 |

---

## 1. 注册 GitHub

1. 打开 <https://github.com/signup>
2. 邮箱 → 密码 → 用户名（建议英文，如 `duskpatrol`）→ 验证邮箱
3. 登录后右上角头像 → **Settings** → 建议把 **Profile → Name** 填成中文名或团队名（会显示在 commit 上）

---

## 2. 新建仓库

1. 右上角 **+ → New repository**
2. 填写：
   - **Repository name**：`dusk-patrol-vr`
   - **Description**：`PICO 4 VR 座舱空战 · 程序化世界 · Unity OpenXR`
   - **Public**（公开；私有仓库需要给 PICO 分享 Deploy Key，麻烦）
   - **不要**勾选 "Add a README file" / "Add .gitignore" / "Choose a license"（本地已经有）
3. 点 **Create repository**，记下页面上的地址，形如：
   `https://github.com/你的用户名/dusk-patrol-vr.git`

---

## 3. 本地提交（我已经帮你执行过，可跳过）

在 `F:\dusk-patrol-vr` 下执行：

```powershell
$git = "C:\Users\86199\AppData\Local\Programs\Git\cmd\git.exe"
& $git init
& $git add .
& $git commit -m "Dusk Patrol VR: VR cockpit air combat over a procedural dusk archipelago"
```

---

## 4. 推送到 GitHub

```powershell
$git = "C:\Users\86199\AppData\Local\Programs\Git\cmd\git.exe"
cd F:\dusk-patrol-vr
& $git branch -M main
& $git remote add origin https://github.com/你的用户名/dusk-patrol-vr.git
& $git push -u origin main
```

第一次推送会弹出浏览器窗口让你登录 GitHub（Git Credential Manager），
登录授权后会自动完成；也可以在弹出的窗口里粘贴 **Personal Access Token**。

> 仓库约 250 MB（含 PICO Unity SDK），首次上传视网速需要几分钟，属正常。

---

## 5. 上传 APK 到 Release

1. 仓库页右侧 **Releases → Create a new release**
2. **Tag**：`v1.0`，**Title**：`Dusk Patrol VR v1.0`
3. 拖入 `Build/DuskPatrolVR-Flight.apk`（安装包不放进代码仓库）
4. 描述里写：适配 PICO 4 / PICO Space Pro（PICO OS 6.x），Android 10+，安装后从资源库启动
5. **Publish release**

---

## 6. 在比赛官网填报

<https://spaceprogram-cn.picoxr.com/> → 立即报名 / 提交作品，需要：

| 字段 | 内容 |
|---|---|
| 赛道 | 沉浸内容创作（Unity / Unreal OpenXR SDK） |
| 作品名称 | 暮色巡航 VR（Dusk Patrol VR） |
| GitHub 仓库 | `https://github.com/你的用户名/dusk-patrol-vr` |
| 安装包 | Release 里的 APK 链接 |
| 测试说明 | 见下面「测试说明模板」 |
| Demo 视频 | 3 分钟内，头显内录屏（建议） |

**测试说明模板**（可直接粘贴）：

```
设备：PICO 4 / PICO Space Pro（PICO OS 6.x，Android 10+）
安装：下载 DuskPatrolVR-Flight.apk 安装，从资源库启动
操作：左摇杆转向俯仰 / 左摇杆按下切换僚机指令 / 右摇杆按下切换座舱与追尾视角
      右扳机加力 / A 发射导弹 / B 横滚 / 左扳机切换目标 / MENU 暂停
流程：开始任务 → 三个航点 → 湖面青色圆环低空侦察 3 秒 → 三波空战 → 返回绿色光柱
提示：默认追尾视角；容易晕可在设置里开「舒适横滚」
```

---

## 7. 后续更新代码

改完代码后：

```powershell
$git = "C:\Users\86199\AppData\Local\Programs\Git\cmd\git.exe"
cd F:\dusk-patrol-vr
& $git add .
& $git commit -m "说明这次改了什么"
& $git push
```

---

## 8. 常见问题

| 问题 | 处理 |
|---|---|
| `git: command not found` | 用上面的完整路径调用 `git.exe`，或把 `C:\Users\86199\AppData\Local\Programs\Git\cmd` 加进 PATH |
| 推送卡住 / 超时 | 网络问题，重试 `git push`；大仓库首次较慢 |
| 误提交了 Library / Build | 已在 `.gitignore` 排除；若已提交：`git rm -r --cached Library Build` 再提交 |
| 想改仓库名 / 转为私有 | GitHub 仓库 **Settings** 里改；私有需给 PICO 分享 Deploy Key |
| 需要撤销上一次提交 | `git reset --soft HEAD~1` |
