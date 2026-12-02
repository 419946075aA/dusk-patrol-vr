using System;
using UnityEngine;
using UnityEngine.XR;
using Unity.XR.CoreUtils;

namespace DuskPatrol
{
    public enum ViewMode
    {
        Cockpit,
        Chase
    }

    /// <summary>
    /// Reads the XR controllers, drives the flight model and keeps the render roots in sync.
    /// Render convention: every gameplay position is a *virtual world* coordinate. The "World Objects"
    /// root is parked at -Position so the sky shader can render the terrain from the virtual position.
    /// </summary>
    public sealed class FlightController : MonoBehaviour
    {
        [SerializeField] private WorldEnvironment environment;
        [SerializeField] private XROrigin xrOrigin;
        [SerializeField] private Transform worldRoot;
        [SerializeField] private Transform controlStick;
        [SerializeField] private Transform throttle;

        private InputDevice leftHand;
        private InputDevice rightHand;
        private bool rollWasPressed;
        private bool invertedWasPressed;
        private bool recenterWasPressed;
        private bool squadWasPressed;
        private bool cycleWasPressed;
        private bool fireWasPressed;
        private bool leftTriggerWasPressed;
        private bool viewToggleWasPressed;
        private bool chaseInitialised;
        private float nextDeviceRefresh;
        private GameObject chaseBodyObject;
        private Transform chaseBodyTransform;
        private int frameCount;
        private float healDelay;
        private bool deathReported;
        private Camera cachedCamera;

        public const int MaxHealth = 100;

        private const float ChaseDistance = 42.0f;
        private const float ChaseHeight = 12.0f;
        private const float ChaseAimHeight = 8.0f;
        private const string ViewPrefKey = "dusk_view_mode";
        private const string InvertPrefKey = "dusk_invert";

        public FlightModel Model { get; } = new FlightModel();
        public FlightInput CurrentInput { get; private set; }
        public int Health { get; private set; } = MaxHealth;
        public bool IsAlive => Health > 0;
        public bool BoostActive => CurrentInput.Boost && Model.Fuel > 0.0f;
        public float Health01 => Health / (float)MaxHealth;
        public bool InvertSteering { get; set; }
        public bool ComfortRoll { get; set; }
        public ViewMode View { get; private set; } = ViewMode.Cockpit;
        public event Action<ViewMode> ViewChanged;
        public bool RightTriggerPressed { get; private set; }
        public bool FirePressed { get; private set; }
        public bool FirePressedEdge { get; private set; }
        public bool CycleTargetPressed { get; private set; }
        public bool SquadOrderPressed { get; private set; }
        public bool RecenterPressed { get; private set; }

        public event Action<int, int> HealthChanged;
        public event Action Died;

        public XROrigin Origin => xrOrigin;
        public Transform WorldRoot => worldRoot;
        public WorldEnvironment Environment => environment;

        public Vector3 VirtualPosition => Model.Position;
        public FlightBasis Basis => Model.GetBasis();

        public Vector3 CameraVirtualPosition
        {
            get
            {
                Camera camera = GetCamera();
                return camera != null ? camera.transform.position + Model.Position : Model.Position;
            }
        }

        public Camera GetCamera()
        {
            if (cachedCamera == null)
                cachedCamera = Camera.main;
            return cachedCamera;
        }

        private void Awake()
        {
            if (environment == null)
                environment = Rig.Find<WorldEnvironment>(this);
            if (xrOrigin == null)
                xrOrigin = Rig.Find<XROrigin>(this);
            if (worldRoot == null)
                worldRoot = Rig.FindRoot("World Objects");
        }

        private void Start()
        {
            Model.Reset();
            if (environment != null)
                Model.Terrain = environment;
            Health = MaxHealth;
            if (xrOrigin == null)
                xrOrigin = Rig.Find<XROrigin>(this);
            // Player preferences: chase view and inverted steering are the defaults.
            View = (ViewMode)Mathf.Clamp(PlayerPrefs.GetInt(ViewPrefKey, (int)ViewMode.Chase), 0, 1);
            InvertSteering = PlayerPrefs.GetInt(InvertPrefKey, 1) == 1;
            Debug.Log("DUSK_PREFS view=" + View + " invert=" + InvertSteering);
            // Park the rig and the world root so the title screen already shows a coherent sky.
            FlightBasis basis = Model.GetBasis();
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(basis.Forward, basis.Up));
            if (worldRoot != null)
                worldRoot.position = -Model.Position;
            // Chase view needs a visible airframe; it lives in the world root at render-space zero.
            if (worldRoot != null)
            {
                chaseBodyObject = new GameObject("Player Body");
                chaseBodyObject.transform.SetParent(worldRoot, false);
                AircraftVisuals.Create(chaseBodyObject, 1.15f);
                chaseBodyTransform = chaseBodyObject.transform;
                chaseBodyObject.SetActive(false);
            }
            if (environment != null)
                environment.SetPlaneState(Model);
            Debug.Log("DUSK_FLIGHT_START");
        }

