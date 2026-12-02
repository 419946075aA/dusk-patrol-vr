using System;
using System.Collections.Generic;
using UnityEngine;

namespace DuskPatrol
{
    /// <summary>Pooled air-to-air missiles with lock-on homing, proximity fuse and smoke trails.</summary>
    public sealed class MissileSystem : MonoBehaviour
    {
        private sealed class MissileState
        {
            public GameObject Visual;
            public Transform Transform;
            public LineRenderer Trail;
            public readonly List<Vector3> Points = new List<Vector3>(48);
            public Vector3 Position;
            public Vector3 Direction;
            public float Age;
            public bool Live;
            public EnemyAircraft Target;
        }

        private const int MissileCount = 6;
        private const float MissileSpeed = 430.0f;
        private const float TurnRate = 2.4f;
        private const float Lifetime = 5.5f;
        private const int MissileDamage = 60;
        private const int SplashDamage = 22;
        private const float SplashRadius = 95.0f;

        [SerializeField] private FlightController flight;
        [SerializeField] private WorldEnvironment environment;
        [SerializeField] private Transform worldRoot;
        [SerializeField] private EnemyManager enemies;
        [SerializeField] private TargetLockSystem targetLock;

        private readonly List<MissileState> missiles = new List<MissileState>();
        private Mesh missileMesh;
        private Material missileMaterial;
        private float reloadTimer;
        private int nextHardpoint;

        public int Ammo { get; private set; } = 4;
        public int MaxAmmo => 4;
        public float ReloadProgress => Mathf.Clamp01(1.0f - reloadTimer / 2.0f);
        public bool CanFire => Ammo > 0;
        public int LiveCount { get; private set; }

        public event Action<Vector3> Impact;
        public event Action Fired;
        public event Action TargetHit;

        private void Awake()
        {
            if (flight == null)
                flight = Rig.Find<FlightController>(this);
            if (environment == null)
                environment = Rig.Find<WorldEnvironment>(this);
            if (enemies == null)
                enemies = Rig.Find<EnemyManager>(this);
            if (targetLock == null)
                targetLock = Rig.Find<TargetLockSystem>(this);
            if (worldRoot == null)
                worldRoot = Rig.FindRoot("World Objects");
        }

        private void Start()
        {
            missileMesh = JetFactory.BuildJet().Missile;
            var template = Resources.Load<Material>("Materials/VertexColor");
            missileMaterial = template != null ? new Material(template) : new Material(Shader.Find("Standard"));
            Material trailMaterial = CombatFxMaterial.Load().Alpha;
            for (int i = 0; i < MissileCount; i++)
            {
                var visual = new GameObject("Missile " + i);
                visual.transform.SetParent(worldRoot, false);
                visual.transform.localScale = Vector3.one * 1.3f;
                visual.AddComponent<MeshFilter>().sharedMesh = missileMesh;
                visual.AddComponent<MeshRenderer>().sharedMaterial = missileMaterial;
                visual.SetActive(false);

                var trailObject = new GameObject("Missile Trail " + i);
                trailObject.transform.SetParent(worldRoot, false);
                var trail = trailObject.AddComponent<LineRenderer>();
                trail.useWorldSpace = false;
                trail.numCapVertices = 2;
                trail.sharedMaterial = trailMaterial;
                trail.startWidth = 2.4f;
                trail.endWidth = 0.1f;
                trail.enabled = false;
                trail.positionCount = 0;

                missiles.Add(new MissileState { Visual = visual, Transform = visual.transform, Trail = trail });
            }
        }

        private void Update()
        {
            if (Time.timeScale <= 0.0f || flight == null)
                return;
            float deltaTime = Mathf.Min(Time.deltaTime, 0.05f);
            UpdateReload(deltaTime);

            if (flight.FirePressedEdge && Ammo > 0)
                Fire();

            for (int i = 0; i < missiles.Count; i++)
            {
                MissileState missile = missiles[i];
                if (!missile.Live)
                    continue;
                TickMissile(missile, deltaTime);
            }
        }

        private void UpdateReload(float deltaTime)
        {
            if (Ammo >= MaxAmmo)
            {
                reloadTimer = 0.0f;
                return;
            }
            reloadTimer += deltaTime;
            if (reloadTimer < 2.0f)
                return;
            reloadTimer = 0.0f;
            Ammo = Mathf.Min(MaxAmmo, Ammo + 1);
        }

