using System.Text;
using UnityEngine;

namespace DuskPatrol
{
    /// <summary>
    /// Head-up target designators: a diamond over every visible bandit plus edge chevrons for contacts
    /// outside the field of view. All labels are drawn at a fixed 20 m depth for VR comfort.
    /// </summary>
    public sealed class EnemyIndicatorSystem : MonoBehaviour
    {
        private sealed class Marker
        {
            public GameObject Root;
            public Transform Transform;
            public LineRenderer Diamond;
            public LineRenderer Arrow;
            public TextMesh Label;
            public float NextLabelTime;
            public string CachedText;
        }

        [SerializeField] private EnemyManager enemies;
        [SerializeField] private FlightController flight;

        private const float Depth = 20.0f;
        private const float HalfWidth = 7.4f;
        private const float HalfHeight = 4.9f;
        private const float MarkerSize = 0.55f;

        private readonly Marker[] markers = new Marker[8];
        private readonly StringBuilder builder = new StringBuilder(256);
        private TextMesh summaryText;
        private Camera cachedCamera;
        private Material hudMaterial;
        private float nextSummary;

        private void Awake()
        {
            if (enemies == null)
                enemies = Rig.Find<EnemyManager>(this);
            if (flight == null)
                flight = Rig.Find<FlightController>(this);
        }

        private void Start()
        {
            cachedCamera = flight != null ? flight.GetCamera() : Camera.main;
            if (cachedCamera == null)
                return;
            hudMaterial = CombatFxMaterial.Load().Hud;
            for (int i = 0; i < markers.Length; i++)
                markers[i] = CreateMarker(i);
            summaryText = HudText.Create(cachedCamera.transform, "Contact Summary", new Vector3(0.0f, -5.2f, Depth), 0.55f, new Color(1.0f, 0.86f, 0.5f));
            summaryText.anchor = TextAnchor.MiddleCenter;
            HudText.CreateBacking(cachedCamera.transform, "Contact Backing", new Vector3(0.0f, -5.2f, Depth + 0.06f), 13.0f, 0.8f, 0.18f);
        }

        private void LateUpdate()
        {
            if (Time.timeScale <= 0.0f || cachedCamera == null || flight == null || enemies == null)
                return;
            float now = Time.unscaledTime;
            int alive = 0;
            int nearest = int.MaxValue;
            builder.Length = 0;

            for (int i = 0; i < markers.Length; i++)
            {
                Marker marker = markers[i];
                EnemyAircraft enemy = i < enemies.Enemies.Count ? enemies.Enemies[i] : null;
                if (enemy == null || !enemy.IsAlive)
                {
                    if (marker.Root.activeSelf)
                        marker.Root.SetActive(false);
                    continue;
                }
                alive++;
                Vector3 relative = enemy.Position - flight.Model.Position;
                float distance = relative.magnitude;
                nearest = Mathf.Min(nearest, Mathf.RoundToInt(distance));
                Vector3 local = cachedCamera.transform.InverseTransformPoint(relative);
                Vector3 hud = Project(local, out bool clamped, out float arrowAngle);
                marker.Transform.localPosition = hud;
                marker.Transform.localRotation = clamped ? Quaternion.Euler(0.0f, 0.0f, arrowAngle) : Quaternion.identity;
                if (!marker.Root.activeSelf)
                    marker.Root.SetActive(true);
                Color color = enemy.Class == BanditClass.Ace ? new Color(1.0f, 0.25f, 0.55f)
                    : enemy.Class == BanditClass.Sniper ? new Color(1.0f, 0.55f, 0.12f)
                    : new Color(1.0f, 0.32f, 0.22f);
                marker.Diamond.enabled = !clamped;
                marker.Arrow.enabled = clamped;
                marker.Diamond.startColor = color;
                marker.Diamond.endColor = color;
                marker.Arrow.startColor = color;
                marker.Arrow.endColor = color;

                if (now >= marker.NextLabelTime)
                {
                    marker.NextLabelTime = now + 0.2f;
                    string tag = enemy.Class == BanditClass.Ace ? "ACE" : "B" + (i + 1);
                    string text = tag + " " + Mathf.RoundToInt(distance) + "m";
                    if (text != marker.CachedText)
                    {
                        marker.CachedText = text;
                        marker.Label.text = text;
                    }
                    marker.Label.color = color;
                    marker.Label.transform.localPosition = clamped ? new Vector3(0.95f, 0.0f, 0.0f) : new Vector3(0.0f, -0.85f, 0.0f);
                    // Keep the label readable: the marker root is rotated towards the edge, so the
                    // label counter-rotates to stay horizontal.
                    marker.Label.transform.localRotation = clamped ? Quaternion.Euler(0.0f, 0.0f, -arrowAngle) : Quaternion.identity;
                }

                if (now >= nextSummary && distance < 2600.0f)
                {
                    float bearing = Mathf.Atan2(local.x, Mathf.Max(local.z, 0.01f)) * Mathf.Rad2Deg;
                    float elevation = Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg;
                    if (builder.Length > 0)
                        builder.Append("   ");
                    builder.Append("B").Append(i + 1).Append(' ');
                    if (Mathf.Abs(bearing) < 20.0f)
                        builder.Append("前");
                    else if (bearing > 0.0f)
                        builder.Append("右");
                    else
                        builder.Append("左");
                    if (Mathf.Abs(elevation) > 12.0f)
                        builder.Append(elevation > 0.0f ? "上" : "下");
                    builder.Append(' ').Append(Mathf.RoundToInt(distance)).Append('m');
                }
            }

            if (now >= nextSummary)
            {
                nextSummary = now + 0.25f;
                if (summaryText != null)
                {
                    string prefix = alive > 0 ? "敌机 " + alive + " 架   最近 " + nearest + "m   " : "空域安全";
                    summaryText.text = prefix + builder.ToString();
                }
            }
        }

