using UnityEngine;

namespace DuskPatrol
{
    public enum WingOrder
    {
        Attack,
        Cover,
        Regroup
    }

    /// <summary>Two AI wingmen that follow the player and can be ordered around with the squad wheel.</summary>
    public sealed class EscortManager : MonoBehaviour
    {
        private sealed class Wingman
        {
            public GameObject Object;
            public Vector3 Position;
            public Vector3 Velocity;
            public Vector3 Forward = Vector3.forward;
            public int Health = 100;
            public int MaxHealth = 100;
            public float Cooldown;
            public bool Alive = true;
            public string Callsign;
            public Vector3 FormationOffset;
        }

        [SerializeField] private FlightController flight;
        [SerializeField] private EnemyManager enemies;
        [SerializeField] private Transform worldRoot;

        private Wingman left;
        private Wingman right;
        private WingOrder order = WingOrder.Attack;

        public WingOrder Order => order;
        public string OrderName => order == WingOrder.Attack ? "攻击" : order == WingOrder.Cover ? "掩护" : "编队";
        public int AliveCount => (left != null && left.Alive ? 1 : 0) + (right != null && right.Alive ? 1 : 0);

        public event System.Action<WingOrder> OrderChanged;
        public event System.Action<int> WingmanDown;

        private void Awake()
        {
            if (flight == null)
                flight = Rig.Find<FlightController>(this);
            if (enemies == null)
                enemies = Rig.Find<EnemyManager>(this);
            if (worldRoot == null)
                worldRoot = Rig.FindRoot("World Objects");
        }

        private void Start()
        {
            left = CreateWingman("VANGUARD-2", new Vector3(-26.0f, 0.0f, 65.0f), 0);
            right = CreateWingman("VANGUARD-3", new Vector3(36.0f, 5.0f, 85.0f), 1);
            SetOrder(WingOrder.Attack);
        }

        private void LateUpdate()
        {
            if (Time.timeScale <= 0.0f || flight == null)
                return;
            float deltaTime = Mathf.Min(Time.deltaTime, 0.05f);
            UpdateWingman(left, deltaTime);
            UpdateWingman(right, deltaTime);
        }

        public void CycleOrder()
        {
            SetOrder(order == WingOrder.Attack ? WingOrder.Cover : order == WingOrder.Cover ? WingOrder.Regroup : WingOrder.Attack);
        }

        public void SetOrder(WingOrder next)
        {
            order = next;
            OrderChanged?.Invoke(order);
            Debug.Log("DUSK_SQUAD_ORDER " + OrderName);
        }

        public bool IsWingmanAlive(int index)
        {
            Wingman wingman = index == 0 ? left : right;
            return wingman != null && wingman.Alive;
        }

        public Vector3 GetWingmanPosition(int index)
        {
            Wingman wingman = index == 0 ? left : right;
            return wingman != null ? wingman.Position : (flight != null ? flight.Model.Position : Vector3.zero);
        }

        public Vector3 GetWingmanVelocity(int index)
        {
            Wingman wingman = index == 0 ? left : right;
            return wingman != null ? wingman.Velocity : Vector3.zero;
        }

        public void DamageWingman(int index, int damage)
        {
            Wingman wingman = index == 0 ? left : right;
            if (wingman == null || !wingman.Alive)
                return;
            wingman.Health -= Mathf.Max(1, damage);
            if (CombatFx.Instance != null)
                CombatFx.Instance.Spark(wingman.Position, new Color(0.45f, 0.85f, 1.0f), 8.0f);
            if (wingman.Health > 0)
                return;
            wingman.Alive = false;
            wingman.Object.SetActive(false);
            if (CombatFx.Instance != null)
                CombatFx.Instance.Explosion(wingman.Position, 1.1f);
            if (AudioDirector.Instance != null)
                AudioDirector.Instance.PlayExplosion(wingman.Position, 1.0f);
            WingmanDown?.Invoke(index);
            Debug.Log("DUSK_WINGMAN_DOWN " + wingman.Callsign);
        }

