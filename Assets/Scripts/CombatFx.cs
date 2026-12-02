using UnityEngine;

namespace DuskPatrol
{
    /// <summary>
    /// Pooled, allocation-free combat visuals: tracers, sparks, fireballs, smoke, debris, shock rings.
    /// Everything is parented to the world root and positioned with local coordinates, so effects stay
    /// glued to the virtual world while the root slides by -playerPosition.
    /// </summary>
    public sealed class CombatFx : MonoBehaviour
    {
        private sealed class SphereFx
        {
            public Transform Transform;
            public MeshRenderer Renderer;
            public MaterialPropertyBlock Block;
            public Vector3 Velocity;
            public float Age;
            public float Life;
            public float StartScale;
            public float EndScale;
            public float Gravity;
            public bool Active;
            public Color Color;
        }

        private sealed class LineFx
        {
            public LineRenderer Line;
            public float Expire;
            public bool Active;
            public int Mode; // 0 tracer, 1 ring
            public Vector3 Center;
            public float Radius;
            public float RadiusSpeed;
        }

        public static CombatFx Instance { get; private set; }

        [SerializeField] private Transform worldRoot;

        private CombatFxMaterial materials;
        private readonly SphereFx[] spheres = new SphereFx[56];
        private readonly LineFx[] lines = new LineFx[40];
        private Mesh sphereMesh;
        private Light flashLight;
        private int sphereCursor;
        private int lineCursor;
        private float lastUpdate;

        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public bool Ready => materials != null;

