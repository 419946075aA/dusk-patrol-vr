using UnityEngine;

namespace DuskPatrol
{
    /// <summary>Shared helper for world-space TextMesh labels plus a translucent backing plate.</summary>
    public static class HudText
    {
        private static Font cachedFont;
        private static Material backingMaterial;
        private static Mesh quadMesh;

        public static Font Font
        {
            get
            {
                if (cachedFont == null)
                {
                    cachedFont = Resources.Load<Font>("Menu/NotoSansSC");
                    if (cachedFont == null)
                        cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                }
                return cachedFont;
            }
        }

        public static TextMesh Create(Transform parent, string name, Vector3 localPosition, float height, Color color, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var gameObject = new GameObject(name);
            gameObject.transform.SetParent(parent, false);
            gameObject.transform.localPosition = localPosition;
            var text = gameObject.AddComponent<TextMesh>();
            // TextMesh world height is roughly fontSize * characterSize * 0.1.
            const int fontSize = 64;
            text.fontSize = fontSize;
            text.characterSize = Mathf.Max(0.002f, height / (fontSize * 0.1f));
            text.anchor = anchor;
            text.alignment = anchor == TextAnchor.MiddleLeft ? TextAlignment.Left : TextAlignment.Center;
            text.color = color;
            Font font = Font;
            if (font != null)
            {
                text.font = font;
                var renderer = gameObject.GetComponent<MeshRenderer>();
                if (renderer != null)
                    renderer.sharedMaterial = font.material;
            }
            return text;
        }

        /// <summary>
        /// Creates a soft dark plate behind a HUD label so text stays readable against the bright sky.
        /// The plate faces the viewer (it lives on the camera) and renders just behind the glyphs.
        /// </summary>
        public static GameObject CreateBacking(Transform parent, string name, Vector3 localPosition, float width, float height, float alpha = 0.22f)
        {
            var gameObject = new GameObject(name);
            gameObject.transform.SetParent(parent, false);
            gameObject.transform.localPosition = localPosition;
            gameObject.transform.localScale = new Vector3(width, height, 1.0f);
            gameObject.AddComponent<MeshFilter>().sharedMesh = QuadMesh;
            var renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = BackingMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var block = new MaterialPropertyBlock();
            block.SetColor(Shader.PropertyToID("_Color"), new Color(0.03f, 0.05f, 0.08f, alpha));
            renderer.SetPropertyBlock(block);
            return gameObject;
        }

        private static Material BackingMaterial
        {
            get
            {
                if (backingMaterial == null)
                    backingMaterial = CombatFxMaterial.Load().Alpha;
                return backingMaterial;
            }
        }

        private static Mesh QuadMesh
        {
            get
            {
                if (quadMesh == null)
                {
                    quadMesh = new Mesh { name = "Hud Backing Quad" };
                    quadMesh.vertices = new[]
                    {
                        new Vector3(-0.5f, -0.5f, 0.0f),
                        new Vector3(0.5f, -0.5f, 0.0f),
                        new Vector3(0.5f, 0.5f, 0.0f),
                        new Vector3(-0.5f, 0.5f, 0.0f)
                    };
                    quadMesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
                    quadMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                    quadMesh.RecalculateBounds();
                }
                return quadMesh;
            }
        }
    }
}
