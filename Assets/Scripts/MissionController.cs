using System;
using System.Collections.Generic;
using UnityEngine;

namespace DuskPatrol
{
    public enum MissionPhase
    {
        Idle,
        Waypoints,
        Recon,
        Combat,
        Return,
        Complete,
        Failed
    }

    /// <summary>
    /// Mission director: reconnaissance run, three escalating dogfight waves, then a return to base.
    /// After the campaign is cleared the player can keep flying in an endless patrol.
    /// </summary>
    public sealed class MissionController : MonoBehaviour
    {
        [SerializeField] private FlightController flight;
        [SerializeField] private WorldEnvironment environment;
        [SerializeField] private Transform worldRoot;
        [SerializeField] private MissileSystem missiles;
        [SerializeField] private EnemyManager enemies;
        [SerializeField] private EscortManager escorts;

        private readonly List<Vector3> waypoints = new List<Vector3>(3);
        private TextMesh missionText;
        private TextMesh scoreText;
        private TextMesh bannerText;
        private TextMesh taskText;
        private GameObject taskBacking;
        private ObjectiveMarker waypointMarker;
        private ObjectiveMarker reconMarker;
        private ObjectiveMarker returnMarker;
        private bool waypointsDone;
        private bool reconDone;
        private bool combatDone;
        private bool returnDone;
        private GameObject waypointRing;
        private GameObject reconBeacon;
        private GameObject returnRing;
        private Vector3 startPosition;
        private Vector3 reconPosition;
        private int waypointIndex;
        private int wave;
        private float reconHold;
        private float waveTimer;
        private float elapsed;
        private float bannerTimer;
        private bool worldStarted;
        private bool endless;
        private float nextHudUpdate;

        public MissionPhase Phase { get; private set; } = MissionPhase.Idle;
        public int Wave => wave;
        public int WavesTotal => 3;
        public int Score { get; private set; }
        public int Kills { get; private set; }
        public int WingmenLost { get; private set; }
        public float Elapsed => elapsed;
        public bool Endless => endless;
        public bool IsRunning => Phase == MissionPhase.Waypoints || Phase == MissionPhase.Recon || Phase == MissionPhase.Combat || Phase == MissionPhase.Return;
        public string Medal { get; private set; } = "C";

        public event Action Completed;
        public event Action Failed;
        public event Action<MissionPhase> PhaseChanged;

        private void Awake()
        {
            if (flight == null) flight = Rig.Find<FlightController>(this);
            if (environment == null) environment = Rig.Find<WorldEnvironment>(this);
            if (missiles == null) missiles = Rig.Find<MissileSystem>(this);
            if (enemies == null) enemies = Rig.Find<EnemyManager>(this);
            if (escorts == null) escorts = Rig.Find<EscortManager>(this);
            if (worldRoot == null) worldRoot = Rig.FindRoot("World Objects");
        }

        private void Start()
        {
            if (missiles != null)
                missiles.TargetHit += OnTargetHit;
            if (enemies != null)
                enemies.BanditDestroyed += OnBanditDestroyed;
            if (escorts != null)
                escorts.WingmanDown += OnWingmanDown;
            if (flight != null)
                flight.Died += OnPlayerDied;
            BuildHud();
        }

        private void OnDestroy()
        {
            if (missiles != null) missiles.TargetHit -= OnTargetHit;
            if (enemies != null) enemies.BanditDestroyed -= OnBanditDestroyed;
            if (escorts != null) escorts.WingmanDown -= OnWingmanDown;
            if (flight != null) flight.Died -= OnPlayerDied;
        }