        private void Awake()
        {
            Instance = this;
            if (worldRoot == null)
                worldRoot = Rig.FindRoot("World Objects");
            if (worldRoot == null)
                worldRoot = transform;
            materials = CombatFxMaterial.Load();
            sphereMesh = BuildSphereMesh();
            for (int i = 0; i < spheres.Length; i++)
                spheres[i] = CreateSphere();
            for (int i = 0; i < lines.Length; i++)
                lines[i] = CreateLine();
            var lightObject = new GameObject("Impact Flash Light");
            lightObject.transform.SetParent(transform, false);
            flashLight = lightObject.AddComponent<Light>();
            flashLight.type = LightType.Point;
            flashLight.range = 260.0f;
            flashLight.intensity = 0.0f;
            flashLight.color = new Color(1.0f, 0.62f, 0.32f);
            flashLight.shadows = LightShadows.None;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public void Tracer(Vector3 from, Vector3 to, Color color, float width)
        {
            LineFx fx = NextLine();
            if (fx == null)
                return;
            fx.Mode = 0;
            fx.Active = true;
            fx.Expire = Time.time + 0.13f;
            fx.Line.positionCount = 2;
            fx.Line.startWidth = width;
            fx.Line.endWidth = width * 0.4f;
            fx.Line.startColor = color;
            fx.Line.endColor = new Color(color.r, color.g, color.b, 0.05f);
            fx.Line.SetPosition(0, from);
            fx.Line.SetPosition(1, to);
            fx.Line.enabled = true;
        }

        public void Spark(Vector3 position, Color color, float size)
        {            SphereFx fx = NextSphere();
            if (fx == null)
                return;
            fx.Active = true;
            fx.Age = 0.0f;
            fx.Life = 0.22f;
            fx.StartScale = size;
            fx.EndScale = size * 0.2f;
            fx.Velocity = Vector3.zero;
            fx.Gravity = 0.0f;
            fx.Color = color;
            fx.Renderer.sharedMaterial = materials.Additive;
            fx.Transform.localPosition = position;
            fx.Transform.localScale = Vector3.one * size;
            fx.Renderer.enabled = true;
        }

        public void SmokePuff(Vector3 position, float size)
        {
            SpawnSphere(position, new Color(0.24f, 0.21f, 0.23f, 0.42f), 0.0f, 1.2f, size, size * 3.4f,
                Vector3.up * 7.0f, 1.5f, materials.Alpha);
        }

        public void Explosion(Vector3 position, float scale)
        {
            // Core flash.
            SpawnSphere(position, new Color(1.0f, 0.95f, 0.78f), 0.0f, 0.16f, scale * 1.1f, scale * 3.4f, Vector3.zero, 0.0f, materials.Additive);
            // Fireball.
            SpawnSphere(position, new Color(1.0f, 0.52f, 0.16f), 0.0f, 0.55f, scale * 2.2f, scale * 0.5f, Vector3.up * 6.0f, -4.0f, materials.Additive);
            // Smoke puffs.
            for (int i = 0; i < 5; i++)
            {
                Vector3 offset = new Vector3(
                    Mathf.Sin(i * 2.399f) * scale * 0.7f,
                    (i - 2) * scale * 0.22f,
                    Mathf.Cos(i * 2.399f) * scale * 0.7f);
                SpawnSphere(position + offset, new Color(0.16f, 0.14f, 0.17f, 0.55f), 0.0f, 1.6f + i * 0.1f,
                    scale * 1.2f, scale * 3.2f, Vector3.up * 3.5f + offset * 0.2f, -1.2f, materials.Alpha);
            }
            // Debris.
            for (int i = 0; i < 6; i++)
            {
                float angle = i * 1.047f;
                SpawnSphere(position, new Color(0.35f, 0.3f, 0.28f), 0.0f, 1.1f, scale * 0.16f, scale * 0.07f,
                    new Vector3(Mathf.Cos(angle) * (18.0f + i * 3.0f), 10.0f + i * 2.5f, Mathf.Sin(angle) * (18.0f + i * 3.0f)),
                    -26.0f, materials.Alpha);
            }
            Ring(position, scale * 1.4f, scale * 130.0f, 0.85f, new Color(1.0f, 0.82f, 0.58f, 0.9f));
            if (flashLight != null)
            {
                flashLight.transform.position = RenderedPosition(position);
                flashLight.intensity = 3.2f;
            }
        }

        public void Ring(Vector3 center, float startRadius, float endRadius, float life, Color color)
        {
            LineFx fx = NextLine();
            if (fx == null)
                return;
            fx.Mode = 1;
            fx.Active = true;
            fx.Expire = Time.time + life;
            fx.Center = center;
            fx.Radius = startRadius;
            fx.RadiusSpeed = (endRadius - startRadius) / Mathf.Max(life, 0.05f);
            fx.Line.positionCount = 25;
            fx.Line.loop = false;
            fx.Line.startWidth = 6.0f;
            fx.Line.endWidth = 6.0f;
            fx.Line.startColor = color;
            fx.Line.endColor = color;
            fx.Line.enabled = true;
            RebuildRing(fx);
        }

        private void RebuildRing(LineFx fx)
        {
            // Rings live in the horizontal plane and expand outward from the impact point.
            for (int i = 0; i < fx.Line.positionCount; i++)
            {
                float angle = i / (float)(fx.Line.positionCount - 1) * Mathf.PI * 2.0f;
                fx.Line.SetPosition(i, fx.Center + new Vector3(Mathf.Cos(angle) * fx.Radius, 0.0f, Mathf.Sin(angle) * fx.Radius));
            }
        }

        public void MuzzleFlash(Vector3 position, Vector3 direction, Color color)
        {
            SphereFx fx = NextSphere();
            if (fx == null)
                return;
            fx.Active = true;
            fx.Age = 0.0f;
            fx.Life = 0.07f;
            fx.StartScale = 9.0f;
            fx.EndScale = 1.0f;
            fx.Velocity = direction * 30.0f;
            fx.Gravity = 0.0f;
            fx.Color = color;
            fx.Renderer.sharedMaterial = materials.Additive;
            fx.Transform.localPosition = position;
            fx.Transform.localScale = Vector3.one * 9.0f;
            fx.Renderer.enabled = true;
        }

        private void SpawnSphere(Vector3 position, Color color, float delay, float life, float startScale, float endScale,
            Vector3 velocity, float gravity, Material material)
        {
            SphereFx fx = NextSphere();
            if (fx == null)
                return;
            fx.Active = true;
            fx.Age = -delay;
            fx.Life = life;
            fx.StartScale = startScale;
            fx.EndScale = endScale;
            fx.Velocity = velocity;
            fx.Gravity = gravity;
            fx.Color = color;
            fx.Renderer.sharedMaterial = material;
            fx.Transform.localPosition = position;
            fx.Transform.localScale = Vector3.one * startScale;
            fx.Renderer.enabled = true;
            SetColor(fx, color);
        }

        private SphereFx NextSphere()
        {
            for (int i = 0; i < spheres.Length; i++)
            {
                int index = (sphereCursor + i) % spheres.Length;
                if (!spheres[index].Active)
                {
                    sphereCursor = (index + 1) % spheres.Length;
                    return spheres[index];
                }
            }
            return null;
        }

        private LineFx NextLine()
        {
            for (int i = 0; i < lines.Length; i++)
            {
                int index = (lineCursor + i) % lines.Length;
                if (!lines[index].Active)
                {
                    lineCursor = (index + 1) % lines.Length;
                    return lines[index];
                }
            }
            return null;
        }

        private Vector3 RenderedPosition(Vector3 worldPosition)
        {
            return worldRoot != null ? worldPosition + worldRoot.position : worldPosition;
        }

        private void SetColor(SphereFx fx, Color color)
        {
            if (fx.Block == null)
                fx.Block = new MaterialPropertyBlock();
            fx.Block.SetColor(ColorId, color);
            fx.Renderer.SetPropertyBlock(fx.Block);
        }

        private void Update()
        {
            float now = Time.time;
            if (lastUpdate == 0.0f)
                lastUpdate = now;
            float deltaTime = Mathf.Min(now - lastUpdate, 0.05f);
            lastUpdate = now;
            if (deltaTime <= 0.0f)
                return;

            for (int i = 0; i < spheres.Length; i++)
            {
                SphereFx fx = spheres[i];
                if (!fx.Active)
                    continue;
                fx.Age += deltaTime;
                if (fx.Age < 0.0f)
                {
                    fx.Renderer.enabled = false;
                    continue;
                }
                float t = Mathf.Clamp01(fx.Age / Mathf.Max(fx.Life, 0.001f));
                if (t >= 1.0f)
                {
                    fx.Active = false;
                    fx.Renderer.enabled = false;
                    continue;
                }
                fx.Renderer.enabled = true;
                float scale = Mathf.Lerp(fx.StartScale, fx.EndScale, t);
                fx.Transform.localScale = Vector3.one * scale;
                fx.Velocity += Vector3.up * (fx.Gravity * deltaTime);
                fx.Transform.localPosition += fx.Velocity * deltaTime;
                Color color = fx.Color;
                color.a = fx.Color.a * (1.0f - t) * (1.0f - t);
                SetColor(fx, color);
            }

            for (int i = 0; i < lines.Length; i++)
            {
                LineFx fx = lines[i];
                if (!fx.Active)
                    continue;
                if (now >= fx.Expire)
                {
                    fx.Active = false;
                    fx.Line.enabled = false;
                    continue;
                }
                if (fx.Mode == 1)
                {
                    float remaining = Mathf.Clamp01((fx.Expire - now) / 0.85f);
                    fx.Radius = Mathf.Max(0.5f, fx.Radius + fx.RadiusSpeed * deltaTime);
                    Color color = fx.Line.startColor;
                    color.a = 0.9f * remaining;
                    fx.Line.startColor = color;
                    fx.Line.endColor = color;
                    RebuildRing(fx);
                }
            }

            if (flashLight != null && flashLight.intensity > 0.01f)
            {
                flashLight.intensity = Mathf.Max(0.0f, flashLight.intensity - deltaTime * 14.0f);
            }
        }

        private SphereFx CreateSphere()
        {
            var gameObject = new GameObject("Fx Sphere");
            gameObject.transform.SetParent(worldRoot, false);
            gameObject.AddComponent<MeshFilter>().sharedMesh = sphereMesh;
            var renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = materials != null ? materials.Additive : null;
            renderer.enabled = false;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return new SphereFx { Transform = gameObject.transform, Renderer = renderer };
        }

        private LineFx CreateLine()
        {
            var gameObject = new GameObject("Fx Line");
            gameObject.transform.SetParent(worldRoot, false);
            var line = gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.numCapVertices = 2;
            line.alignment = LineAlignment.View;
            line.sharedMaterial = materials != null ? materials.Additive : null;
            line.enabled = false;
            return new LineFx { Line = line };
        }

        private static Mesh BuildSphereMesh()
        {
            const int rings = 8;
            const int segments = 12;
            var vertices = new Vector3[(rings + 1) * segments + 2];
            var triangles = new int[rings * segments * 6 + segments * 6];
            int v = 0;
            for (int y = 0; y <= rings; y++)
            {
                float phi = Mathf.PI * y / rings;
                for (int x = 0; x < segments; x++)
                {
                    float theta = Mathf.PI * 2.0f * x / segments;
                    vertices[v++] = new Vector3(Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(theta));
                }
            }
            int top = v;
            vertices[v++] = Vector3.up;
            int bottom = v;
            vertices[v++] = Vector3.down;
            int t = 0;
            for (int y = 0; y < rings; y++)
            {
                for (int x = 0; x < segments; x++)
                {
                    int a = y * segments + x;
                    int b = y * segments + (x + 1) % segments;
                    int c = (y + 1) * segments + x;
                    int d = (y + 1) * segments + (x + 1) % segments;
                    triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;
                    triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
                }
            }
            for (int x = 0; x < segments; x++)
            {
                int a = x;
                int b = (x + 1) % segments;
                triangles[t++] = top; triangles[t++] = b; triangles[t++] = a;
                int c = rings * segments + x;
                int d = rings * segments + (x + 1) % segments;
                triangles[t++] = bottom; triangles[t++] = c; triangles[t++] = d;
            }
            var mesh = new Mesh { name = "Fx Sphere" };
            mesh.vertices = vertices;
            var colors = new Color[vertices.Length];
            for (int i = 0; i < colors.Length; i++)
                colors[i] = Color.white;
            mesh.colors = colors;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildCubeMesh()
        {
            var mesh = new Mesh { name = "Fx Cube" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, -0.5f, -0.5f),
                new Vector3(0.5f, 0.5f, -0.5f), new Vector3(-0.5f, 0.5f, -0.5f),
                new Vector3(-0.5f, -0.5f, 0.5f), new Vector3(0.5f, -0.5f, 0.5f),
                new Vector3(0.5f, 0.5f, 0.5f), new Vector3(-0.5f, 0.5f, 0.5f)
            };
            mesh.triangles = new[]
            {
                0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7,
                0, 1, 5, 0, 5, 4, 2, 3, 7, 2, 7, 6,
                1, 2, 6, 1, 6, 5, 0, 4, 7, 0, 7, 3
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>Lazily loads the effect materials created by the scene builder.</summary>
    public sealed class CombatFxMaterial
    {
        public Material Additive;
        public Material Alpha;
        public Material Hud;

        public static CombatFxMaterial Load()
        {
            var result = new CombatFxMaterial
            {
                Additive = Resources.Load<Material>("Materials/FxAdditive"),
                Alpha = Resources.Load<Material>("Materials/FxAlpha"),
                Hud = Resources.Load<Material>("Materials/FxHud")
            };
            if (result.Additive == null || result.Alpha == null || result.Hud == null)
            {
                Shader shader = Shader.Find("DuskPatrol/Fx");
                if (shader == null)
                    shader = Shader.Find("Sprites/Default");
                if (result.Additive == null)
                    result.Additive = new Material(shader);
                if (result.Alpha == null)
                    result.Alpha = new Material(shader);
                if (result.Hud == null)
                    result.Hud = new Material(Shader.Find("DuskPatrol/FxHud") != null ? Shader.Find("DuskPatrol/FxHud") : shader);
            }
            return result;
        }
    }
}
