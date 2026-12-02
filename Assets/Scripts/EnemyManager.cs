using System;
using System.Collections.Generic;
using UnityEngine;

namespace DuskPatrol
{
    public enum BanditClass
    {
        Chaser,
        Sniper,
        Ace
    }

    /// <summary>One AI bandit. Positions are virtual-world coordinates; its GameObject is a child of the world root.</summary>
    public sealed class EnemyAircraft : MonoBehaviour
    {
        public int Index;
        public string Callsign = "BANDIT";
        public BanditClass Class;
        public Vector3 Position;
        public Vector3 Velocity;
        public bool IsAlive;
        public int Health;
        public int MaxHealth = 100;
        public float FireCooldown;
        public float Speed = 165.0f;
        public float TurnRate = 1.15f;
        public float FireInterval = 2.6f;
        public float Accuracy = 0.30f;
        public int Damage = 10;
        public int ScoreValue = 400;

        private EnemyManager manager;
        private WorldEnvironment environment;
        private FlightController flight;
        private float stateTimer;
        private float wobblePhase;
        private float smokeTimer;
        private float hitFlash;
        private float disengageTimer;
        private float minRange = 320.0f;

        public string DisplayName => Callsign;
        public float Health01 => MaxHealth > 0 ? Health / (float)MaxHealth : 0.0f;

        public void Initialize(EnemyManager owner, FlightController player, WorldEnvironment world, int index, Transform root)
        {
            manager = owner;
            flight = player;
            environment = world;
            Index = index;
            transform.SetParent(root, false);
            gameObject.name = "Bandit " + (index + 1);
            if (!TryGetComponent(out AircraftBodyTag _))
            {
                gameObject.AddComponent<AircraftBodyTag>();
                AircraftVisuals.Create(gameObject, 1.0f);
            }
        }

        public void Activate(BanditClass banditClass, string callsign, Vector3 position, int wave)
        {
            Class = banditClass;
            Callsign = callsign;
            Position = position;
            transform.localPosition = position;
            Velocity = Vector3.zero;
            IsAlive = true;
            stateTimer = 0.0f;
            wobblePhase = UnityEngine.Random.Range(0.0f, Mathf.PI * 2.0f);
            smokeTimer = 0.0f;
            hitFlash = 0.0f;
            FireCooldown = 1.4f + UnityEngine.Random.Range(0.0f, 1.2f);
            float tier = Mathf.Clamp01((wave - 1) * 0.12f);
            switch (banditClass)
            {
                case BanditClass.Sniper:
                    MaxHealth = 80;
                    Speed = 150.0f;
                    TurnRate = 0.95f;
                    FireInterval = 3.4f;
                    Accuracy = 0.40f + tier * 0.08f;
                    Damage = 11;
                    ScoreValue = 500;
                    minRange = 520.0f;
                    break;
                case BanditClass.Ace:
                    MaxHealth = 160;
                    Speed = 182.0f;
                    TurnRate = 1.65f;
                    FireInterval = 2.0f;
                    Accuracy = 0.46f + tier * 0.08f;
                    Damage = 15;
                    ScoreValue = 900;
                    minRange = 280.0f;
                    break;
                default:
                    MaxHealth = 100;
                    Speed = 158.0f;
                    TurnRate = 1.20f;
                    FireInterval = 2.7f;
                    Accuracy = 0.28f + tier * 0.08f;
                    Damage = 10;
                    ScoreValue = 400;
                    minRange = 360.0f;
                    break;
            }
            disengageTimer = 0.0f;
            Health = MaxHealth;
            float difficulty = manager != null ? manager.Difficulty : 1.0f;
            Accuracy = Mathf.Clamp01(Accuracy * (0.82f + 0.18f * difficulty));
            Damage = Mathf.Max(4, Mathf.RoundToInt(Damage * difficulty));
            gameObject.SetActive(true);
        }