        private void TickMissile(MissileState missile, float deltaTime)
        {
            missile.Age += deltaTime;
            if (missile.Target != null && missile.Target.IsAlive)
            {
                Vector3 desired = (missile.Target.Position - missile.Position).normalized;
                missile.Direction = Vector3.RotateTowards(missile.Direction, desired, TurnRate * deltaTime, 0.0f);
            }
            missile.Position += missile.Direction * MissileSpeed * deltaTime;
            missile.Transform.localPosition = missile.Position;
            missile.Transform.localRotation = Quaternion.LookRotation(missile.Direction, Vector3.up);

            missile.Points.Add(missile.Position);
            if (missile.Points.Count > 40)
                missile.Points.RemoveAt(0);
            missile.Trail.positionCount = missile.Points.Count;
            for (int i = 0; i < missile.Points.Count; i++)
                missile.Trail.SetPosition(i, missile.Points[i]);

            if (enemies != null)
            {
                EnemyAircraft hit = enemies.FindCollision(missile.Position, 48.0f);
                if (hit != null)
                {
                    Detonate(missile, missile.Position, hit);
                    return;
                }
            }
            float ground = environment != null ? environment.GroundHeight(missile.Position) : 0.0f;
            if (missile.Position.y <= Mathf.Max(ground, 0.0f) || missile.Age > Lifetime)
                Detonate(missile, missile.Position, null);
        }

        private void Fire()
        {
            MissileState available = null;
            for (int i = 0; i < missiles.Count; i++)
            {
                if (!missiles[i].Live)
                {
                    available = missiles[i];
                    break;
                }
            }
            if (available == null)
                return;
            Ammo--;
            int hardpoint = nextHardpoint % 4;
            nextHardpoint++;
            float side = hardpoint % 2 == 0 ? 1.0f : -1.0f;
            float longitudinal = hardpoint < 2 ? -0.6f : -2.4f;
            FlightBasis basis = flight.Basis;
            Vector3 spawn = flight.Model.Position + basis.Right * (side * 4.2f) + basis.Up * -0.42f + basis.Forward * longitudinal;
            EnemyAircraft target = targetLock != null ? targetLock.LockedTarget : null;
            Vector3 aimPoint;
            if (target != null)
                aimPoint = target.Position;
            else if (environment != null && flight.GetCamera() != null)
                aimPoint = environment.GetAimPoint(flight.CameraVirtualPosition, flight.GetCamera().transform.forward);
            else
                aimPoint = flight.Model.Position + basis.Forward * 1200.0f;

            available.Target = target;
            available.Position = spawn;
            available.Direction = (aimPoint - spawn).normalized;
            available.Age = 0.0f;
            available.Live = true;
            available.Points.Clear();
            available.Visual.transform.localPosition = spawn;
            available.Visual.transform.localRotation = Quaternion.LookRotation(available.Direction, Vector3.up);
            available.Visual.SetActive(true);
            available.Trail.positionCount = 0;
            available.Trail.enabled = true;
            LiveCount++;

            if (CombatFx.Instance != null)
                CombatFx.Instance.MuzzleFlash(spawn, available.Direction, new Color(1.0f, 0.7f, 0.35f));
            if (AudioDirector.Instance != null)
                AudioDirector.Instance.PlayLaunch();
            if (targetLock != null)
                targetLock.NotifyMissileFired();
            Fired?.Invoke();
            Debug.Log("DUSK_MISSILE_FIRE" + (target != null ? " LOCK" : " NO LOCK") + " ammo=" + Ammo);
        }

        private void Detonate(MissileState missile, Vector3 position, EnemyAircraft direct)
        {
            missile.Live = false;
            missile.Target = null;
            missile.Visual.SetActive(false);
            missile.Trail.enabled = false;
            missile.Points.Clear();
            LiveCount = Mathf.Max(0, LiveCount - 1);

            if (CombatFx.Instance != null)
                CombatFx.Instance.Explosion(position, 1.0f);
            if (AudioDirector.Instance != null)
                AudioDirector.Instance.PlayExplosion(position, 1.0f);
            if (environment != null)
                environment.SetBlast(position, 1.0f);

            if (direct != null)
            {
                direct.Hit(MissileDamage, position);
                TargetHit?.Invoke();
            }
            if (enemies != null)
            {
                for (int i = 0; i < enemies.Enemies.Count; i++)
                {
                    EnemyAircraft enemy = enemies.Enemies[i];
                    if (enemy == null || !enemy.IsAlive || enemy == direct)
                        continue;
                    float distance = Vector3.Distance(position, enemy.Position);
                    if (distance < SplashRadius)
                        enemy.Hit(SplashDamage, enemy.Position);
                }
            }
            Impact?.Invoke(position);
            Debug.Log("DUSK_MISSILE_IMPACT " + position);
        }
    }
}