        private void BuildHud()
        {
            Camera camera = flight != null ? flight.GetCamera() : Camera.main;
            if (camera == null)
                return;
            HudText.CreateBacking(camera.transform, "Objective Backing", new Vector3(0.0f, 3.5f, 20.06f), 8.0f, 0.9f, 0.2f);
            missionText = HudText.Create(camera.transform, "Mission Objective", new Vector3(0.0f, 3.5f, 20.0f), 0.55f, new Color(0.95f, 0.82f, 0.45f));
            HudText.CreateBacking(camera.transform, "Score Backing", new Vector3(0.0f, 4.05f, 20.06f), 8.0f, 0.8f, 0.16f);
            scoreText = HudText.Create(camera.transform, "Mission Score", new Vector3(0.0f, 4.05f, 20.0f), 0.5f, new Color(0.7f, 0.9f, 1.0f));
            bannerText = HudText.Create(camera.transform, "Mission Banner", new Vector3(0.0f, 0.9f, 20.0f), 0.8f, new Color(1.0f, 0.75f, 0.3f));
            missionText.text = string.Empty;
            scoreText.text = string.Empty;
            bannerText.text = string.Empty;

            // Mission checklist, pinned to the left of the view.
            taskBacking = HudText.CreateBacking(camera.transform, "Task Backing", new Vector3(-9.2f, 2.3f, 20.06f), 7.0f, 2.9f, 0.2f);
            taskText = HudText.Create(camera.transform, "Task List", new Vector3(-9.2f, 2.3f, 20.0f), 0.4f, new Color(0.78f, 0.92f, 1.0f));
            taskText.anchor = TextAnchor.MiddleLeft;
            taskText.alignment = TextAlignment.Left;

            waypointMarker = new ObjectiveMarker(camera.transform, "Waypoint", new Color(1.0f, 0.72f, 0.2f));
            reconMarker = new ObjectiveMarker(camera.transform, "Recon", new Color(0.3f, 0.95f, 1.0f));
            returnMarker = new ObjectiveMarker(camera.transform, "Return", new Color(0.3f, 1.0f, 0.5f), 0.95f);
        }

        public void Begin(bool quickCombat)
        {
            if (flight == null || environment == null)
                return;
            ResetState();
            startPosition = flight.Model.Position;
            FlightBasis basis = flight.Model.GetBasis();

            // Objective positions are always prepared: quick combat skips the recon leg but still
            // needs a return beacon once the waves are cleared.
            reconPosition = startPosition + basis.Forward * 2700.0f + basis.Right * 300.0f + Vector3.down * 150.0f;
            float reconGround = environment.GroundHeight(reconPosition);
            reconPosition.y = Mathf.Max(reconPosition.y, reconGround + 160.0f);

            waypoints.Clear();
            waypoints.Add(startPosition + basis.Forward * 700.0f);
            waypoints.Add(startPosition + basis.Forward * 1400.0f + basis.Right * 400.0f + Vector3.up * 50.0f);
            waypoints.Add(startPosition + basis.Forward * 2100.0f - basis.Right * 300.0f);
            BuildMarkers();

            if (quickCombat)
            {
                // Quick combat only needs the return beacon; hide the recon/waypoint props.
                if (waypointRing != null) waypointRing.SetActive(false);
                if (reconBeacon != null) reconBeacon.SetActive(false);
                if (reconZoneRing != null) reconZoneRing.SetActive(false);
                SetPhase(MissionPhase.Combat);
                wave = 1;
                enemies.BeginWave(wave);
                ShowBanner("第 1 波 · 拦截");
                return;
            }
            waypointIndex = 0;
            SetPhase(MissionPhase.Waypoints);
            ShowBanner("任务开始 · 跟随航点");
        }

        private void ResetState()
        {
            Score = 0;
            Kills = 0;
            WingmenLost = 0;
            elapsed = 0.0f;
            reconHold = 0.0f;
            wave = 0;
            waveTimer = 0.0f;
            endless = false;
            Medal = "C";
        }

        public void BeginEndless()
        {
            if (Phase != MissionPhase.Complete)
                return;
            endless = true;
            wave = Mathf.Max(wave, 3);
            waveTimer = 2.0f;
            SetPhase(MissionPhase.Combat);
            ShowBanner("继续巡逻 · 无尽模式");
        }

        /// <summary>Device-test helper: jump straight to the return leg so the beacon can be checked.</summary>
        public void DebugJumpToReturn()
        {
            if (flight == null)
                return;
            if (returnRing == null)
                BuildMarkers();
            if (returnRing == null)
                return;
            startPosition = flight.Model.Position;
            combatDone = true;
            wave = WavesTotal;
            SetPhase(MissionPhase.Return);
            returnRing.SetActive(true);
            // Place the beacon 3 km ahead so it can be judged from a distance.
            returnRing.transform.localPosition = startPosition + flight.Basis.Forward * 3000.0f + Vector3.up * 120.0f;
            ShowBanner("DEBUG · 返航测试 3km");
            Debug.Log("DUSK_DEBUG_RETURN");
        }

