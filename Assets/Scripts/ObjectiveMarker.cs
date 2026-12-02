using UnityEngine;

namespace DuskPatrol
{
    /// <summary>
    /// HUD marker for a mission objective: a diamond over the target, an edge chevron when it is off
    /// screen, and a distance label. Drawn at a fixed 20 m depth so it stays comfortable in VR and is
    /// never hidden by the canopy or terrain.
    /// </summary>
    public sealed class ObjectiveMarker
    {
        private const float Depth = 20.0f;
        private const float HalfWidth = 7.4f;
        private const float HalfHeight = 4.9f;

        private readonly Transform cameraTransform;
        private readonly Transform root;
        private readonly LineRenderer diamond;
        private readonly LineRenderer arrow;
        private readonly TextMesh label;
        private readonly Color color;
        private string lastText;
        private float pulsePhase;

        public bool Valid => root != null;

        public ObjectiveMarker(Transform camera, string name, Color markerColor, float size = 0.95f)
        {
            cameraTransform = camera;
            color = markerColor;
            if (camera == null)
                return;

            var rootObject = new GameObject(name + " Objective Marker");
            root = rootObject.transform;
            root.SetParent(camera, false);
            root.localPosition = new Vector3(0.0f, 0.0f, Depth);

            diamond = rootObject.AddComponent<LineRenderer>();
            diamond.useWorldSpace = false;
            diamond.loop = true;
            diamond.positionCount = 4;
            diamond.widthMultiplier = 0.042f;
            diamond.numCapVertices = 2;
            diamond.sharedMaterial = CombatFxMaterial.Load().Hud;
            diamond.SetPosition(0, new Vector3(0.0f, size, 0.0f));
            diamond.SetPosition(1, new Vector3(size, 0.0f, 0.0f));
            diamond.SetPosition(2, new Vector3(0.0f, -size, 0.0f));
            diamond.SetPosition(3, new Vector3(-size, 0.0f, 0.0f));
            diamond.startColor = color;
            diamond.endColor = color;

            var arrowObject = new GameObject("Edge Arrow");
            arrowObject.transform.SetParent(root, false);
            arrow = arrowObject.AddComponent<LineRenderer>();
            arrow.useWorldSpace = false;
            arrow.loop = false;
            arrow.positionCount = 3;
            arrow.widthMultiplier = 0.05f;
            arrow.numCapVertices = 2;
            arrow.sharedMaterial = CombatFxMaterial.Load().Hud;
            arrow.SetPosition(0, new Vector3(-1.05f, 0.85f, 0.0f));
            arrow.SetPosition(1, new Vector3(0.0f, 0.0f, 0.0f));
            arrow.SetPosition(2, new Vector3(-1.05f, -0.85f, 0.0f));
            arrow.startColor = color;
            arrow.endColor = color;

            label = HudText.Create(root, "Objective Label", new Vector3(0.0f, -1.25f, 0.0f), 0.55f, color);
            rootObject.SetActive(false);
        }

        public void Hide()
        {
            if (root != null && root.gameObject.activeSelf)
                root.gameObject.SetActive(false);
        }

        public void Update(Vector3 virtualPosition, Vector3 playerPosition, string text)
        {
            if (root == null || cameraTransform == null)
                return;
            if (!root.gameObject.activeSelf)
                root.gameObject.SetActive(true);

            Vector3 local = cameraTransform.InverseTransformPoint(virtualPosition - playerPosition);
            Vector3 hud = Project(local, out bool clamped, out float arrowAngle);
            root.localPosition = hud;
            root.localRotation = clamped ? Quaternion.Euler(0.0f, 0.0f, arrowAngle) : Quaternion.identity;
            diamond.enabled = !clamped;
            arrow.enabled = clamped;

            pulsePhase += Time.deltaTime * 4.0f;
            float pulse = 1.0f + Mathf.Sin(pulsePhase) * 0.12f;
            root.localScale = new Vector3(pulse, pulse, 1.0f);

            if (text != lastText)
            {
                lastText = text;
                label.text = text;
            }
            label.transform.localPosition = clamped ? new Vector3(1.35f, 0.0f, 0.0f) : new Vector3(0.0f, -1.25f, 0.0f);
            label.transform.localRotation = clamped ? Quaternion.Euler(0.0f, 0.0f, -arrowAngle) : Quaternion.identity;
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
    }
}
