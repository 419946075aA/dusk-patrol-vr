using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR;

namespace DuskPatrol
{
    /// <summary>
    /// Diegetic Chinese menu: title, briefing, settings, controls, pause and debrief.
    /// A controller ray casts onto the world-space panel; the stick and A/B buttons also work.
    /// </summary>
    public sealed class GameFlowController : MonoBehaviour
    {
        private sealed class Entry
        {
            public Image Background;
            public Text Label;
            public string LabelText;
            public Action Action;
        }

        private enum Page
        {
            Title,
            Briefing,
            Settings,
            Controls,
            Pause,
            Debrief
        }

        [SerializeField] private MissionController mission;
        [SerializeField] private FlightController flight;
        [SerializeField] private EnemyManager enemies;
        [SerializeField] private Transform rightController;

        private readonly List<Entry> entries = new List<Entry>();
        private InputDevice leftHand;
        private InputDevice rightHand;
        private Canvas canvas;
        private RectTransform content;
        private Font font;
        private Sprite buttonSprite;
        private Sprite selectedSprite;
        private AudioSource music;
        private LineRenderer pointer;
        private Page page = Page.Title;
        private int selected;
        private bool menuVisible;
        private bool fromPause;
        private bool acceptWasPressed;
        private bool backWasPressed;
        private bool menuWasPressed;
        private bool triggerWasPressed;
        private float nextNavigation;
        private float inputUnlockTime;
        private float nextDeviceRefresh;
        private int renderScaleIndex = 1;
        private bool renderAuto;
        private bool comfortRoll;
        private int difficultyIndex = 1;
        private bool invertSteering;
        private readonly float[] renderScales = { 0.7f, 0.8f, 0.9f, 1.0f };
        private readonly string[] difficultyNames = { "简单", "普通", "王牌" };

        private static readonly Color Cyan = new Color(0.25f, 0.95f, 1.0f);
        private static readonly Color Amber = new Color(1.0f, 0.78f, 0.25f);
        private static readonly Color TextColor = new Color(0.82f, 0.94f, 1.0f);

        private void Awake()
        {
            if (mission == null) mission = Rig.Find<MissionController>(this);
            if (flight == null) flight = Rig.Find<FlightController>(this);
            if (enemies == null) enemies = Rig.Find<EnemyManager>(this);
        }

        private void Start()
        {
            font = HudText.Font;
            buttonSprite = LoadSprite("Button");
            selectedSprite = LoadSprite("ButtonSelected");
            music = GetComponent<AudioSource>();
            if (mission != null)
            {
                mission.Completed += OnMissionCompleted;
                mission.Failed += OnMissionFailed;
            }
            BuildCanvas();
            BuildPointer();
            SyncRenderScale();
            if (flight != null)
                invertSteering = flight.InvertSteering;
            ShowTitle();
            if (DeviceDebug.Autostart == "quick")
                StartCoroutine(AutostartNextFrame(true));
            else if (DeviceDebug.Autostart == "mission")
                StartCoroutine(AutostartNextFrame(false));
        }

        private System.Collections.IEnumerator AutostartNextFrame(bool quick)
        {
            // Let every other component finish its Start() (enemy pool, escort wingmen, XR camera)
            // before the mission director spawns the first wave.
            yield return null;
            yield return null;
            if (quick)
                StartQuickCombat();
            else
                StartMission();
        }

        private void OnDestroy()
        {
            if (mission != null)
            {
                mission.Completed -= OnMissionCompleted;
                mission.Failed -= OnMissionFailed;
            }
            Time.timeScale = 1.0f;
        }

        private void OnMissionCompleted()
        {
            ShowDebrief();
        }

        private void OnMissionFailed()
        {
            ShowDebrief();
        }

