using UnityEngine;

namespace DuskPatrol
{
    /// <summary>Handles to the cockpit warning lamps so the HUD can drive their colour and blink.</summary>
    public sealed class CockpitLamps
    {
        public MeshRenderer Caution;
        public MeshRenderer Lock;
        public MeshRenderer Sys;
        public GameObject Root;
    }

    /// <summary>
    /// Builds the visible cockpit interior at runtime: canopy A-pillars, top arch, side window sills,
    /// console boxes with knobs and switches, an instrument-panel bezel with warning lamps, and
    /// stick/throttle grips. Everything frames the view without blocking the sight line.
    /// The whole shell lives under one root so chase view can hide it in one call.
    /// </summary>
    public static class CockpitShell
    {
        public static CockpitLamps Build(Transform rig)
        {
            var lamps = new CockpitLamps();
            if (rig == null)
                return lamps;
            var dark = Resources.Load<Material>("Materials/CockpitDark");
            var trim = Resources.Load<Material>("Materials/CockpitTrim");
            var glow = Resources.Load<Material>("Materials/FxAdditive");
            if (dark == null || trim == null)
                return lamps;

            var rootObject = new GameObject("Cockpit Shell");
            rootObject.transform.SetParent(rig, false);
            lamps.Root = rootObject;
            Transform root = rootObject.transform;

            // Canopy frame.
            CreateBox(root, "Canopy Left", new Vector3(-1.02f, 2.55f, 6.95f), new Vector3(0.055f, 1.5f, 0.075f), trim);
            CreateBox(root, "Canopy Right", new Vector3(1.02f, 2.55f, 6.95f), new Vector3(0.055f, 1.5f, 0.075f), trim);
            CreateBox(root, "Canopy Top", new Vector3(0.0f, 3.32f, 7.05f), new Vector3(2.1f, 0.055f, 0.075f), trim);
            CreateBox(root, "Canopy Left Diag", new Vector3(-0.62f, 3.18f, 7.0f), new Vector3(0.9f, 0.05f, 0.07f), trim, new Vector3(0.0f, 0.0f, -16.0f));
            CreateBox(root, "Canopy Right Diag", new Vector3(0.62f, 3.18f, 7.0f), new Vector3(0.9f, 0.05f, 0.07f), trim, new Vector3(0.0f, 0.0f, 16.0f));

            // Side window sills just below the eye line.
            CreateBox(root, "Sill Left", new Vector3(-1.0f, 2.16f, 6.85f), new Vector3(0.22f, 0.05f, 1.5f), trim);
            CreateBox(root, "Sill Right", new Vector3(1.0f, 2.16f, 6.85f), new Vector3(0.22f, 0.05f, 1.5f), trim);

            // Console boxes.
            CreateBox(root, "Console Left", new Vector3(-0.98f, 2.02f, 6.75f), new Vector3(0.26f, 0.34f, 1.25f), dark);
            CreateBox(root, "Console Right", new Vector3(0.98f, 2.02f, 6.75f), new Vector3(0.26f, 0.34f, 1.25f), dark);
            CreateBox(root, "Console Left Trim", new Vector3(-0.98f, 2.20f, 6.75f), new Vector3(0.28f, 0.03f, 1.25f), trim);
            CreateBox(root, "Console Right Trim", new Vector3(0.98f, 2.20f, 6.75f), new Vector3(0.28f, 0.03f, 1.25f), trim);

            // Console detail: three rotary knobs on the left, two switch paddles on the right.
            for (int i = 0; i < 3; i++)
            {
                CreateBox(root, "Knob " + i, new Vector3(-1.09f, 2.10f, 6.35f + i * 0.17f), new Vector3(0.045f, 0.045f, 0.045f), trim,
                    new Vector3(0.0f, 0.0f, 35.0f + i * 25.0f));
            }
            CreateBox(root, "Switch A", new Vector3(1.06f, 2.12f, 6.45f), new Vector3(0.02f, 0.07f, 0.02f), trim, new Vector3(18.0f, 0.0f, 0.0f));
            CreateBox(root, "Switch B", new Vector3(1.06f, 2.12f, 6.62f), new Vector3(0.02f, 0.07f, 0.02f), trim, new Vector3(-18.0f, 0.0f, 0.0f));

            // Instrument panel bezel with a raised glare shield.
            CreateBox(root, "Panel Bezel", new Vector3(0.0f, 1.52f, 6.45f), new Vector3(1.12f, 0.30f, 0.05f), dark);
            CreateBox(root, "Panel Glare Shield", new Vector3(0.0f, 1.74f, 6.36f), new Vector3(1.16f, 0.05f, 0.20f), trim);
            CreateBox(root, "Panel Top Rail", new Vector3(0.0f, 1.66f, 6.42f), new Vector3(1.14f, 0.035f, 0.05f), trim);

            // Warning lamps on the glare shield: master caution / lock / sys.
            lamps.Caution = CreateLamp(root, "Lamp Caution", new Vector3(-0.34f, 1.78f, 6.30f), glow);
            lamps.Lock = CreateLamp(root, "Lamp Lock", new Vector3(-0.20f, 1.78f, 6.30f), glow);
            lamps.Sys = CreateLamp(root, "Lamp Sys", new Vector3(-0.06f, 1.78f, 6.30f), glow);

            // Stick and throttle grips, so the hands have something to sit on.
            CreateBox(root, "Stick Grip", new Vector3(-0.42f, 1.62f, 6.55f), new Vector3(0.05f, 0.22f, 0.05f), trim);
            CreateBox(root, "Throttle Grip", new Vector3(0.42f, 1.66f, 6.55f), new Vector3(0.09f, 0.16f, 0.09f), trim);
            return lamps;
        }

        private static void CreateBox(Transform parent, string name, Vector3 position, Vector3 scale, Material material, Vector3? euler = null)
        {
            var gameObject = new GameObject(name);
            gameObject.transform.SetParent(parent, false);
            gameObject.transform.localPosition = position;
            gameObject.transform.localScale = scale;
            if (euler.HasValue)
                gameObject.transform.localRotation = Quaternion.Euler(euler.Value);
            gameObject.AddComponent<MeshFilter>().sharedMesh = CubeMesh;
            var renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static MeshRenderer CreateLamp(Transform parent, string name, Vector3 position, Material material)
        {
            var gameObject = new GameObject(name);
            gameObject.transform.SetParent(parent, false);
            gameObject.transform.localPosition = position;
            gameObject.transform.localScale = new Vector3(0.055f, 0.03f, 0.012f);
            gameObject.AddComponent<MeshFilter>().sharedMesh = CubeMesh;
            var renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        private static Mesh cubeMesh;

        private static Mesh CubeMesh
        {
            get
            {
                if (cubeMesh == null)
                {
                    var gameObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    cubeMesh = gameObject.GetComponent<MeshFilter>().sharedMesh;
                    Object.Destroy(gameObject);
                }
                return cubeMesh;
            }
        }
    }
}