        private void Update()
        {
            if (Phase == MissionPhase.Idle || Phase == MissionPhase.Complete || Phase == MissionPhase.Failed)
                return;
            if (!worldStarted)
            {
                if (environment == null || !environment.Ready)
                {
                    if (missionText != null)
                        missionText.text = "正在生成世界…";
                    return;
                }
                worldStarted = true;
            }
            if (Time.timeScale <= 0.0f)
                return;
            elapsed += Time.deltaTime;
            if (bannerTimer > 0.0f)
            {
                bannerTimer -= Time.deltaTime;
                if (bannerTimer <= 0.0f && bannerText != null)
                    bannerText.text = string.Empty;
            }

            switch (Phase)
            {
                case MissionPhase.Waypoints:
                    UpdateWaypoints();
                    break;
                case MissionPhase.Recon:
                    UpdateRecon();
                    break;
                case MissionPhase.Combat:
                    UpdateCombat();
                    break;
                case MissionPhase.Return:
                    UpdateReturn();
                    break;
            }
            UpdateHud();
        }

        private void UpdateWaypoints()
        {
            if (waypointIndex >= waypoints.Count)
            {
                SetPhase(MissionPhase.Recon);
                return;
            }
            if (waypointRing != null)
            {
                waypointRing.transform.localPosition = waypoints[waypointIndex];
                FaceCamera(waypointRing);
            }
            float waypointDistance = Vector3.Distance(flight.Model.Position, waypoints[waypointIndex]);
            if (waypointMarker != null)
                waypointMarker.Update(waypoints[waypointIndex], flight.Model.Position,
                    "航点 " + (waypointIndex + 1) + "/" + waypoints.Count + "  " + DistanceLabel(waypointDistance));
            if (waypointDistance > 90.0f)
                return;
            Score += 120;
            waypointIndex++;
            if (waypointIndex >= waypoints.Count)
            {
                if (waypointRing != null)
                    waypointRing.SetActive(false);
                waypointsDone = true;
                if (waypointMarker != null)
                    waypointMarker.Hide();
                SetPhase(MissionPhase.Recon);
            }
            else
            {
                ShowBanner("航点 " + (waypointIndex + 1) + " / " + waypoints.Count);
                Debug.Log("DUSK_WAYPOINT " + waypointIndex);
            }
        }

        private void UpdateRecon()
        {
            if (reconBeacon != null)
                FaceCamera(reconBeacon);
            Vector3 reconWorld = reconPosition + Vector3.up * 90.0f;
            float distance = Vector3.Distance(flight.Model.Position, reconPosition);
            bool inRadius = distance < 320.0f;
            bool lowEnough = flight.Model.AltitudeAgl < 260.0f;
            bool inArea = inRadius && lowEnough;
            reconHold = inArea ? reconHold + Time.deltaTime : Mathf.Max(0.0f, reconHold - Time.deltaTime * 2.0f);

            if (reconMarker != null)
            {
                string hint = inRadius ? (lowEnough ? " " + Mathf.RoundToInt(Mathf.Clamp01(reconHold / 3.0f) * 100.0f) + "%" : "  再降高度") : string.Empty;
                reconMarker.Update(reconWorld, flight.Model.Position, "侦察区  " + DistanceLabel(distance) + hint);
            }
            if (reconZoneRing != null)
            {
                float pulse = 1.0f + Mathf.Sin(Time.time * 2.5f) * 0.04f;
                reconZoneRing.transform.localScale = new Vector3(pulse, 1.0f, pulse);
            }

            if (reconHold < 3.0f)
                return;
            Score += 300;
            reconDone = true;
            if (reconBeacon != null)
                reconBeacon.SetActive(false);
            if (reconZoneRing != null)
                reconZoneRing.SetActive(false);
            if (reconMarker != null)
                reconMarker.Hide();
            SetPhase(MissionPhase.Combat);
            ShowBanner("侦察完成 · 敌机接近");
            Debug.Log("DUSK_MISSION_COMBAT");
        }

