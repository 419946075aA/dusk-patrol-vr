using UnityEngine;
using UnityEngine.XR;

namespace DuskPatrol
{
    /// <summary>
    /// Gaze-guided radar lock. Hold the target near the reticle for a moment to lock; the missile then homes.
    /// The lock box is a world-space overlay drawn at a fixed 15 m depth so it stays comfortable in VR.
    /// </summary>
    public sealed class TargetLockSystem : MonoBehaviour
    {
        private const float LockTime = 1.3f;
        private const float MaxDistance = 1700.0f;
        private const float ConeAngle = 20.0f;
        private const float BreakAngle = 30.0f;
        private const float BreakDistance = 2100.0f;
        private const float HudDepth = 15.0f;

        [SerializeField] private EnemyManager enemies;
        [SerializeField] private FlightController flight;

        private EnemyAircraft tracked;
        private EnemyAircraft manualTarget;
        private LineRenderer lockBox;
        private TextMesh lockText;
        private float progress;
        private float lostTime;
        private bool locked;
        private float nextBeep;

        public EnemyAircraft LockedTarget => locked && tracked != null && tracked.IsAlive ? tracked : null;
        public EnemyAircraft Tracked => tracked;
        public bool IsLocked => LockedTarget != null;
        public float Progress => progress;
        public float TrackedDistance => tracked != null ? Vector3.Distance(flight.Model.Position, tracked.Position) : 0.0f;

        private void Awake()
        {
            if (enemies == null)
                enemies = Rig.Find<EnemyManager>(this);
            if (flight == null)
                flight = Rig.Find<FlightController>(this);
        }

        private void Start()
        {
            Camera camera = flight != null ? flight.GetCamera() : Camera.main;
            if (camera == null)
                return;
            var boxObject = new GameObject("Target Lock Box");
            boxObject.transform.SetParent(camera.transform, false);
            lockBox = boxObject.AddComponent<LineRenderer>();
            lockBox.useWorldSpace = false;
            lockBox.loop = true;
            lockBox.positionCount = 4;
            lockBox.widthMultiplier = 0.006f;
            lockBox.numCapVertices = 2;
            lockBox.sharedMaterial = CombatFxMaterial.Load().Hud;
            lockBox.startColor = new Color(1.0f, 0.8f, 0.15f);
            lockBox.endColor = new Color(1.0f, 0.8f, 0.15f);

            lockText = HudText.Create(boxObject.transform, "Lock Status", new Vector3(0.0f, 0.55f, 0.0f), 0.5f, new Color(1.0f, 0.8f, 0.15f));
            boxObject.SetActive(false);
        }

        private void Update()
        {
            if (Time.timeScale <= 0.0f || flight == null || flight.GetCamera() == null || lockBox == null)
                return;
            float deltaTime = Time.deltaTime;

            if (flight.CycleTargetPressed)
                CycleManualTarget();

            if (manualTarget != null && !manualTarget.IsAlive)
                manualTarget = null;

            EnemyAircraft candidate = manualTarget != null ? manualTarget : FindCandidate();
            if (candidate != tracked)
            {
                if (candidate != null)
                {
                    tracked = candidate;
                    progress = 0.0f;
                    locked = false;
                    lostTime = 0.0f;
                    nextBeep = 0.0f;
                }
                else
                {
                    lostTime += deltaTime;
                    if (lostTime > 0.4f)
                    {
                        tracked = null;
                        progress = 0.0f;
                        locked = false;
                    }
                }
            }
            else
            {
                lostTime = 0.0f;
            }

            if (tracked == null || !tracked.IsAlive)
            {
                ClearLock();
                return;
            }

            float distance = Vector3.Distance(flight.Model.Position, tracked.Position);
            float angle = Vector3.Angle(flight.Basis.Forward, tracked.Position - flight.Model.Position);
            bool inEnvelope = distance < BreakDistance && (angle < BreakAngle || manualTarget != null && distance < MaxDistance);
            if (!inEnvelope)
            {
                lostTime += deltaTime;
                if (lostTime > 0.45f)
                {
                    manualTarget = null;
                    ClearLock();
                    return;
                }
            }
            else if (!locked)
            {
                float rate = manualTarget != null ? 1.35f : 1.0f;
                progress = Mathf.Min(1.0f, progress + deltaTime * rate / LockTime);
                if (AudioDirector.Instance != null && Time.unscaledTime >= nextBeep)
                {
                    nextBeep = Time.unscaledTime + 0.18f;
                    AudioDirector.Instance.PlayLockProgress();
                }
                if (progress >= 1.0f)
                {
                    locked = true;
                    if (AudioDirector.Instance != null)
                        AudioDirector.Instance.PlayLockConfirm();
                    if (flight != null)
                    {
                        flight.Haptic(XRNode.RightHand, 0.35f, 0.08f);
                        flight.Haptic(XRNode.LeftHand, 0.35f, 0.08f);
                    }
                    Debug.Log("DUSK_LOCK_CONFIRM " + tracked.DisplayName);
                }
            }
            UpdateVisual();
        }