        private void LateUpdate()
        {
            float now = Time.unscaledTime;
            if (now >= nextDeviceRefresh)
            {
                nextDeviceRefresh = now + 1.0f;
                leftHand = Rig.GetController(XRNode.LeftHand);
                rightHand = Rig.GetController(XRNode.RightHand);
            }

            Vector2 stick = Vector2.zero;
            if (leftHand.isValid)
                leftHand.TryGetFeatureValue(CommonUsages.primary2DAxis, out stick);

            float boost = 0.0f;
            bool fire = false;
            bool roll = false;
            if (rightHand.isValid)
            {
                rightHand.TryGetFeatureValue(CommonUsages.trigger, out boost);
                rightHand.TryGetFeatureValue(CommonUsages.primaryButton, out fire);
                rightHand.TryGetFeatureValue(CommonUsages.secondaryButton, out roll);
            }

            bool inverted = false;
            bool recenter = false;
            bool squad = false;
            float leftTrigger = 0.0f;
            if (leftHand.isValid)
            {
                leftHand.TryGetFeatureValue(CommonUsages.primaryButton, out inverted);
                leftHand.TryGetFeatureValue(CommonUsages.secondaryButton, out recenter);
                leftHand.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out squad);
                leftHand.TryGetFeatureValue(CommonUsages.trigger, out leftTrigger);
            }
            bool viewToggle = false;
            if (rightHand.isValid)
                rightHand.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out viewToggle);

            bool cycle = leftTrigger > 0.8f;

            if (viewToggle && !viewToggleWasPressed)
                ToggleView();
            viewToggleWasPressed = viewToggle;

            float stickX = InvertSteering ? -stick.x : stick.x;
            CurrentInput = new FlightInput
            {
                StickX = stickX,
                StickY = stick.y,
                HasInput = stick.sqrMagnitude > 0.0025f || boost > 0.05f,
                Boost = boost > 0.15f
            };
            RightTriggerPressed = boost > 0.85f;
            FirePressed = fire;
            FirePressedEdge = fire && !fireWasPressed;
            CycleTargetPressed = cycle && !leftTriggerWasPressed;
            SquadOrderPressed = squad && !squadWasPressed;
            RecenterPressed = recenter && !recenterWasPressed;

            if (roll && !rollWasPressed)
            {
                Model.TriggerRoll();
                Haptic(XRNode.RightHand, 0.2f, 0.05f);
            }
            if (inverted && !invertedWasPressed)
                Model.ToggleInverted();
            rollWasPressed = roll;
            invertedWasPressed = inverted;
            squadWasPressed = squad;
            leftTriggerWasPressed = cycle;
            fireWasPressed = fire;
            recenterWasPressed = recenter;

            if (RecenterPressed)
                RecenterView();
            frameCount++;
            if (frameCount == 12)
                RecenterView();

            if (Time.timeScale <= 0.0f)
                return;

            float deltaTime = Mathf.Min(Time.deltaTime, 0.05f);
            float groundHeight = environment != null ? environment.GroundHeight(Model.Position) : 0.0f;
            Model.Update(deltaTime, CurrentInput, groundHeight);
            FlightBasis basis = Model.GetBasis();
            if (worldRoot != null)
                worldRoot.position = -Model.Position;
            UpdateRigPose(basis, deltaTime);
            UpdateChaseBody(basis);

            if (environment != null)
                environment.SetPlaneState(Model);
            if (controlStick != null)
                controlStick.localRotation = Quaternion.Euler(-stick.y * 24.0f, 0.0f, -stick.x * 24.0f);
            if (throttle != null)
                throttle.localPosition = new Vector3(0.55f, 1.35f + Model.BoostLevel * 0.22f, 6.0f);

            UpdateHealth(deltaTime);
        }

        /// <summary>
        /// Positions the camera rig. Cockpit mode rides the airframe (full roll); chase mode sits
        /// behind and above the plane and deliberately ignores roll, so the horizon stays level and
        /// the view is far more comfortable in VR.
        /// </summary>
        private void UpdateRigPose(FlightBasis basis, float deltaTime)
        {
            if (View == ViewMode.Cockpit)
            {
                transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(basis.Forward, basis.Up));
                chaseInitialised = false;
                return;
            }

            Vector3 chaseOffset = basis.Forward * -ChaseDistance + Vector3.up * ChaseHeight;
            Vector3 aimPoint = Vector3.up * ChaseAimHeight;
            Quaternion targetRotation = Quaternion.LookRotation((aimPoint - chaseOffset).normalized, Vector3.up);
            if (!chaseInitialised)
            {
                chaseInitialised = true;
                transform.SetPositionAndRotation(chaseOffset, targetRotation);
                return;
            }
            float rotateRate = 1.0f - Mathf.Exp(-5.0f * deltaTime);
            float moveRate = 1.0f - Mathf.Exp(-9.0f * deltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotateRate);
            transform.position = Vector3.Lerp(transform.position, chaseOffset, moveRate);
        }

        private void UpdateChaseBody(FlightBasis basis)
        {
            if (chaseBodyTransform == null)
                return;
            bool visible = View == ViewMode.Chase;
            if (chaseBodyObject != null && chaseBodyObject.activeSelf != visible)
                chaseBodyObject.SetActive(visible);
            if (!visible)
                return;
            chaseBodyTransform.localPosition = Model.Position;
            chaseBodyTransform.localRotation = Quaternion.LookRotation(basis.Forward, basis.Up);
        }

        public void SetView(ViewMode mode)
        {
            if (View == mode)
                return;
            View = mode;
            chaseInitialised = false;
            PlayerPrefs.SetInt(ViewPrefKey, (int)mode);
            PlayerPrefs.Save();
            ViewChanged?.Invoke(View);
            Debug.Log("DUSK_VIEW_MODE " + View);
        }

        public void SetInvertSteering(bool value)
        {
            InvertSteering = value;
            PlayerPrefs.SetInt(InvertPrefKey, value ? 1 : 0);
            PlayerPrefs.Save();
        }

        public void ToggleView()
        {
            SetView(View == ViewMode.Cockpit ? ViewMode.Chase : ViewMode.Cockpit);
            Haptic(XRNode.RightHand, 0.25f, 0.05f);
        }

        /// <summary>
        /// Coming back from a headset-off pause, the controllers may have reconnected and the head pose
        /// can be stale. Freeze the simulation while the headset is off (otherwise the plane keeps
        /// flying and the player comes back to a different place), then snap the view back.
        /// </summary>
        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus)
                ResumeFromFocusPause();
            else
                FreezeForFocusPause();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
                FreezeForFocusPause();
            else
                ResumeFromFocusPause();
        }

        private bool frozenByFocus;

        private void FreezeForFocusPause()
        {
            if (Time.timeScale <= 0.0f)
                return;
            frozenByFocus = true;
            Time.timeScale = 0.0f;
            Debug.Log("DUSK_FOCUS_FREEZE");
        }

        private void ResumeFromFocusPause()
        {
            if (frozenByFocus)
            {
                frozenByFocus = false;
                GameFlowController flow = Rig.Find<GameFlowController>(this);
                if (flow == null || !flow.MenuOpen)
                    Time.timeScale = 1.0f;
                Debug.Log("DUSK_FOCUS_RESUME");
            }
            RecenterView();
            ResetInputEdges();
            nextDeviceRefresh = 0.0f;
        }

        private void ResetInputEdges()
        {
            rollWasPressed = true;
            invertedWasPressed = true;
            squadWasPressed = true;
            leftTriggerWasPressed = true;
            fireWasPressed = true;
            recenterWasPressed = true;
            viewToggleWasPressed = true;
        }

        private void UpdateHealth(float deltaTime)
        {
            if (!IsAlive)
                return;
            healDelay -= deltaTime;
            if (healDelay > 0.0f || Health >= MaxHealth)
                return;
            int before = Health;
            Health = Mathf.Min(MaxHealth, Health + Mathf.CeilToInt(deltaTime * 4.0f));
            if (Health != before)
                HealthChanged?.Invoke(Health, Health - before);
        }

        public void TakeDamage(int amount)
        {
            if (!IsAlive || amount <= 0)
                return;
            int before = Health;
            Health = Mathf.Max(0, Health - amount);
            healDelay = 8.0f;
            HealthChanged?.Invoke(Health, Health - before);
            Haptic(XRNode.Head, 0.0f, 0.0f);
            Haptic(XRNode.RightHand, 0.5f, 0.09f);
            Haptic(XRNode.LeftHand, 0.5f, 0.09f);
            Debug.Log("DUSK_PLAYER_HIT health=" + Health);
            if (Health <= 0 && !deathReported)
            {
                deathReported = true;
                Died?.Invoke();
                Debug.Log("DUSK_PLAYER_DOWN");
            }
        }

        public void Heal(int amount)
        {
            if (!IsAlive)
                return;
            int before = Health;
            Health = Mathf.Min(MaxHealth, Health + amount);
            if (Health != before)
                HealthChanged?.Invoke(Health, Health - before);
        }

        public void Haptic(XRNode node, float amplitude, float duration)
        {
            if (amplitude <= 0.0f)
                return;
            InputDevice device = node == XRNode.LeftHand ? leftHand : node == XRNode.RightHand ? rightHand : default;
            if (device.isValid)
                device.SendHapticImpulse(0u, amplitude, duration);
        }

        private void RecenterView()
        {
            if (xrOrigin != null)
                xrOrigin.MatchOriginUpCameraForward(xrOrigin.transform.up, xrOrigin.transform.forward);
            Debug.Log("DUSK_VIEW_RECENTER");
        }
    }
}