        private void UpdateCombat()
        {
            if (enemies == null)
                return;
            if (enemies.AliveCount > 0)
                return;
            waveTimer -= Time.deltaTime;
            if (waveTimer > 0.0f)
                return;
            if (!endless && wave >= WavesTotal)
            {
                combatDone = true;
                if (returnRing == null)
                    BuildMarkers();
                SetPhase(MissionPhase.Return);
                if (returnRing != null)
                {
                    returnRing.SetActive(true);
                    returnRing.transform.localPosition = startPosition + Vector3.up * 60.0f;
                }
                float distance = Vector3.Distance(flight.Model.Position, startPosition);
                ShowBanner("返航 · 跟着绿色光柱 " + DistanceLabel(distance));
                Debug.Log("DUSK_MISSION_RETURN distance=" + Mathf.RoundToInt(distance));
                return;
            }
            wave++;
            int count = enemies.BeginWave(wave);
            if (count == 0)
            {
                SetPhase(MissionPhase.Return);
                return;
            }
            ShowBanner(endless ? "第 " + wave + " 波" : "第 " + wave + " / " + WavesTotal + " 波");
        }

        private void UpdateReturn()
        {
            if (returnRing == null)
            {
                BuildMarkers();
                if (returnRing != null)
                {
                    returnRing.SetActive(true);
                    returnRing.transform.localPosition = startPosition + Vector3.up * 60.0f;
                }
            }
            if (returnRing == null)
                return;
            FaceCamera(returnRing);
            float distance = Vector3.Distance(flight.Model.Position, returnRing.transform.localPosition);
            if (returnMarker != null)
                returnMarker.Update(returnRing.transform.localPosition, flight.Model.Position,
                    "返航信标  " + DistanceLabel(distance));
            // Gentle pulse so the zone is easy to spot even at the edge of the view.
            float pulse = 1.0f + Mathf.Sin(Time.time * 2.0f) * 0.06f;
            returnRing.transform.localScale = new Vector3(pulse, pulse, pulse);
            if (distance < 240.0f)
                Finish();
        }

        private static string DistanceLabel(float distance)
        {
            return distance >= 1000.0f ? (distance / 1000.0f).ToString("0.0") + "km" : Mathf.RoundToInt(distance) + "m";
        }

        private void Finish()
        {
            int bonus = Mathf.Max(0, 1200 - Mathf.RoundToInt(elapsed * 1.5f));
            int escortBonus = (escorts != null ? escorts.AliveCount : 0) * 350;
            Score += bonus + escortBonus;
            Medal = Score >= 6500 ? "S" : Score >= 5000 ? "A" : Score >= 3500 ? "B" : "C";
            returnDone = true;
            SetPhase(MissionPhase.Complete);
            if (AudioDirector.Instance != null)
                AudioDirector.Instance.PlayVictory();
            ShowBanner("任务完成 · 评分 " + Medal);
            Completed?.Invoke();
            Debug.Log("DUSK_MISSION_COMPLETE score=" + Score + " medal=" + Medal);
        }

        private void OnPlayerDied()
        {
            if (Phase == MissionPhase.Idle || Phase == MissionPhase.Complete || Phase == MissionPhase.Failed)
                return;
            SetPhase(MissionPhase.Failed);
            if (AudioDirector.Instance != null)
                AudioDirector.Instance.PlayDefeat();
            ShowBanner("战机损毁");
            Failed?.Invoke();
            Debug.Log("DUSK_MISSION_FAILED");
        }

        private void OnBanditDestroyed(EnemyAircraft enemy)
        {
            if (Phase != MissionPhase.Combat)
                return;
            Kills++;
            Score += enemy.ScoreValue;
            if (enemies.AliveCount == 0)
            {
                Score += 250 * Mathf.Max(1, wave);
                waveTimer = endless ? 3.0f : 2.5f;
            }
        }

        private void OnWingmanDown(int index)
        {
            WingmenLost++;
        }

        private void OnTargetHit()
        {
        }