        public void NotifyMissileFired()
        {
            if (tracked != null)
                Debug.Log("DUSK_LOCK_FIRE " + tracked.DisplayName + " locked=" + IsLocked);
        }

        private void CycleManualTarget()
        {
            if (enemies == null)
                return;
            int count = enemies.Enemies.Count;
            int currentIndex = tracked != null ? enemies.IndexOf(tracked) : -1;
            for (int step = 1; step <= count; step++)
            {
                int index = ((currentIndex + step) % count + count) % count;
                EnemyAircraft candidate = enemies.Enemies[index];
                if (candidate == null || !candidate.IsAlive)
                    continue;
                if (Vector3.Distance(flight.Model.Position, candidate.Position) > MaxDistance * 1.6f)
                    continue;
                manualTarget = candidate;
                tracked = null;
                progress = 0.0f;
                locked = false;
                if (AudioDirector.Instance != null)
                    AudioDirector.Instance.PlayClick();
                return;
            }
        }

        private EnemyAircraft FindCandidate()
        {
            if (enemies == null)
                return null;
            Camera camera = flight.GetCamera();
            Vector3 origin = camera.transform.position + flight.Model.Position;
            Vector3 direction = camera.transform.forward;
            return enemies.FindCandidate(origin, direction, ConeAngle, MaxDistance);
        }

        private void UpdateVisual()
        {
            Camera camera = flight.GetCamera();
            Vector3 renderedTarget = tracked.Position - flight.Model.Position;
            Vector3 local = camera.transform.InverseTransformPoint(renderedTarget);
            if (local.z <= 0.5f)
            {
                lockBox.gameObject.SetActive(false);
                return;
            }
            float x = local.x / local.z * HudDepth;
            float y = local.y / local.z * HudDepth;
            lockBox.transform.localPosition = new Vector3(x, y, HudDepth);
            lockBox.gameObject.SetActive(true);

            float distance = TrackedDistance;
            float half = Mathf.Clamp(Mathf.Atan2(1.1f, distance) * HudDepth, 0.22f, 0.75f);
            lockBox.SetPosition(0, new Vector3(-half, -half, 0.0f));
            lockBox.SetPosition(1, new Vector3(-half, half, 0.0f));
            lockBox.SetPosition(2, new Vector3(half, half, 0.0f));
            lockBox.SetPosition(3, new Vector3(half, -half, 0.0f));

            Color color = locked ? new Color(1.0f, 0.16f, 0.1f) : new Color(1.0f, 0.82f, 0.15f);
            lockBox.startColor = color;
            lockBox.endColor = color;
            lockText.color = color;
            lockText.text = (locked ? "已锁定  " : Mathf.RoundToInt(progress * 100.0f) + "%  ") + Mathf.RoundToInt(distance) + "m";
        }

        private void ClearLock()
        {
            tracked = null;
            manualTarget = null;
            locked = false;
            progress = 0.0f;
            lostTime = 0.0f;
            nextBeep = 0.0f;
            if (lockBox != null)
                lockBox.gameObject.SetActive(false);
        }
    }
}