        private void Update()
        {
            // Keep the menu hidden until the entrance sequence has finished.
            if (menuVisible && canvas != null)
            {
                bool show = !CockpitDisplay.IntroVisible;
                if (canvas.gameObject.activeSelf != show)
                    canvas.gameObject.SetActive(show);
                if (!show && pointer != null)
                    pointer.enabled = false;
            }
            if (CockpitDisplay.IntroVisible)
            {
                leftHand = default;
                rightHand = default;
                return;
            }

            float now = Time.unscaledTime;
            if (now >= nextDeviceRefresh)
            {
                nextDeviceRefresh = now + 1.0f;
                leftHand = Rig.GetController(XRNode.LeftHand);
                rightHand = Rig.GetController(XRNode.RightHand);
            }

            bool accept = false;
            bool back = false;
            bool menu = false;
            float trigger = 0.0f;
            Vector2 navigation = Vector2.zero;
            if (leftHand.isValid)
            {
                leftHand.TryGetFeatureValue(CommonUsages.primary2DAxis, out navigation);
                leftHand.TryGetFeatureValue(CommonUsages.menuButton, out menu);
            }
            if (rightHand.isValid)
            {
                rightHand.TryGetFeatureValue(CommonUsages.primaryButton, out accept);
                rightHand.TryGetFeatureValue(CommonUsages.trigger, out trigger);
                rightHand.TryGetFeatureValue(CommonUsages.secondaryButton, out back);
                rightHand.TryGetFeatureValue(CommonUsages.menuButton, out bool rightMenu);
                menu |= rightMenu;
            }

            if (menu && !menuWasPressed)
            {
                if (!menuVisible)
                    ShowPause();
                else if (fromPause)
                    Resume();
            }
            menuWasPressed = menu;

            if (!menuVisible)
            {
                if (pointer != null)
                    pointer.enabled = false;
                return;
            }

            UpdatePointer();
            if (Time.unscaledTime < inputUnlockTime)
            {
                acceptWasPressed = accept;
                triggerWasPressed = trigger > 0.8f;
                backWasPressed = back;
                return;
            }

            bool triggerClick = trigger > 0.8f;
            if (Mathf.Abs(navigation.y) > 0.55f && Time.unscaledTime >= nextNavigation && entries.Count > 0)
            {
                selected = (selected + (navigation.y < 0.0f ? 1 : -1) + entries.Count) % entries.Count;
                nextNavigation = Time.unscaledTime + 0.22f;
                UpdateSelection();
                PlayClick();
            }
            if (((accept && !acceptWasPressed) || (triggerClick && !triggerWasPressed)) && entries.Count > 0)
                ActivateEntry(selected);
            acceptWasPressed = accept;
            triggerWasPressed = triggerClick;
            if (back && !backWasPressed)
            {
                if (page == Page.Pause)
                    Resume();
                else if (page == Page.Debrief)
                    ReturnToTitle();
                else if (fromPause)
                    ShowPause();
                else
                    ShowTitle();
            }
            backWasPressed = back;
        }

        private void ActivateEntry(int index)
        {
            if (index < 0 || index >= entries.Count)
                return;
            PlayClick();
            entries[index].Action.Invoke();
        }

        private void PlayClick()
        {
            if (AudioDirector.Instance != null)
                AudioDirector.Instance.PlayClick();
        }

        private void ShowTitle()
        {
            page = Page.Title;
            fromPause = false;
            OpenMenu();
            var items = new List<Entry>();
            AddPageEntry(items, "开始任务", StartMission);
            AddPageEntry(items, "快速空战（直接 3v3）", StartQuickCombat);
            AddPageEntry(items, "任务简报", ShowBriefing);
            AddPageEntry(items, "系统设置", ShowSettings);
            AddPageEntry(items, "操作说明", ShowControls);
            AddPageEntry(items, "退出游戏", Exit);
            BuildPage("暮色巡航", "先锋中队 // 3V3 空战", items);
        }

        private void ShowBriefing()
        {
            page = Page.Briefing;
            var items = new List<Entry>();
            AddPageEntry(items, "开始任务", StartMission);
            AddPageEntry(items, "返回上级", ShowTitle);
            BuildPage("任务简报",
                "任务 01 · 暮色巡航\n\n" +
                "① 跟随三个航点穿越峡谷空域\n" +
                "② 飞到湖面青色圆环区，降到 260m 以下停留 3 秒\n" +
                "③ 迎击三波敌机：拦截、编队突击、王牌对决\n" +
                "④ 返回绿色光柱信标完成撤收\n\n" +
                "驾驶舱里会给出一份实时任务清单，锁定的目标与下一个信标都会用 HUD 标出来。", items);
        }