        private Vector3 Project(Vector3 local, out bool clamped, out float arrowAngle)
        {
            if (local.z <= 1.0f)
            {
                Vector2 behind = new Vector2(local.x, local.y);
                if (behind.sqrMagnitude < 0.0001f)
                    behind = new Vector2(0.0f, -1.0f);
                behind.Normalize();
                arrowAngle = Mathf.Atan2(behind.y, behind.x) * Mathf.Rad2Deg;
                clamped = true;
                return new Vector3(behind.x * HalfWidth, behind.y * HalfHeight, Depth);
            }
            float x = local.x / local.z * Depth;
            float y = local.y / local.z * Depth;
            arrowAngle = Mathf.Atan2(y, x) * Mathf.Rad2Deg;
            bool outside = Mathf.Abs(x) > HalfWidth || Mathf.Abs(y) > HalfHeight;
            if (outside)
            {
                float scale = Mathf.Min(HalfWidth / Mathf.Max(Mathf.Abs(x), 0.001f), HalfHeight / Mathf.Max(Mathf.Abs(y), 0.001f));
                x *= scale;
                y *= scale;
            }
            clamped = outside;
            return new Vector3(x, y, Depth);
        }

        private Marker CreateMarker(int index)
        {
            var root = new GameObject("Hud Contact " + (index + 1));
            root.transform.SetParent(cachedCamera.transform, false);
            root.transform.localPosition = new Vector3(0.0f, 0.0f, Depth);

            var diamond = root.AddComponent<LineRenderer>();
            diamond.useWorldSpace = false;
            diamond.loop = true;
            diamond.positionCount = 4;
            diamond.widthMultiplier = 0.02f;
            diamond.numCapVertices = 2;
            diamond.sharedMaterial = hudMaterial;
            diamond.SetPosition(0, new Vector3(0.0f, MarkerSize, 0.0f));
            diamond.SetPosition(1, new Vector3(MarkerSize, 0.0f, 0.0f));
            diamond.SetPosition(2, new Vector3(0.0f, -MarkerSize, 0.0f));
            diamond.SetPosition(3, new Vector3(-MarkerSize, 0.0f, 0.0f));
            diamond.enabled = false;

            var arrowObject = new GameObject("Edge Arrow");
            arrowObject.transform.SetParent(root.transform, false);
            var arrow = arrowObject.AddComponent<LineRenderer>();
            arrow.useWorldSpace = false;
            arrow.loop = false;
            arrow.positionCount = 3;
            arrow.widthMultiplier = 0.02f;
            arrow.numCapVertices = 2;
            arrow.sharedMaterial = hudMaterial;
            arrow.SetPosition(0, new Vector3(-0.55f, 0.42f, 0.0f));
            arrow.SetPosition(1, new Vector3(0.0f, 0.0f, 0.0f));
            arrow.SetPosition(2, new Vector3(-0.55f, -0.42f, 0.0f));
            arrow.enabled = false;

            TextMesh label = HudText.Create(root.transform, "Contact Label", new Vector3(0.0f, -0.85f, 0.0f), 0.42f, Color.white);
            label.anchor = TextAnchor.MiddleCenter;

            return new Marker
            {
                Root = root,
                Transform = root.transform,
                Diamond = diamond,
                Arrow = arrow,
                Label = label
            };
        }
    }
}