        public void Deactivate()
        {
            IsAlive = false;
            gameObject.SetActive(false);
        }

        public void Tick(float deltaTime)
        {
            if (!IsAlive)
                return;
            transform.localPosition = Position;
            stateTimer += deltaTime;

            Vector3 aimPosition;
            Vector3 aimVelocity;
            int wingmanIndex;
            manager.SelectTarget(this, out aimPosition, out aimVelocity, out wingmanIndex);
            Vector3 toTarget = aimPosition - Position;
            float distance = toTarget.magnitude;
            Vector3 targetDirection = distance > 1.0f ? toTarget / distance : Velocity.normalized;

            float leadTime = Mathf.Clamp(distance / Mathf.Max(Speed, 1.0f), 0.0f, 2.4f);
            Vector3 predicted = aimPosition + aimVelocity * leadTime;
            Vector3 desired = (predicted - Position).normalized;

            // Stand-off behaviour: close passes are uncomfortable in VR and degenerate into endless
            // knife fights, so a bandit that gets too close extends away before re-engaging.
            if (distance < minRange)
                disengageTimer = 1.6f;
            if (disengageTimer > 0.0f)
            {
                disengageTimer -= deltaTime;
                Vector3 away = distance > 1.0f ? -targetDirection : Vector3.forward;
                Vector3 side = Vector3.Cross(Vector3.up, away);
                if (side.sqrMagnitude < 0.0001f)
                    side = Vector3.right;
                side.Normalize();
                if (Vector3.Dot(side, Velocity) < 0.0f)
                    side = -side;
                desired = (away * 0.85f + Vector3.up * 0.45f + side * 0.25f).normalized;
            }
            else if (Class == BanditClass.Sniper)
            {
                float preferred = 620.0f;
                Vector3 radial = -targetDirection;
                float error = (distance - preferred) / 600.0f;
                desired = (targetDirection * Mathf.Clamp(error, -1.0f, 1.0f) + radial * Mathf.Clamp(1.0f - Mathf.Abs(error), 0.0f, 1.0f)).normalized;
                if (desired.sqrMagnitude < 0.01f)
                    desired = targetDirection;
            }

            // Aces jink to make them harder to lock.
            if (Class == BanditClass.Ace)
            {
                float jink = Mathf.Sin(stateTimer * 2.6f + wobblePhase) * 0.55f;
                desired = (desired + Vector3.Cross(desired, Vector3.up).normalized * jink).normalized;
            }

            // Terrain and altitude guard.
            float ground = environment != null ? environment.GroundHeight(Position) : 0.0f;
            float minHeight = Mathf.Max(ground, 0.0f) + 70.0f;
            if (Position.y < minHeight + 60.0f)
                desired = (desired + Vector3.up * 0.9f).normalized;
            if (Position.y > 980.0f)
                desired = (desired + Vector3.down * 0.6f).normalized;

            float maxTurn = TurnRate * deltaTime;
            Vector3 forward = Velocity.sqrMagnitude > 1.0f ? Velocity.normalized : transform.forward;
            forward = Vector3.RotateTowards(forward, desired, maxTurn, 0.0f);
            forward.y = Mathf.Clamp(forward.y, -0.85f, 0.85f);
            forward.Normalize();
            Velocity = forward * Speed;
            Position += Velocity * deltaTime;
            Position.y = Mathf.Clamp(Position.y, minHeight, 1150.0f);
            transform.localPosition = Position;
            transform.localRotation = Quaternion.LookRotation(forward, Vector3.up);

            float facing = Vector3.Dot(forward, targetDirection);
            FireCooldown -= deltaTime;
            if (FireCooldown <= 0.0f && disengageTimer <= 0.0f && distance < 950.0f && distance > 220.0f && facing > 0.86f)
            {
                FireAt(aimPosition, distance, targetDirection, wingmanIndex);
                FireCooldown = FireInterval * UnityEngine.Random.Range(0.85f, 1.25f);
            }

            if (Health01 < 0.45f)
            {
                smokeTimer -= deltaTime;
                if (smokeTimer <= 0.0f)
                {
                    smokeTimer = 0.22f;
                    if (CombatFx.Instance != null)
                        CombatFx.Instance.SmokePuff(Position + forward * -9.0f, 6.0f);
                }
            }
            if (hitFlash > 0.0f)
                hitFlash = Mathf.Max(0.0f, hitFlash - deltaTime * 4.0f);
        }