        private Wingman CreateWingman(string callsign, Vector3 offset, int index)
        {
            var wingmanObject = new GameObject(callsign);
            wingmanObject.transform.SetParent(worldRoot, false);
            AircraftVisuals.Create(wingmanObject, 1.05f);
            return new Wingman
            {
                Object = wingmanObject,
                Position = flight != null ? FormationPosition(offset) : Vector3.zero,
                Callsign = callsign,
                FormationOffset = offset
            };
        }

        private void UpdateWingman(Wingman wingman, float deltaTime)
        {
            if (wingman == null || !wingman.Alive)
                return;
            EnemyAircraft target = FindTarget(wingman.Position, order == WingOrder.Cover ? 800.0f : 1500.0f);
            bool engage = target != null && order != WingOrder.Regroup;
            Vector3 desired = engage ? target.Position + Vector3.up * 35.0f : FormationPosition(wingman.FormationOffset);
            if (engage && Vector3.Distance(wingman.Position, target.Position) < 180.0f)
            {
                // Do not ram the bandit; slide past it.
                Vector3 away = (wingman.Position - target.Position).normalized;
                desired = target.Position + away * 220.0f + Vector3.up * 40.0f;
            }

            Vector3 toDesired = desired - wingman.Position;
            float distance = toDesired.magnitude;
            Vector3 desiredDirection = distance > 1.0f ? toDesired / distance : wingman.Forward;
            float speed = Mathf.Clamp(distance * 0.9f, 40.0f, 210.0f);
            wingman.Forward = Vector3.RotateTowards(wingman.Forward, desiredDirection, 1.9f * deltaTime, 0.0f).normalized;
            wingman.Velocity = wingman.Forward * speed;
            wingman.Position += wingman.Velocity * deltaTime;

            float ground = 80.0f;
            if (environment() != null)
                ground = environment().GroundHeight(wingman.Position) + 45.0f;
            wingman.Position.y = Mathf.Clamp(wingman.Position.y, ground, 1200.0f);
            wingman.Object.transform.localPosition = wingman.Position;
            wingman.Object.transform.localRotation = Quaternion.LookRotation(wingman.Forward, Vector3.up);

            wingman.Cooldown -= deltaTime;
            if (!engage || wingman.Cooldown > 0.0f)
                return;
            Vector3 offset = target.Position - wingman.Position;
            if (offset.magnitude > 950.0f)
                return;
            if (Vector3.Dot(wingman.Forward, offset.normalized) < 0.93f)
                return;
            wingman.Cooldown = 1.8f;
            Vector3 muzzle = wingman.Position + wingman.Forward * 10.0f;
            Vector3 end = target.Position + UnityEngine.Random.insideUnitSphere * 12.0f;
            if (CombatFx.Instance != null)
            {
                CombatFx.Instance.Tracer(muzzle, end, new Color(0.35f, 0.9f, 1.0f), 1.4f);
                CombatFx.Instance.MuzzleFlash(muzzle, wingman.Forward, new Color(0.5f, 0.9f, 1.0f));
            }
            target.Hit(9, end);
        }

        private WorldEnvironment cachedEnvironment;

        private WorldEnvironment environment()
        {
            if (cachedEnvironment == null)
                cachedEnvironment = Rig.Find<WorldEnvironment>(this);
            return cachedEnvironment;
        }

        private EnemyAircraft FindTarget(Vector3 position, float maxDistance)
        {
            if (enemies == null)
                return null;
            EnemyAircraft best = null;
            float bestDistance = maxDistance;
            for (int i = 0; i < enemies.Enemies.Count; i++)
            {
                EnemyAircraft enemy = enemies.Enemies[i];
                if (enemy == null || !enemy.IsAlive)
                    continue;
                float distance = Vector3.Distance(position, enemy.Position);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = enemy;
                }
            }
            if (best == null)
                return null;
            if (order == WingOrder.Cover)
            {
                float playerDistance = Vector3.Distance(flight.Model.Position, best.Position);
                if (playerDistance > 1100.0f)
                    return null;
            }
            return best;
        }

        private Vector3 FormationPosition(Vector3 offset)
        {
            if (flight == null)
                return offset;
            FlightBasis basis = flight.Model.GetBasis();
            return flight.Model.Position + basis.Right * offset.x + basis.Up * offset.y + basis.Forward * offset.z;
        }
    }
}