        private void UpdateHud()
        {
            if (Time.time < nextHudUpdate || missionText == null)
                return;
            nextHudUpdate = Time.time + 0.15f;
            string objective;
            switch (Phase)
            {
                case MissionPhase.Waypoints:
                    objective = "飞向航点 " + Mathf.Min(waypointIndex + 1, waypoints.Count) + " / " + waypoints.Count;
                    break;
                case MissionPhase.Recon:
                    float reconDistance = Vector3.Distance(flight.Model.Position, reconPosition);
                    bool reconLow = flight.Model.AltitudeAgl < 260.0f;
                    if (reconDistance >= 320.0f)
                        objective = "飞向青色圆环  " + DistanceLabel(reconDistance) + "  · 高度 <260m";
                    else if (!reconLow)
                        objective = "高度过高 " + Mathf.RoundToInt(flight.Model.AltitudeAgl) + "m  · 降到 260m 以下";
                    else
                        objective = "侦察中 " + Mathf.RoundToInt(Mathf.Clamp01(reconHold / 3.0f) * 100.0f) + "%  · 保持 3 秒";
                    break;
                case MissionPhase.Combat:
                    objective = "击落敌机 · 空域内 " + (enemies != null ? enemies.AliveCount : 0) + " 架" +
                                (endless ? " · 第 " + wave + " 波" : " · 第 " + Mathf.Min(wave, WavesTotal) + " / " + WavesTotal + " 波");
                    break;
                case MissionPhase.Return:
                    float returnDistance = returnRing != null
                        ? Vector3.Distance(flight.Model.Position, returnRing.transform.localPosition)
                        : 0.0f;
                    objective = "返航基地 · 绿色光柱  " + DistanceLabel(returnDistance);
                    break;
                default:
                    objective = string.Empty;
                    break;
            }
            missionText.text = objective;
            if (scoreText != null)
            {
                int minutes = Mathf.FloorToInt(elapsed / 60.0f);
                int seconds = Mathf.FloorToInt(elapsed % 60.0f);
                scoreText.text = "得分 " + Score + "   击落 " + Kills + "   时间 " + minutes + ":" + seconds.ToString("00");
            }
            if (taskText != null)
                taskText.text = BuildTaskList();
        }

        /// <summary>Checklist shown in the HUD (left side) and in the debrief.</summary>
        private string BuildTaskList()
        {
            int doneWave = Mathf.Clamp(wave - (enemies != null && enemies.AliveCount > 0 ? 1 : 0), 0, WavesTotal);
            string reconLine = Mark(reconDone, Phase == MissionPhase.Recon) + " 低空侦察";
            if (!reconDone && Phase == MissionPhase.Recon)
                reconLine += " " + Mathf.RoundToInt(Mathf.Clamp01(reconHold / 3.0f) * 100.0f) + "%";
            return "任务 01 · 暮色巡航\n" +
                   Mark(waypointsDone, Phase == MissionPhase.Waypoints) + " 航点 " + Mathf.Min(waypointIndex, waypoints.Count) + "/" + waypoints.Count + "\n" +
                   reconLine + "\n" +
                   Mark(combatDone, Phase == MissionPhase.Combat) + " 空战 " + Mathf.Min(doneWave, WavesTotal) + "/" + WavesTotal + "\n" +
                   Mark(returnDone, Phase == MissionPhase.Return) + " 返航基地";
        }

        public string ObjectiveSummary()
        {
            return (waypointsDone ? "✓ 航点" : "· 航点") + "\n" +
                   (reconDone ? "✓ 低空侦察" : "· 低空侦察") + "\n" +
                   (combatDone ? "✓ 空战三波" : "· 空战三波") + "\n" +
                   (returnDone ? "✓ 返航" : "· 返航");
        }

        private static string Mark(bool done, bool active)
        {
            return done ? "✓" : active ? "▶" : "○";
        }

        private void ShowBanner(string message)
        {
            if (bannerText == null)
                return;
            bannerText.text = message;
            bannerTimer = 2.6f;
        }

        private void SetPhase(MissionPhase next)
        {
            Phase = next;
            PhaseChanged?.Invoke(next);
            if (waypointMarker != null) waypointMarker.Hide();
            if (reconMarker != null) reconMarker.Hide();
            if (returnMarker != null) returnMarker.Hide();
            if (missionText != null)
                nextHudUpdate = 0.0f;
        }