        private void FireAt(Vector3 aimPosition, float distance, Vector3 targetDirection, int wingmanIndex)
        {
            Vector3 nose = Position + targetDirection * 12.0f + Vector3.up * 1.5f;
            float distanceFactor = Mathf.Clamp01(1.0f - distance / 1400.0f);
            float chance = Accuracy * (0.45f + 0.55f * distanceFactor);
            bool hit = UnityEngine.Random.value < chance;
            Vector3 end = aimPosition;
            if (!hit)
            {
                Vector3 spread = UnityEngine.Random.insideUnitSphere * (55.0f + distance * 0.16f);
                spread.y = Mathf.Abs(spread.y) * 0.7f;
                end = aimPosition + spread;
            }
            else
            {
                end = aimPosition + UnityEngine.Random.insideUnitSphere * 7.0f;
            }
            if (CombatFx.Instance != null)
            {
                CombatFx.Instance.Tracer(nose, end, new Color(1.0f, 0.28f, 0.18f), 1.8f);
                CombatFx.Instance.MuzzleFlash(nose, targetDirection, new Color(1.0f, 0.6f, 0.3f));
            }
            if (!hit)
                return;
            manager.ApplyBanditHit(Damage, wingmanIndex);
        }

        public void Hit(int damage, Vector3 impact)
        {
            if (!IsAlive)
                return;
            Health -= damage;
            hitFlash = 1.0f;
            if (CombatFx.Instance != null)
                CombatFx.Instance.Spark(impact, new Color(1.0f, 0.85f, 0.5f), 9.0f);
            if (Health <= 0)
                manager.DestroyBandit(this);
        }

        public float HitFlash => hitFlash;
    }

    /// <summary>Marker component so AircraftVisuals.Create is only called once per pooled bandit.</summary>
    public sealed class AircraftBodyTag : MonoBehaviour
    {
    }

    public sealed class EnemyManager : MonoBehaviour
    {
        [SerializeField] private FlightController flight;
        [SerializeField] private WorldEnvironment environment;
        [SerializeField] private Transform worldRoot;
        [SerializeField] private EscortManager escorts;

        public const int PoolSize = 8;

        private readonly List<EnemyAircraft> enemies = new List<EnemyAircraft>();
        private int waveIndex;

        public float Difficulty { get; set; } = 1.0f;

        public event Action<EnemyAircraft> BanditDestroyed;
        public event Action<int> WaveCleared;
        public IReadOnlyList<EnemyAircraft> Enemies => enemies;
        public int AliveCount { get; private set; }
        public int WaveIndex => waveIndex;

        private void Awake()
        {
            if (flight == null)
                flight = Rig.Find<FlightController>(this);
            if (environment == null)
                environment = Rig.Find<WorldEnvironment>(this);
            if (escorts == null)
                escorts = Rig.Find<EscortManager>(this);
            if (worldRoot == null)
                worldRoot = Rig.FindRoot("World Objects");
            BuildPool();
        }

        /// <summary>Pool is created in Awake so a mission can start on the very first frame.</summary>
        private void BuildPool()
        {
            for (int i = 0; i < PoolSize; i++)
            {
                var enemyObject = new GameObject("Bandit " + (i + 1));
                enemyObject.transform.SetParent(worldRoot, false);
                var enemy = enemyObject.AddComponent<EnemyAircraft>();
                enemy.Initialize(this, flight, environment, i, worldRoot);
                enemyObject.SetActive(false);
                enemies.Add(enemy);
            }
        }