        private void ShowSettings()
        {
            page = Page.Settings;
            var items = new List<Entry>();
            AddPageEntry(items, "难度  " + difficultyNames[difficultyIndex], CycleDifficulty);
            AddPageEntry(items, "视角  " + (flight != null && flight.View == ViewMode.Chase ? "追尾" : "座舱"), ToggleView);
            AddPageEntry(items, "渲染比例  " + RenderScaleLabel(), CycleRenderScale);
            AddPageEntry(items, "舒适横滚  " + (comfortRoll ? "开启" : "关闭"), ToggleComfort);
            AddPageEntry(items, "左右反转  " + (invertSteering ? "开启" : "关闭"), ToggleInvert);
            AddPageEntry(items, "背景音乐  " + (music != null && !music.mute ? "开启" : "关闭"), ToggleMusic);
            AddPageEntry(items, "返回", fromPause ? (Action)ShowPause : (Action)ShowTitle);
            BuildPage("系统设置", "飞行与显示配置", items);
        }

        private void ShowControls()
        {
            page = Page.Controls;
            var items = new List<Entry>();
            AddPageEntry(items, "返回", fromPause ? (Action)ShowPause : (Action)ShowTitle);
            BuildPage("操作说明",
                "左摇杆      转向 / 俯仰\n" +
                "左摇杆按下  切换僚机指令（攻击 / 掩护 / 编队）\n" +
                "右摇杆按下  切换座舱 / 追尾视角\n" +
                "右扳机      加力（消耗燃油）\n" +
                "A 键        发射导弹\n" +
                "B 键        横滚特技\n" +
                "左 X 键     倒飞切换\n" +
                "左 Y 键     重置视角 / 左扳机切换目标\n" +
                "MENU 键     暂停\n\n" +
                "视线 + 准星自动锁定敌机，锁定后导弹追踪。", items);
        }

        private void ShowPause()
        {
            page = Page.Pause;
            fromPause = true;
            OpenMenu();
            bool running = mission != null && mission.IsRunning;
            var items = new List<Entry>();
            if (running)
                AddPageEntry(items, "继续任务", Resume);
            AddPageEntry(items, "重新开始", Restart);
            AddPageEntry(items, "系统设置", ShowSettings);
            AddPageEntry(items, "操作说明", ShowControls);
            AddPageEntry(items, "返回主菜单", ReturnToTitle);
            AddPageEntry(items, "退出游戏", Exit);
            BuildPage(running ? "任务暂停" : "任务结束", running ? "先锋 // 系统待机" : "可选择重新开始", items);
        }

        public bool MenuOpen => menuVisible;

        private void ShowDebrief()
        {
            page = Page.Debrief;
            fromPause = true;
            OpenMenu();
            bool success = mission != null && mission.Phase == MissionPhase.Complete;
            var items = new List<Entry>();
            if (success)
                AddPageEntry(items, "继续巡逻（无尽模式）", ContinueEndless);
            AddPageEntry(items, "重新开始", Restart);
            AddPageEntry(items, "返回主菜单", ReturnToTitle);
            string title = success ? "任务完成  评分 " + (mission != null ? mission.Medal : "C") : "战机损毁";
            string body = string.Empty;
            if (mission != null)
            {
                int minutes = Mathf.FloorToInt(mission.Elapsed / 60.0f);
                int seconds = Mathf.FloorToInt(mission.Elapsed % 60.0f);
                body = mission.ObjectiveSummary() + "\n\n" +
                       "得分  " + mission.Score + "    击落  " + mission.Kills + " 架\n" +
                       "僚机损失  " + mission.WingmenLost + "    用时  " + minutes + ":" + seconds.ToString("00");
            }
            BuildPage(title, body, items);
        }

        private void StartMission()
        {
            if (mission == null)
                return;
            ApplyDifficulty();
            CloseMenu();
            mission.Begin(false);
        }

        private void StartQuickCombat()
        {
            if (mission == null)
                return;
            ApplyDifficulty();
            CloseMenu();
            mission.Begin(true);
        }

        private void ContinueEndless()
        {
            if (mission == null)
                return;
            CloseMenu();
            mission.BeginEndless();
        }

        private void Resume()
        {
            CloseMenu();
        }