        private void BuildMarkers()
        {
            if (worldRoot == null)
                return;
            if (waypointRing == null)
                waypointRing = CreateRing("Waypoint", new Color(1.0f, 0.68f, 0.18f), 110.0f);
            if (reconBeacon == null)
                reconBeacon = CreateBeacon("Recon Beacon", new Color(0.2f, 0.9f, 0.9f), 24.0f, 300.0f);
            if (reconZoneRing == null)
                reconZoneRing = CreateGroundRing("Recon Zone Ring", new Color(0.3f, 0.95f, 1.0f), 320.0f);
            if (returnRing == null)
                returnRing = CreateReturnBeacon();
            waypointRing.SetActive(true);
            reconBeacon.SetActive(true);
            reconBeacon.transform.localPosition = reconPosition + Vector3.up * 90.0f;
            if (reconZoneRing != null)
            {
                float ground = environment != null ? Mathf.Max(environment.GroundHeight(reconPosition), 0.0f) : 0.0f;
                reconZoneRing.transform.localPosition = new Vector3(reconPosition.x, ground + 15.0f, reconPosition.z);
                reconZoneRing.SetActive(true);
            }
            returnRing.SetActive(false);
            if (waypointMarker != null) waypointMarker.Hide();
            if (reconMarker != null) reconMarker.Hide();
            if (returnMarker != null) returnMarker.Hide();
        }

        /// <summary>
        /// The return zone is the one objective players kept missing, so it is deliberately huge:
        /// a bright column visible from kilometres away plus a large pulsing ring.
        /// </summary>
        private GameObject CreateReturnBeacon()
        {
            var color = new Color(0.35f, 1.0f, 0.55f);
            var root = new GameObject("Return Beacon");
            root.transform.SetParent(worldRoot, false);

            var column = CreateBeacon("Return Column", color, 180.0f, 1200.0f);
            column.transform.SetParent(root.transform, false);

            var ringObject = CreateRing("Return Ring", color, 260.0f);
            ringObject.transform.SetParent(root.transform, false);
            var inner = CreateRing("Return Ring Inner", new Color(0.7f, 1.0f, 0.8f), 120.0f);
            inner.transform.SetParent(root.transform, false);
            return root;
        }

        private static void FaceCamera(GameObject marker)
        {
            Camera camera = Camera.main;
            if (marker != null && marker.activeSelf && camera != null)
                marker.transform.rotation = Quaternion.LookRotation(marker.transform.position - camera.transform.position, Vector3.up);
        }

        private GameObject CreateRing(string name, Color color, float radius)
        {
            var marker = new GameObject(name);
            marker.transform.SetParent(worldRoot, false);
            var line = marker.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = 49;
            line.widthMultiplier = 5.0f;
            line.sharedMaterial = CombatFxMaterial.Load().Additive;
            line.startColor = color;
            line.endColor = color;
            for (int i = 0; i < 49; i++)
            {
                float angle = i / 48.0f * Mathf.PI * 2.0f;
                line.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0.0f));
            }
            return marker;
        }

        private GameObject reconZoneRing;

        private GameObject CreateGroundRing(string name, Color color, float radius)
        {
            var marker = new GameObject(name);
            marker.transform.SetParent(worldRoot, false);
            var line = marker.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = 49;
            line.widthMultiplier = 8.0f;
            line.sharedMaterial = CombatFxMaterial.Load().Additive;
            line.startColor = color;
            line.endColor = color;
            for (int i = 0; i < 49; i++)
            {
                float angle = i / 48.0f * Mathf.PI * 2.0f;
                line.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, 0.0f, Mathf.Sin(angle) * radius));
            }
            return marker;
        }

        private GameObject CreateBeacon(string name, Color color, float width = 12.0f, float height = 90.0f)
        {
            var marker = new GameObject(name);
            marker.transform.SetParent(worldRoot, false);
            var cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cylinder.name = name + " Column";
            cylinder.transform.SetParent(marker.transform, false);
            cylinder.transform.localScale = new Vector3(width, height * 0.5f, width);
            var renderer = cylinder.GetComponent<Renderer>();
            renderer.sharedMaterial = CombatFxMaterial.Load().Additive;
            var block = new MaterialPropertyBlock();
            block.SetColor(Shader.PropertyToID("_Color"), color);
            renderer.SetPropertyBlock(block);
            Destroy(cylinder.GetComponent<Collider>());
            return marker;
        }
    }
}