        private void Update()
        {
            if (Time.timeScale <= 0.0f)
                return;
            float deltaTime = Mathf.Min(Time.deltaTime, 0.05f);
            for (int i = 0; i < enemies.Count; i++)
            {
                if (enemies[i].IsAlive)
                    enemies[i].Tick(deltaTime);
            }
            Separate();
        }

        private void Separate()
        {
            for (int i = 0; i < enemies.Count; i++)
            {
                if (!enemies[i].IsAlive)
                    continue;
                for (int j = i + 1; j < enemies.Count; j++)
                {
                    if (!enemies[j].IsAlive)
                        continue;
                    Vector3 delta = enemies[j].Position - enemies[i].Position;
                    float distance = delta.magnitude;
                    if (distance > 90.0f || distance < 0.01f)
                        continue;
                    Vector3 push = delta / distance * (1.0f - distance / 90.0f) * 22.0f * Time.deltaTime;
                    enemies[i].Position -= push;
                    enemies[j].Position += push;
                }
            }
        }

        /// <summary>Activates one wave of bandits. Composition escalates with the wave index.</summary>
        public int BeginWave(int wave)
        {
            waveIndex = wave;
            int alive = 0;
            Vector3 playerPosition = flight != null ? flight.Model.Position : Vector3.zero;
            FlightBasis basis = flight != null ? flight.Model.GetBasis() : new FlightBasis { Forward = Vector3.forward, Right = Vector3.right, Up = Vector3.up };
            int total = 2 + Mathf.Min(3, (wave - 1) / 2 + (wave > 3 ? 2 : 0));
            total = Mathf.Clamp(total, 2, PoolSize);
            for (int i = 0; i < total; i++)
            {
                EnemyAircraft enemy = FindFree();
                if (enemy == null)
                    break;
                float lateral = (i - (total - 1) * 0.5f) * 320.0f;
                float ahead = 2400.0f + i * 180.0f;
                Vector3 position = playerPosition + basis.Forward * ahead + basis.Right * lateral + Vector3.up * (120.0f + i * 40.0f);
                float ground = environment != null ? environment.GroundHeight(position) : 0.0f;
                position.y = Mathf.Max(position.y, ground + 110.0f);
                BanditClass banditClass = PickClass(wave, i, total);
                enemy.Activate(banditClass, ClassName(banditClass, i), position, wave);
                alive++;
            }
            AliveCount = alive;
            Debug.Log("DUSK_WAVE_START " + wave + " count=" + alive);
            return alive;
        }

        private BanditClass PickClass(int wave, int index, int total)
        {
            if (wave >= 3 && index == total - 1)
                return BanditClass.Ace;
            if (wave >= 2 && index == total - 2 && UnityEngine.Random.value > 0.4f)
                return BanditClass.Sniper;
            if (wave >= 4 && index % 2 == 1)
                return BanditClass.Sniper;
            return BanditClass.Chaser;
        }

        private static string ClassName(BanditClass banditClass, int index)
        {
            string prefix = banditClass == BanditClass.Ace ? "ACE-" : banditClass == BanditClass.Sniper ? "VIPER-" : "BANDIT-";
            return prefix + (index + 1);
        }

        private EnemyAircraft FindFree()
        {
            for (int i = 0; i < enemies.Count; i++)
            {
                if (!enemies[i].IsAlive)
                    return enemies[i];
            }
            return null;
        }

        public int IndexOf(EnemyAircraft enemy)
        {
            return enemies.IndexOf(enemy);
        }

        public void Clear()
        {            for (int i = 0; i < enemies.Count; i++)
            {
                if (enemies[i].IsAlive)
                    enemies[i].Deactivate();
            }
            AliveCount = 0;
        }

