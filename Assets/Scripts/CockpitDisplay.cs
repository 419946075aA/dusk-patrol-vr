using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace DuskPatrol
{
    /// <summary>
    /// Cockpit instruments: HUD symbology, an artificial horizon, a real contact radar, engine dials,
    /// fuel/hull bars, missile rack and damage feedback. Everything is built from primitives at runtime.
    /// </summary>
    public sealed class CockpitDisplay : MonoBehaviour
    {
        private sealed class Dial
        {
            public RectTransform Needle;
            public Text Value;
            public float Maximum;
        }

        [SerializeField] private FlightController flight;

        private Font font;
        private Sprite ringSprite;
        private Text speedText;
        private Text altitudeText;
        private Text headingText;
        private Text fuelText;
        private Text warningText;
        private Text radarText;
        private Text hsiText;
        private Text ammoText;
        private Text targetText;
        private RectTransform pitchContainer;
        private RectTransform adiContainer;
        private RectTransform hsiNeedle;
        private RectTransform radarSweep;
        private RectTransform fuelFill;
        private RectTransform hullFill;
        private RectTransform reloadFill;
        private Image damageOverlay;
        private Dial rpmDial;
        private Dial egtDial;
        private float nextUpdate;
        private float damageFlash;
        private MissileSystem missiles;
        private TargetLockSystem targetLock;
        private EnemyManager enemies;
        private EscortManager escorts;
        private readonly Image[] contacts = new Image[8];
        private readonly Image[] wingmanBlips = new Image[2];
        private CockpitLamps lamps;
        private Canvas hudCanvas;
        private Canvas dashCanvas;
        private GameObject shellRoot;
        private TextMesh chaseHud;
        private GameObject chaseBacking;
        private LineRenderer reticle;
        private Transform reticleTransform;
        private float reticleKick;
        private float reticlePhase;
        private GameObject curtain;
        private MeshRenderer curtainRenderer;
        private TextMesh curtainText;
        private TextMesh curtainTitle;
        private TextMesh curtainSubtitle;
        private MaterialPropertyBlock lampBlock;

        /// <summary>True while the entrance sequence is on screen; menus stay hidden until it ends.</summary>
        public static bool IntroVisible { get; private set; }

        private static readonly Color Green = new Color(0.55f, 1.0f, 0.84f);
        private static readonly Color Dim = new Color(0.35f, 0.66f, 0.56f);
        private static readonly Color Amber = new Color(1.0f, 0.75f, 0.47f);
        private static readonly Color Panel = new Color(0.035f, 0.065f, 0.09f, 0.88f);

        private void Awake()
        {
            if (flight == null)
                flight = Rig.Find<FlightController>(this);
            missiles = Rig.Find<MissileSystem>(this);
            targetLock = Rig.Find<TargetLockSystem>(this);
            enemies = Rig.Find<EnemyManager>(this);
            escorts = Rig.Find<EscortManager>(this);
        }

        private void Start()
        {
            font = HudText.Font;
            ringSprite = CreateRingSprite();
            lampBlock = new MaterialPropertyBlock();
            BuildHud();
            BuildDash();
            BuildGazeReticle();
            lamps = CockpitShell.Build(transform);
            shellRoot = lamps.Root;
            BuildChaseHud();
            BuildLoadingCurtain();
            StartCoroutine(IntroSequence());
            if (flight != null)
                flight.HealthChanged += OnHealthChanged;
            if (missiles != null)
                missiles.Fired += OnMissileFired;
        }

        private void OnMissileFired()
        {
            reticleKick = 1.0f;
        }

        private void OnDestroy()
        {
            if (flight != null)
                flight.HealthChanged -= OnHealthChanged;
            if (missiles != null)
                missiles.Fired -= OnMissileFired;
        }

        private void OnHealthChanged(int current, int delta)
        {
            if (delta < 0)
                damageFlash = Mathf.Clamp01(damageFlash + 0.65f);
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (damageFlash > 0.0f)
            {
                damageFlash = Mathf.Max(0.0f, damageFlash - deltaTime * 1.6f);
                if (damageOverlay != null)
                {
                    Color color = damageOverlay.color;
                    color.a = damageFlash * 0.5f;
                    damageOverlay.color = color;
                }
            }
            if (radarSweep != null)
                radarSweep.localRotation = Quaternion.Euler(0.0f, 0.0f, -Time.time * 85.0f);
            UpdateLamps();
            UpdateReticle();
            UpdateViewMode();

            if (Time.time < nextUpdate || flight == null)
                return;
            nextUpdate = Time.time + 0.05f;
            FlightModel model = flight.Model;
            float heading = model.HeadingDegrees;
            speedText.text = Mathf.RoundToInt(model.Speed) + " KT";
            altitudeText.text = Mathf.RoundToInt(model.Position.y) + " M";
            headingText.text = "HDG " + Mathf.RoundToInt(heading) + "°";
            fuelText.text = "FUEL " + Mathf.RoundToInt(model.Fuel * 100.0f) + "%";
            warningText.text = model.HitFloor ? "PULL UP" : flight.Health < 35 ? "HULL CRITICAL" : model.BoostLevel > 0.3f ? "AFTERBURNER" : model.AltitudeAgl < 60.0f ? "LOW ALTITUDE" : string.Empty;
            warningText.color = model.HitFloor || flight.Health < 35 ? new Color(1.0f, 0.35f, 0.25f) : Amber;
            pitchContainer.localRotation = Quaternion.Euler(0.0f, 0.0f, -model.Roll * Mathf.Rad2Deg);
            pitchContainer.anchoredPosition = new Vector2(0.0f, model.Pitch * 75.0f);
            adiContainer.localRotation = Quaternion.Euler(0.0f, 0.0f, -model.Roll * Mathf.Rad2Deg);
            adiContainer.anchoredPosition = new Vector2(0.0f, model.Pitch * 80.0f);
            hsiNeedle.localRotation = Quaternion.Euler(0.0f, 0.0f, -heading);
            hsiText.text = "HSI " + Mathf.RoundToInt(heading) + "°";
            SetDial(rpmDial, Mathf.Min(101.0f, 62.0f + model.Speed / 10.0f + model.BoostLevel * 28.0f), "");
            SetDial(egtDial, Mathf.Min(940.0f, 420.0f + model.Speed * 1.1f + model.BoostLevel * 260.0f), "");
            fuelFill.sizeDelta = new Vector2(18.0f, 96.0f * model.Fuel);
            fuelFill.anchoredPosition = new Vector2(0.0f, -48.0f + 48.0f * model.Fuel);
            fuelFill.GetComponent<Image>().color = model.Fuel > 0.55f ? Green : model.Fuel > 0.22f ? Amber : new Color(1.0f, 0.35f, 0.25f);
            hullFill.sizeDelta = new Vector2(18.0f, 96.0f * flight.Health01);
            hullFill.anchoredPosition = new Vector2(0.0f, -48.0f + 48.0f * flight.Health01);
            hullFill.GetComponent<Image>().color = flight.Health01 > 0.5f ? Green : flight.Health01 > 0.25f ? Amber : new Color(1.0f, 0.3f, 0.22f);

            if (missiles != null)
            {
                ammoText.text = "MSL " + missiles.Ammo + " / " + missiles.MaxAmmo;
                reloadFill.sizeDelta = new Vector2(78.0f * missiles.ReloadProgress, 4.0f);
            }
            if (chaseHud != null && flight.View == ViewMode.Chase)
            {
                chaseHud.text = Mathf.RoundToInt(model.Speed) + " KT    " + Mathf.RoundToInt(model.Position.y) + " M    HULL " +
                                flight.Health + "%    MSL " + (missiles != null ? missiles.Ammo : 0) + "/4";
            }
            if (targetLock != null)
            {
                EnemyAircraft locked = targetLock.LockedTarget;
                targetText.text = locked != null
                    ? "LOCK " + locked.DisplayName + "  " + Mathf.RoundToInt(targetLock.TrackedDistance) + "m"
                    : targetLock.Tracked != null ? "TRACK  " + Mathf.RoundToInt(targetLock.Progress * 100.0f) + "%" : "NO TARGET";
                targetText.color = locked != null ? new Color(1.0f, 0.3f, 0.2f) : Dim;
            }
            UpdateRadar(model);
        }

        private void UpdateRadar(FlightModel model)
        {
            const float radius = 60.0f;
            const float range = 2200.0f;
            FlightBasis basis = model.GetBasis();
            Vector3 origin = model.Position;
            int shown = 0;
            if (enemies != null)
            {
                for (int i = 0; i < contacts.Length; i++)
                {
                    EnemyAircraft enemy = i < enemies.Enemies.Count ? enemies.Enemies[i] : null;
                    if (enemy == null || !enemy.IsAlive)
                    {
                        contacts[i].enabled = false;
                        continue;
                    }
                    Vector3 relative = enemy.Position - origin;
                    Vector2 plot = new Vector2(Vector3.Dot(relative, basis.Right), Vector3.Dot(relative, basis.Forward)) / range * radius;
                    if (plot.magnitude > radius)
                    {
                        plot = plot.normalized * radius;
                        contacts[i].color = new Color(1.0f, 0.55f, 0.15f);
                    }
                    else
                    {
                        contacts[i].color = enemy.Class == BanditClass.Ace ? new Color(1.0f, 0.25f, 0.55f) : new Color(1.0f, 0.3f, 0.22f);
                    }
                    contacts[i].rectTransform.anchoredPosition = plot;
                    contacts[i].enabled = true;
                    shown++;
                }
            }
            for (int i = 0; i < wingmanBlips.Length; i++)
            {
                bool alive = escorts != null && escorts.IsWingmanAlive(i);
                wingmanBlips[i].enabled = alive;
                if (!alive)
                    continue;
                Vector3 relative = escorts.GetWingmanPosition(i) - origin;
                Vector2 plot = new Vector2(Vector3.Dot(relative, basis.Right), Vector3.Dot(relative, basis.Forward)) / range * radius;
                if (plot.magnitude > radius)
                    plot = plot.normalized * radius;
                wingmanBlips[i].rectTransform.anchoredPosition = plot;
            }
            if (radarText != null)
                radarText.text = shown > 0 ? "RDR " + shown + "  " + Mathf.RoundToInt(range / 1000.0f) + "KM" : "RDR CLEAR";
        }

        private void BuildHud()
        {
            hudCanvas = CreateCanvas("HUD Symbology", new Vector3(0.0f, 2.15f, 7.0f), new Vector2(700.0f, 320.0f));
            Transform root = hudCanvas.transform;
            speedText = AddText(root, "Speed", "165 KT", 28, Green, new Vector2(-250.0f, 0.0f), new Vector2(140.0f, 44.0f));
            altitudeText = AddText(root, "Altitude", "400 M", 28, Green, new Vector2(250.0f, 0.0f), new Vector2(140.0f, 44.0f));
            headingText = AddText(root, "Heading", "HDG 0°", 18, Dim, new Vector2(0.0f, 130.0f), new Vector2(220.0f, 30.0f));
            fuelText = AddText(root, "Fuel", "FUEL 100%", 18, Dim, new Vector2(-150.0f, -132.0f), new Vector2(220.0f, 30.0f));
            ammoText = AddText(root, "Ammo", "MSL 4 / 4", 18, Amber, new Vector2(150.0f, -132.0f), new Vector2(220.0f, 30.0f));
            warningText = AddText(root, "Warning", "", 20, Amber, new Vector2(0.0f, -82.0f), new Vector2(320.0f, 34.0f));
            targetText = AddText(root, "Target", "NO TARGET", 17, Dim, new Vector2(0.0f, 92.0f), new Vector2(360.0f, 28.0f));
            pitchContainer = AddRect(root, "Pitch Ladder", Vector2.zero, new Vector2(280.0f, 280.0f));
            for (int angle = -40; angle <= 40; angle += 20)
            {
                float y = -angle * 0.75f;
                AddImage(pitchContainer, "Pitch Left", new Color(0.55f, 1.0f, 0.84f, 0.8f), new Vector2(-78.0f, y), new Vector2(96.0f, 1.5f));
                AddImage(pitchContainer, "Pitch Right", new Color(0.55f, 1.0f, 0.84f, 0.8f), new Vector2(78.0f, y), new Vector2(96.0f, 1.5f));
            }
            reloadFill = AddRect(root, "Reload Bar", new Vector2(150.0f, -150.0f), new Vector2(78.0f, 4.0f));
            var reloadImage = reloadFill.gameObject.AddComponent<Image>();
            reloadImage.color = new Color(0.2f, 0.5f, 0.6f, 0.9f);
            reloadImage.raycastTarget = false;
            reloadFill.pivot = new Vector2(0.0f, 0.5f);
        }

        private void BuildDash()
        {
            dashCanvas = CreateCanvas("Instrument Panel", new Vector3(0.0f, 1.45f, 6.4f), new Vector2(1000.0f, 170.0f));
            Transform root = dashCanvas.transform;
            AddImage(root, "Panel Background", Panel, Vector2.zero, new Vector2(1000.0f, 170.0f));
            damageOverlay = AddImage(root, "Damage Overlay", new Color(0.55f, 0.02f, 0.02f, 0.0f), Vector2.zero, new Vector2(1000.0f, 170.0f));
            BuildRadar(root, new Vector2(-420.0f, 4.0f));
            BuildAdi(root, new Vector2(-235.0f, 4.0f));
            BuildHsi(root, new Vector2(-50.0f, 4.0f));
            rpmDial = CreateDial(root, "RPM", new Vector2(110.0f, 8.0f), 48.0f, 110.0f, Green);
            egtDial = CreateDial(root, "EGT", new Vector2(245.0f, 8.0f), 48.0f, 1000.0f, Amber);
            BuildFuel(root, new Vector2(340.0f, 0.0f));
            BuildHull(root, new Vector2(400.0f, 0.0f));
            AddText(root, "Ready", "RDY", 16, Green, new Vector2(470.0f, 45.0f), new Vector2(70.0f, 28.0f));
            AddText(root, "Master Arm", "ARM", 16, Amber, new Vector2(470.0f, -45.0f), new Vector2(70.0f, 28.0f));
        }

        private void BuildRadar(Transform parent, Vector2 position)
        {
            var root = AddRect(parent, "Radar", position, new Vector2(140.0f, 150.0f));
            AddImage(root, "Radar Outer", Color.white, Vector2.zero, new Vector2(120.0f, 120.0f), ringSprite);
            AddImage(root, "Radar Middle", new Color(1, 1, 1, 0.5f), Vector2.zero, new Vector2(80.0f, 80.0f), ringSprite);
            AddImage(root, "Radar Inner", new Color(1, 1, 1, 0.5f), Vector2.zero, new Vector2(40.0f, 40.0f), ringSprite);
            AddImage(root, "Radar X", Dim, Vector2.zero, new Vector2(120.0f, 1.0f));
            AddImage(root, "Radar Y", Dim, Vector2.zero, new Vector2(1.0f, 120.0f));
            radarSweep = AddImage(root, "Radar Sweep", new Color(0.55f, 1.0f, 0.84f, 0.7f), new Vector2(0.0f, 30.0f), new Vector2(1.5f, 60.0f)).rectTransform;
            for (int i = 0; i < contacts.Length; i++)
            {
                contacts[i] = AddImage(root, "Contact " + i, new Color(1.0f, 0.3f, 0.22f), Vector2.zero, new Vector2(5.0f, 5.0f));
                contacts[i].enabled = false;
            }
            for (int i = 0; i < wingmanBlips.Length; i++)
            {
                wingmanBlips[i] = AddImage(root, "Wingman " + i, new Color(0.35f, 0.85f, 1.0f), Vector2.zero, new Vector2(5.0f, 5.0f));
                wingmanBlips[i].enabled = false;
            }
            radarText = AddText(root, "Radar Label", "RDR", 13, Dim, new Vector2(0.0f, -72.0f), new Vector2(140.0f, 24.0f));
        }

        private void BuildAdi(Transform parent, Vector2 position)
        {
            var root = AddRect(parent, "ADI", position, new Vector2(140.0f, 150.0f));
            var frame = AddImage(root, "ADI Frame", Color.white, Vector2.zero, new Vector2(124.0f, 124.0f), ringSprite);
            var mask = frame.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;
            adiContainer = AddRect(frame.transform, "ADI Moving", Vector2.zero, new Vector2(180.0f, 180.0f));
            AddImage(adiContainer, "Sky", new Color(0.18f, 0.44f, 0.62f), new Vector2(0.0f, 45.0f), new Vector2(180.0f, 90.0f));
            AddImage(adiContainer, "Ground", new Color(0.48f, 0.35f, 0.21f), new Vector2(0.0f, -45.0f), new Vector2(180.0f, 90.0f));
            AddImage(adiContainer, "Horizon", Color.white, Vector2.zero, new Vector2(180.0f, 2.0f));
            AddImage(root, "Aircraft Left", Amber, new Vector2(-24.0f, 0.0f), new Vector2(36.0f, 2.0f));
            AddImage(root, "Aircraft Right", Amber, new Vector2(24.0f, 0.0f), new Vector2(36.0f, 2.0f));
            AddText(root, "ADI Label", "ADI", 13, Dim, new Vector2(0.0f, -72.0f), new Vector2(140.0f, 24.0f));
        }

        private void BuildHsi(Transform parent, Vector2 position)
        {
            var root = AddRect(parent, "HSI", position, new Vector2(140.0f, 150.0f));
            AddImage(root, "HSI Ring", Color.white, Vector2.zero, new Vector2(124.0f, 124.0f), ringSprite);
            AddText(root, "North", "N", 18, Amber, new Vector2(0.0f, 48.0f), new Vector2(30.0f, 26.0f));
            AddText(root, "South", "S", 16, Dim, new Vector2(0.0f, -48.0f), new Vector2(30.0f, 26.0f));
            AddText(root, "East", "E", 16, Dim, new Vector2(48.0f, 0.0f), new Vector2(30.0f, 26.0f));
            AddText(root, "West", "W", 16, Dim, new Vector2(-48.0f, 0.0f), new Vector2(30.0f, 26.0f));
            hsiNeedle = AddImage(root, "HSI Needle", Green, new Vector2(0.0f, 24.0f), new Vector2(2.0f, 48.0f)).rectTransform;
            hsiText = AddText(root, "HSI Label", "HSI 0°", 13, Dim, new Vector2(0.0f, -72.0f), new Vector2(140.0f, 24.0f));
        }

        private Dial CreateDial(Transform parent, string name, Vector2 position, float radius, float maximum, Color color)
        {
            var root = AddRect(parent, name, position, new Vector2(130.0f, 150.0f));
            AddImage(root, "Dial Ring", Color.white, Vector2.zero, new Vector2(radius * 2.0f, radius * 2.0f), ringSprite);
            var needle = AddImage(root, "Dial Needle", color, new Vector2(0.0f, radius * 0.35f), new Vector2(2.5f, radius * 0.7f)).rectTransform;
            AddText(root, "Dial Label", name, 13, Dim, new Vector2(0.0f, -radius - 14.0f), new Vector2(120.0f, 24.0f));
            var value = AddText(root, "Dial Value", "0", 15, color, new Vector2(0.0f, -radius - 34.0f), new Vector2(120.0f, 24.0f));
            return new Dial { Needle = needle, Value = value, Maximum = maximum };
        }

        private void BuildFuel(Transform parent, Vector2 position)
        {
            var root = AddRect(parent, "Fuel", position, new Vector2(70.0f, 160.0f));
            AddImage(root, "Fuel Background", new Color(0.02f, 0.03f, 0.04f), Vector2.zero, new Vector2(22.0f, 100.0f));
            fuelFill = AddImage(root, "Fuel Fill", Green, Vector2.zero, new Vector2(18.0f, 96.0f)).rectTransform;
            AddText(root, "Fuel Label", "FUEL", 12, Dim, new Vector2(0.0f, 62.0f), new Vector2(80.0f, 24.0f));
        }

        private void BuildHull(Transform parent, Vector2 position)
        {
            var root = AddRect(parent, "Hull", position, new Vector2(70.0f, 160.0f));
            AddImage(root, "Hull Background", new Color(0.02f, 0.03f, 0.04f), Vector2.zero, new Vector2(22.0f, 100.0f));
            hullFill = AddImage(root, "Hull Fill", Green, Vector2.zero, new Vector2(18.0f, 96.0f)).rectTransform;
            AddText(root, "Hull Label", "HULL", 12, Dim, new Vector2(0.0f, 62.0f), new Vector2(80.0f, 24.0f));
        }

        private void SetDial(Dial dial, float value, string suffix)
        {
            float normalized = Mathf.Clamp01(value / dial.Maximum);
            dial.Needle.localRotation = Quaternion.Euler(0.0f, 0.0f, 220.0f - normalized * 260.0f);
            dial.Value.text = Mathf.RoundToInt(value) + suffix;
        }

        private void BuildGazeReticle()
        {
            Camera camera = flight != null ? flight.GetCamera() : Camera.main;
            if (camera == null)
                return;
            var reticleObject = new GameObject("Aim Reticle");
            reticleObject.transform.SetParent(camera.transform, false);
            reticleObject.transform.localPosition = new Vector3(0.0f, 0.0f, 20.0f);
            var line = reticleObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = 25;
            line.widthMultiplier = 0.015f;
            line.numCapVertices = 2;
            line.sharedMaterial = CombatFxMaterial.Load().Hud;
            line.startColor = Green;
            line.endColor = Green;
            for (int i = 0; i < 25; i++)
            {
                float angle = i / 24.0f * Mathf.PI * 2.0f;
                line.SetPosition(i, new Vector3(Mathf.Cos(angle) * 0.2f, Mathf.Sin(angle) * 0.2f, 0.0f));
            }
            reticle = line;
            reticleTransform = reticleObject.transform;
            var center = new GameObject("Reticle Dot");
            center.transform.SetParent(camera.transform, false);
            center.transform.localPosition = new Vector3(0.0f, 0.0f, 20.0f);
            var dot = center.AddComponent<LineRenderer>();
            dot.useWorldSpace = false;
            dot.loop = true;
            dot.positionCount = 9;
            dot.widthMultiplier = 0.012f;
            dot.sharedMaterial = CombatFxMaterial.Load().Hud;
            dot.startColor = Green;
            dot.endColor = Green;
            for (int i = 0; i < 9; i++)
            {
                float angle = i / 8.0f * Mathf.PI * 2.0f;
                dot.SetPosition(i, new Vector3(Mathf.Cos(angle) * 0.03f, Mathf.Sin(angle) * 0.03f, 0.0f));
            }
        }

        private void UpdateLamps()
        {
            if (lamps == null)
                return;
            float t = Time.time;
            bool caution = flight != null && flight.Health < 35;
            bool lowFuel = flight != null && flight.Model.Fuel < 0.25f;
            bool acquiring = targetLock != null && targetLock.Tracked != null;
            bool locked = targetLock != null && targetLock.IsLocked;
            Color cautionColor = caution
                ? new Color(1.0f, 0.18f, 0.1f, 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(t * 7.0f)))
                : lowFuel
                    ? new Color(1.0f, 0.7f, 0.1f, 0.35f + 0.35f * Mathf.Abs(Mathf.Sin(t * 3.0f)))
                    : new Color(0.3f, 0.2f, 0.16f, 0.12f);
            Color lockColor = locked
                ? new Color(0.2f, 1.0f, 0.45f, 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(t * 9.0f)))
                : acquiring
                    ? new Color(1.0f, 0.85f, 0.2f, 0.55f)
                    : new Color(0.2f, 0.25f, 0.22f, 0.1f);
            Color sysColor = flight != null && flight.BoostActive
                ? new Color(0.4f, 0.9f, 1.0f, 0.85f)
                : new Color(0.3f, 0.6f, 0.5f, 0.25f);
            SetLamp(lamps.Caution, cautionColor);
            SetLamp(lamps.Lock, lockColor);
            SetLamp(lamps.Sys, sysColor);
        }

        private void SetLamp(MeshRenderer renderer, Color color)
        {
            if (renderer == null || lampBlock == null)
                return;
            lampBlock.SetColor(Shader.PropertyToID("_Color"), color);
            renderer.SetPropertyBlock(lampBlock);
        }

        private void UpdateReticle()
        {
            if (reticle == null || reticleTransform == null || flight == null)
                return;
            bool locked = targetLock != null && targetLock.IsLocked;
            bool critical = flight.Health < 35;
            float pulse = locked ? 0.06f * Mathf.Sin(Time.time * 9.0f) : 0.0f;
            if (critical)
                pulse += 0.05f * Mathf.Sin(Time.time * 15.0f);
            reticleKick = Mathf.Max(0.0f, reticleKick - Time.deltaTime * 4.0f);
            float scale = 1.0f + pulse + reticleKick * 0.45f;
            reticleTransform.localScale = new Vector3(scale, scale, 1.0f);
            Color color = critical ? new Color(1.0f, 0.32f, 0.25f) : locked ? new Color(1.0f, 0.45f, 0.2f) : Green;
            reticle.startColor = color;
            reticle.endColor = color;
        }

        private void BuildChaseHud()
        {
            Camera camera = flight != null ? flight.GetCamera() : Camera.main;
            if (camera == null)
                return;
            chaseBacking = HudText.CreateBacking(camera.transform, "Chase Status Backing", new Vector3(0.0f, -4.6f, 20.06f), 12.0f, 0.8f, 0.18f);
            chaseHud = HudText.Create(camera.transform, "Chase Status", new Vector3(0.0f, -4.6f, 20.0f), 0.5f, new Color(0.75f, 0.95f, 1.0f));
            chaseHud.text = string.Empty;
            chaseHud.gameObject.SetActive(false);
            chaseBacking.SetActive(false);
        }

        private void UpdateViewMode()
        {
            if (flight == null)
                return;
            bool cockpit = flight.View == ViewMode.Cockpit;
            if (hudCanvas != null && hudCanvas.gameObject.activeSelf != cockpit)
                hudCanvas.gameObject.SetActive(cockpit);
            if (dashCanvas != null && dashCanvas.gameObject.activeSelf != cockpit)
                dashCanvas.gameObject.SetActive(cockpit);
            if (shellRoot != null && shellRoot.activeSelf != cockpit)
                shellRoot.SetActive(cockpit);
            bool chase = !cockpit;
            if (chaseHud != null && chaseHud.gameObject.activeSelf != chase)
                chaseHud.gameObject.SetActive(chase);
            if (chaseBacking != null && chaseBacking.activeSelf != chase)
                chaseBacking.SetActive(chase);
        }

        private void BuildLoadingCurtain()
        {
            Camera camera = flight != null ? flight.GetCamera() : Camera.main;
            if (camera == null)
                return;
            curtain = new GameObject("Loading Curtain");
            curtain.transform.SetParent(camera.transform, false);
            curtain.transform.localPosition = new Vector3(0.0f, 0.0f, 2.0f);
            var mesh = new Mesh { name = "Curtain Quad" };
            mesh.vertices = new[]
            {
                new Vector3(-4.0f, -4.0f, 0.0f), new Vector3(4.0f, -4.0f, 0.0f),
                new Vector3(4.0f, 4.0f, 0.0f), new Vector3(-4.0f, 4.0f, 0.0f)
            };
            mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            curtain.AddComponent<MeshFilter>().sharedMesh = mesh;
            curtainRenderer = curtain.AddComponent<MeshRenderer>();
            curtainRenderer.sharedMaterial = CombatFxMaterial.Load().Alpha;
            curtainRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            curtainRenderer.receiveShadows = false;
            SetCurtainAlpha(1.0f);

            curtainText = HudText.Create(curtain.transform, "Loading Text", new Vector3(0.0f, -0.38f, -0.03f), 0.075f, new Color(0.75f, 0.88f, 1.0f));
            curtainText.text = "正在生成世界…";
            curtainTitle = HudText.Create(curtain.transform, "Intro Title", new Vector3(0.0f, 0.56f, -0.03f), 0.26f, new Color(0.45f, 0.95f, 1.0f));
            curtainTitle.text = "暮 色 巡 航";
            curtainSubtitle = HudText.Create(curtain.transform, "Intro Subtitle", new Vector3(0.0f, 0.34f, -0.03f), 0.075f, new Color(0.55f, 0.68f, 0.78f));
            curtainSubtitle.text = "DUSK PATROL VR   //   先锋中队";
            IntroVisible = true;
        }

        /// <summary>
        /// Gradual entrance instead of a flat splash: the world fades in, the engine sound starts,
        /// then an in-cockpit "systems online" checklist ticks over before the view clears.
        /// (Guidance: fade audio before visuals, never cut straight into a 3D scene.)
        /// </summary>
        private IEnumerator IntroSequence()
        {
            WorldEnvironment environment = Rig.Find<WorldEnvironment>(this);
            float waitStart = Time.unscaledTime;
            while (environment != null && !environment.Ready && Time.unscaledTime - waitStart < 40.0f)
            {
                int dots = Mathf.FloorToInt((Time.unscaledTime - waitStart) * 2.0f) % 4;
                curtainText.text = "正在生成世界" + new string('.', dots);
                yield return null;
            }
            if (AudioDirector.Instance != null)
                AudioDirector.Instance.PlayIntro();

            string status = "飞行系统启动";
            string[] lines =
            {
                "地形与云层   ✓",
                "飞行控制     ✓",
                "雷达与武器   ✓",
                "僚机链路     ✓"
            };
            for (int i = 0; i < lines.Length; i++)
            {
                string body = string.Empty;
                for (int k = 0; k <= i; k++)
                    body += "\n" + lines[k];
                curtainText.text = status + body + (i < lines.Length - 1 ? "\n· · ·" : "\n\n准备起飞");
                yield return new WaitForSecondsRealtime(0.28f);
            }
            yield return new WaitForSecondsRealtime(0.6f);

            float alpha = 1.0f;
            while (alpha > 0.0f)
            {
                alpha -= Time.unscaledDeltaTime / 1.2f;
                SetCurtainAlpha(Mathf.Max(0.0f, alpha));
                yield return null;
            }
            if (curtain != null)
                curtain.SetActive(false);
            IntroVisible = false;
        }

        private void SetCurtainAlpha(float alpha)
        {
            if (curtainRenderer == null)
                return;
            var block = new MaterialPropertyBlock();
            block.SetColor(Shader.PropertyToID("_Color"), new Color(0.02f, 0.03f, 0.05f, alpha));
            curtainRenderer.SetPropertyBlock(block);
            SetTextAlpha(curtainText, alpha);
            SetTextAlpha(curtainSubtitle, alpha);
            // The title stays readable a little longer than the rest of the curtain.
            SetTextAlpha(curtainTitle, Mathf.Clamp01(alpha * 1.15f));
        }

        private static void SetTextAlpha(TextMesh text, float alpha)
        {
            if (text == null)
                return;
            Color color = text.color;
            color.a = alpha;
            text.color = color;
        }

        private Canvas CreateCanvas(string name, Vector3 position, Vector2 size)
        {
            var gameObject = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            gameObject.transform.SetParent(transform, false);
            gameObject.transform.localPosition = position;
            gameObject.transform.localRotation = Quaternion.identity;
            gameObject.transform.localScale = Vector3.one * 0.001f;
            var rect = (RectTransform)gameObject.transform;
            rect.sizeDelta = size;
            var canvas = gameObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            return canvas;
        }

        private RectTransform AddRect(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var gameObject = new GameObject(name, typeof(RectTransform));
            gameObject.transform.SetParent(parent, false);
            var rect = (RectTransform)gameObject.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private Image AddImage(Transform parent, string name, Color color, Vector2 position, Vector2 size, Sprite sprite = null)
        {
            var rect = AddRect(parent, name, position, size);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }

        private Text AddText(Transform parent, string name, string value, int fontSize, Color color, Vector2 position, Vector2 size)
        {
            var rect = AddRect(parent, name, position, size);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = fontSize;
            text.text = value;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            return text;
        }

        private static Sprite CreateRingSprite()
        {
            const int size = 64;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size * 0.5f, size * 0.5f)) / (size * 0.5f);
                    bool edge = distance > 0.92f && distance < 1.0f;
                    pixels[y * size + x] = edge ? Color.white : new Color(1, 1, 1, 0);
                }
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.SetPixels(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }
    }
}
