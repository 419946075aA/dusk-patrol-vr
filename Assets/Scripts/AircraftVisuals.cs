using UnityEngine;

namespace DuskPatrol
{
    /// <summary>
    /// Builds the procedural fighter meshes once and shares them (plus their materials) between every
    /// aircraft. Previously each spawned jet rebuilt its mesh and cloned five materials.
    /// </summary>
    public static class AircraftVisuals
    {
        private static JetModel model;
        private static Material[] materials;

        public static GameObject Create(GameObject parent, float scale, bool hideCanopy = false)
        {
            var root = new GameObject("Aircraft Body");
            root.transform.SetParent(parent.transform, false);
            root.transform.localScale = Vector3.one * scale;
            if (model == null)
                model = JetFactory.BuildJet();
            if (materials == null)
                materials = LoadMaterials(model.BodyParts.Length);
            foreach (MeshPart part in model.BodyParts)
            {
                if (hideCanopy && part.MaterialId == 3)
                    continue;
                var piece = new GameObject("Body Part " + part.MaterialId);
                piece.transform.SetParent(root.transform, false);
                piece.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
                var renderer = piece.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = materials[part.MaterialId];
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            return root;
        }

        /// <summary>
        /// Cockpit view: the camera sits inside the fuselage, and the vertex-colour shader renders
        /// back faces (Cull Off), so the player's own airframe would fill the whole screen.
        /// Only a short nose section is kept in front of the eye point, the rest of the hull is skipped.
        /// </summary>
        public static GameObject CreateCockpitNose(GameObject parent, float scale)
        {
            var root = new GameObject("Cockpit Nose");
            root.transform.SetParent(parent.transform, false);
            root.transform.localScale = Vector3.one * scale;
            if (model == null)
                model = JetFactory.BuildJet();
            if (materials == null)
                materials = LoadMaterials(model.BodyParts.Length);
            foreach (MeshPart part in model.BodyParts)
            {
                if (part.MaterialId == 3 || part.MaterialId == 4)
                    continue;
                var piece = new GameObject("Nose Part " + part.MaterialId);
                piece.transform.SetParent(root.transform, false);
                piece.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
                var renderer = piece.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = materials[part.MaterialId];
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            return root;
        }

        private static Material[] LoadMaterials(int count)
        {
            var template = Resources.Load<Material>("Materials/VertexColor");
            var result = new Material[Mathf.Max(count, 5)];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = template != null ? new Material(template) : new Material(Shader.Find("Standard"));
                if (i == 3 || i == 4)
                    result[i].SetFloat("_Emission", 0.45f);
            }
            return result;
        }
    }
}