        public void SelectTarget(EnemyAircraft bandit, out Vector3 position, out Vector3 velocity, out int wingmanIndex)
        {
            bool wingman0 = escorts != null && escorts.IsWingmanAlive(0);
            bool wingman1 = escorts != null && escorts.IsWingmanAlive(1);
            bool prefersPlayer = bandit.Class == BanditClass.Ace || !wingman0 && !wingman1;
            if (prefersPlayer)
            {
                position = flight != null ? flight.Model.Position : Vector3.zero;
                velocity = flight != null ? flight.Basis.Forward * flight.Model.Speed : Vector3.zero;
                wingmanIndex = -1;
                return;
            }
            float playerDistance = Vector3.Distance(bandit.Position, flight.Model.Position);
            float bestDistance = playerDistance;
            position = flight.Model.Position;
            velocity = flight.Basis.Forward * flight.Model.Speed;
            wingmanIndex = -1;
            if (wingman0)
            {
                Vector3 wingmanPosition = escorts.GetWingmanPosition(0);
                float distance = Vector3.Distance(bandit.Position, wingmanPosition);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    position = wingmanPosition;
                    velocity = escorts.GetWingmanVelocity(0);
                    wingmanIndex = 0;
                }
            }
            if (wingman1)
            {
                Vector3 wingmanPosition = escorts.GetWingmanPosition(1);
                float distance = Vector3.Distance(bandit.Position, wingmanPosition);
                if (distance < bestDistance)
                {
                    position = wingmanPosition;
                    velocity = escorts.GetWingmanVelocity(1);
                    wingmanIndex = 1;
                }
            }
        }

        public void ApplyBanditHit(int damage, int wingmanIndex)
        {
            if (flight == null)
                return;
            if (wingmanIndex < 0)
            {
                flight.TakeDamage(damage);
                if (AudioDirector.Instance != null)
                    AudioDirector.Instance.PlayHit();
                return;
            }
            if (escorts != null)
                escorts.DamageWingman(wingmanIndex, damage);
        }

        public void DestroyBandit(EnemyAircraft bandit)
        {
            if (!bandit.IsAlive)
                return;
            Vector3 position = bandit.Position;
            bandit.Deactivate();
            AliveCount = Mathf.Max(0, AliveCount - 1);
            if (CombatFx.Instance != null)
                CombatFx.Instance.Explosion(position, 1.15f);
            if (AudioDirector.Instance != null)
                AudioDirector.Instance.PlayExplosion(position, 1.2f);
            if (environment != null)
                environment.SetBlast(position, 1.0f);
            BanditDestroyed?.Invoke(bandit);
            Debug.Log("DUSK_BANDIT_DOWN " + bandit.Callsign + " alive=" + AliveCount);
        }

        /// <summary>Best lock-on candidate inside a cone from the given virtual origin/direction.</summary>
        public EnemyAircraft FindCandidate(Vector3 origin, Vector3 direction, float maxAngle, float maxDistance)
        {
            EnemyAircraft best = null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < enemies.Count; i++)
            {
                EnemyAircraft enemy = enemies[i];
                if (!enemy.IsAlive)
                    continue;
                Vector3 offset = enemy.Position - origin;
                float distance = offset.magnitude;
                if (distance > maxDistance || distance < 1.0f)
                    continue;
                float angle = Vector3.Angle(direction, offset);
                if (angle > maxAngle)
                    continue;
                float score = angle * 8.0f + distance * 0.02f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = enemy;
                }
            }
            return best;
        }

        public EnemyAircraft FindCollision(Vector3 position, float radius)        {
            for (int i = 0; i < enemies.Count; i++)
            {
                if (enemies[i].IsAlive && Vector3.Distance(position, enemies[i].Position) < radius)
                    return enemies[i];
            }
            return null;
        }

        public void NotifyWaveEmpty()
        {
            WaveCleared?.Invoke(waveIndex);
        }
    }
}
