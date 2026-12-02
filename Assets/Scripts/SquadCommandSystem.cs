using UnityEngine;

namespace DuskPatrol
{
    /// <summary>Cycles the wingman order and shows a short confirmation banner.</summary>
    public sealed class SquadCommandSystem : MonoBehaviour
    {
        [SerializeField] private FlightController flight;
        [SerializeField] private EscortManager escorts;

        private TextMesh toast;
        private float timer;

        private void Awake()
        {
            if (flight == null)
                flight = Rig.Find<FlightController>(this);
            if (escorts == null)
                escorts = Rig.Find<EscortManager>(this);
        }

        private void Start()
        {
            Camera camera = flight != null ? flight.GetCamera() : Camera.main;
            if (camera != null)
                toast = HudText.Create(camera.transform, "Squad Toast", new Vector3(0.0f, -1.4f, 20.0f), 0.6f, new Color(0.5f, 0.95f, 1.0f));
            if (escorts != null)
                escorts.OrderChanged += OnOrderChanged;
        }

        private void OnDestroy()
        {
            if (escorts != null)
                escorts.OrderChanged -= OnOrderChanged;
        }

        private void OnOrderChanged(WingOrder order)
        {
            ShowToast("僚机指令 · " + (order == WingOrder.Attack ? "攻击" : order == WingOrder.Cover ? "掩护" : "编队"));
            if (AudioDirector.Instance != null)
                AudioDirector.Instance.PlayClick();
        }

        private void Update()
        {
            if (flight != null && flight.SquadOrderPressed && Time.timeScale > 0.0f && escorts != null)
                escorts.CycleOrder();
            if (timer > 0.0f)
            {
                timer -= Time.deltaTime;
                if (timer <= 0.0f && toast != null)
                    toast.text = string.Empty;
            }
        }

        private void ShowToast(string message)
        {
            if (toast == null)
                return;
            toast.text = message;
            timer = 2.2f;
        }
    }
}