        private void ReturnToTitle()
        {
            Time.timeScale = 1.0f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        private void Restart()
        {
            Time.timeScale = 1.0f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        private static void Exit()
        {
            Time.timeScale = 1.0f;
            Application.Quit();
        }

        private void ApplyDifficulty()
        {
            if (enemies != null)
                enemies.Difficulty = difficultyIndex == 0 ? 0.7f : difficultyIndex == 2 ? 1.35f : 1.0f;
        }

        private void CycleDifficulty()
        {
            difficultyIndex = (difficultyIndex + 1) % difficultyNames.Length;
            ApplyDifficulty();
            ShowSettings();
        }

        private void CycleRenderScale()
        {
            if (!renderAuto)
            {
                if (renderScaleIndex + 1 < renderScales.Length)
                {
                    renderScaleIndex++;
                }
                else
                {
                    renderAuto = true;
                }
            }
            else
            {
                renderAuto = false;
                renderScaleIndex = 0;
            }
            ApplyRenderScale();
            ShowSettings();
        }

        private string RenderScaleLabel()
        {
            return renderAuto ? "自动" : renderScales[renderScaleIndex].ToString("0.0");
        }

        private void ApplyRenderScale()
        {
            PerformanceMonitor monitor = Rig.Find<PerformanceMonitor>(this);
            if (monitor == null)
                return;
            if (renderAuto)
                monitor.SetAuto();
            else
                monitor.SetManualScale(renderScales[renderScaleIndex]);
        }

        private void SyncRenderScale()
        {
            PerformanceMonitor monitor = Rig.Find<PerformanceMonitor>(this);
            if (monitor == null)
                return;
            renderAuto = monitor.IsAuto;
            float current = monitor.Scale;
            int best = 0;
            float bestDelta = float.MaxValue;
            for (int i = 0; i < renderScales.Length; i++)
            {
                float delta = Mathf.Abs(renderScales[i] - current);
                if (delta < bestDelta)
                {
                    bestDelta = delta;
                    best = i;
                }
            }
            renderScaleIndex = best;
        }

        private void ToggleComfort()
        {
            comfortRoll = !comfortRoll;
            if (flight != null)
            {
                flight.ComfortRoll = comfortRoll;
                flight.Model.RollLimit = comfortRoll ? 0.45f : 0.75f;
            }
            ShowSettings();
        }

        private void ToggleInvert()
        {
            invertSteering = !invertSteering;
            if (flight != null)
                flight.SetInvertSteering(invertSteering);
            ShowSettings();
        }

        private void ToggleView()
        {
            if (flight != null)
                flight.ToggleView();
            ShowSettings();
        }

        private void ToggleMusic()
        {
            if (AudioDirector.Instance != null)
                AudioDirector.Instance.MusicMuted = !AudioDirector.Instance.MusicMuted;
            else if (music != null)
                music.mute = !music.mute;
            ShowSettings();
        }

        private void BuildPage(string title, string subtitle, List<Entry> pageEntries)
        {
            for (int i = content.childCount - 1; i >= 0; i--)
                Destroy(content.GetChild(i).gameObject);
            entries.Clear();
            AddText(content, "Title", title, 44, Cyan, new Vector2(0.0f, 262.0f), new Vector2(740.0f, 52.0f));
            int lines = 1;
            for (int i = 0; i < subtitle.Length; i++)
            {
                if (subtitle[i] == '\n')
                    lines++;
            }
            float subtitleHeight = Mathf.Clamp(lines * 24.0f + 24.0f, 64.0f, 250.0f);
            float subtitleCenter = 225.0f - subtitleHeight * 0.5f;
            AddText(content, "Subtitle", subtitle, 17, TextColor, new Vector2(0.0f, subtitleCenter), new Vector2(720.0f, subtitleHeight));
            float startY = subtitleCenter - subtitleHeight * 0.5f - 46.0f;
            float spacing = pageEntries.Count > 4 ? 62.0f : 70.0f;
            for (int i = 0; i < pageEntries.Count; i++)
            {
                Entry source = pageEntries[i];
                float y = startY - i * spacing;
                var background = AddImage(content, "Menu Option", ButtonColor(false), new Vector2(0.0f, y), new Vector2(560.0f, 56.0f), buttonSprite);
                background.type = Image.Type.Sliced;
                var label = AddText(background.transform, "Option Label", source.LabelText, 21, TextColor, Vector2.zero, new Vector2(530.0f, 50.0f));
                entries.Add(new Entry { Background = background, Label = label, Action = source.Action });
            }
            selected = 0;
            UpdateSelection();
        }

        private static void AddPageEntry(List<Entry> items, string label, Action action)
        {
            items.Add(new Entry { LabelText = label, Action = action });
        }

        private void UpdateSelection()
        {
            for (int i = 0; i < entries.Count; i++)
            {
                entries[i].Background.sprite = i == selected ? selectedSprite : buttonSprite;
                entries[i].Background.color = ButtonColor(i == selected);
                entries[i].Label.color = i == selected ? Amber : TextColor;
            }
        }

        /// <summary>Dark tints so the light menu sprite never washes out the label text.</summary>
        private static Color ButtonColor(bool selected)
        {
            return selected ? new Color(0.36f, 0.26f, 0.07f, 0.98f) : new Color(0.07f, 0.14f, 0.21f, 0.95f);
        }

        private void OpenMenu()
        {
            menuVisible = true;
            Time.timeScale = 0.0f;
            inputUnlockTime = Time.unscaledTime + 0.35f;
            if (mission != null)
                mission.enabled = false;
            if (canvas != null)
                canvas.gameObject.SetActive(true);
            if (pointer != null)
                pointer.enabled = true;
        }

        private void CloseMenu()
        {
            menuVisible = false;
            Time.timeScale = 1.0f;
            if (mission != null)
                mission.enabled = true;
            if (canvas != null)
                canvas.gameObject.SetActive(false);
            if (pointer != null)
                pointer.enabled = false;
        }

        private void BuildCanvas()
        {
            var gameObject = new GameObject("Combat Menu", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            gameObject.transform.SetParent(transform, false);
            gameObject.transform.localPosition = new Vector3(0.0f, 2.35f, 6.6f);
            gameObject.transform.localScale = Vector3.one * 0.001f;
            canvas = gameObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var root = (RectTransform)gameObject.transform;
            root.sizeDelta = new Vector2(820.0f, 620.0f);
            var background = AddImage(root, "Menu Panel", new Color(0.025f, 0.075f, 0.12f, 0.96f), Vector2.zero, new Vector2(820.0f, 620.0f), buttonSprite);
            background.type = Image.Type.Sliced;
            AddImage(root, "Top Accent", Cyan, new Vector2(0.0f, 302.0f), new Vector2(760.0f, 3.0f));
            content = AddRect(root, "Content", Vector2.zero, new Vector2(800.0f, 600.0f));
        }

        private void BuildPointer()
        {
            if (rightController == null)
                return;
            var gameObject = new GameObject("Menu Pointer");
            gameObject.transform.SetParent(rightController, false);
            pointer = gameObject.AddComponent<LineRenderer>();
            pointer.useWorldSpace = false;
            pointer.positionCount = 2;
            pointer.widthMultiplier = 0.004f;
            pointer.numCapVertices = 2;
            pointer.sharedMaterial = CombatFxMaterial.Load().Hud;
            pointer.startColor = Cyan;
            pointer.endColor = Cyan;
            pointer.SetPosition(0, Vector3.zero);
            pointer.SetPosition(1, Vector3.forward * 6.0f);
            pointer.enabled = false;
        }

        private void UpdatePointer()
        {
            if (pointer == null || rightController == null || canvas == null)
                return;
            pointer.enabled = true;
            Vector3 end = Vector3.forward * 6.0f;
            var ray = new Ray(rightController.position, rightController.forward);
            var plane = new Plane(-canvas.transform.forward, canvas.transform.position);
            if (plane.Raycast(ray, out float distance) && distance < 12.0f)
            {
                Vector3 hit = ray.GetPoint(distance);
                end = rightController.InverseTransformPoint(hit);
                for (int i = 0; i < entries.Count; i++)
                {
                    RectTransform rect = entries[i].Background.rectTransform;
                    Vector3 local = rect.InverseTransformPoint(hit);
                    if (rect.rect.Contains(new Vector2(local.x, local.y)))
                    {
                        if (selected != i)
                        {
                            selected = i;
                            UpdateSelection();
                        }
                        break;
                    }
                }
            }
            pointer.SetPosition(0, Vector3.zero);
            pointer.SetPosition(1, end);
        }

        private Sprite LoadSprite(string name)
        {
            var texture = Resources.Load<Texture2D>("Menu/" + name);
            if (texture == null)
                return null;
            return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100.0f, 0, SpriteMeshType.FullRect, new Vector4(18, 14, 18, 14));
        }

        private static RectTransform AddRect(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var gameObject = new GameObject(name, typeof(RectTransform));
            gameObject.transform.SetParent(parent, false);
            var rect = (RectTransform)gameObject.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static Image AddImage(Transform parent, string name, Color color, Vector2 position, Vector2 size, Sprite sprite = null)
        {
            var rect = AddRect(parent, name, position, size);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }

        private Text AddText(Transform parent, string name, string value, int size, Color color, Vector2 position, Vector2 dimensions)
        {
            var rect = AddRect(parent, name, position, dimensions);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.text = value;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }
    }
}
