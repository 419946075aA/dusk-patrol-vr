using System;
using System.Threading.Tasks;
using UnityEngine;

namespace DuskPatrol
{
    public sealed class WorldEnvironment : MonoBehaviour, IHeightField
    {
        [SerializeField] private Material skyMaterial;

        private static readonly int TerrainTexId = Shader.PropertyToID("_TerrainTex");
        private static readonly int CloudTexId = Shader.PropertyToID("_CloudTex");
        private static readonly int CloudOffId = Shader.PropertyToID("_CloudOff");
        private static readonly int PlaneId = Shader.PropertyToID("_Plane");
        private static readonly int CameraPosId = Shader.PropertyToID("_CameraWorldPos");
        private static readonly int PlaneForwardId = Shader.PropertyToID("_PFwd");
        private static readonly int PlaneRightId = Shader.PropertyToID("_PRight");
        private static readonly int PlaneSpanId = Shader.PropertyToID("_PSpan");
        private static readonly int PlaneScaleId = Shader.PropertyToID("_PSc");
        private static readonly int BlastId = Shader.PropertyToID("_Blast");

        private readonly Vector4[] blasts = new Vector4[6];
        private bool blastDirty;
        private Camera cachedCamera;

        public WorldData Data { get; private set; }
        public bool Ready { get; private set; }

        public float HeightAt(Vector3 position)
        {
            return GroundHeight(position);
        }

        private void Awake()
        {
            if (skyMaterial == null)
                skyMaterial = RenderSettings.skybox;
        }

        private async void Start()
        {
            Application.targetFrameRate = 72;
            for (int i = 0; i < blasts.Length; i++)
                blasts[i] = new Vector4(0.0f, 0.0f, 0.0f, -1.0f);
            if (skyMaterial != null)
                skyMaterial.SetVectorArray(BlastId, blasts);
            try
            {
                Data = await Task.Run(WorldData.Generate);
                if (skyMaterial == null)
                {
                    Debug.LogError("DUSK_WORLD_FAILED missing sky material");
                    return;
                }
                Texture2D terrain = Data.CreateTerrainTexture();
                Texture2D clouds = Data.CreateCloudTexture();
                skyMaterial.SetTexture(TerrainTexId, terrain);
                skyMaterial.SetTexture(CloudTexId, clouds);
                RenderSettings.skybox = skyMaterial;
                Ready = true;
                Debug.Log("DUSK_WORLD_READY");
            }
            catch (Exception exception)
            {
                Debug.LogError("DUSK_WORLD_FAILED " + exception);
            }
        }

        private void Update()
        {
            if (skyMaterial == null)
                return;
            skyMaterial.SetVector(CloudOffId, new Vector4(Time.time * 0.0007f, Time.time * 0.0002f, 0.0f, 0.0f));
            if (blastDirty)
            {
                skyMaterial.SetVectorArray(BlastId, blasts);
                blastDirty = false;
            }
        }

        public void SetPlaneState(FlightModel flight)
        {
            if (skyMaterial == null)
                return;
            FlightBasis basis = flight.GetBasis();
            skyMaterial.SetVector(PlaneId, flight.Position);
            if (cachedCamera == null)
                cachedCamera = Camera.main;
            if (cachedCamera != null)
                skyMaterial.SetVector(CameraPosId, cachedCamera.transform.position + flight.Position);
            skyMaterial.SetVector(PlaneForwardId, -basis.Forward);
            skyMaterial.SetVector(PlaneRightId, basis.Right);
            skyMaterial.SetFloat(PlaneSpanId, Mathf.Abs(Mathf.Cos(flight.Roll + flight.Spin)));
            skyMaterial.SetFloat(PlaneScaleId, 1.3f);
        }

        public void SetBlast(int index, Vector3 position, float age)
        {
            if (index < 0 || index >= blasts.Length)
                return;
            blasts[index] = new Vector4(position.x, position.y, position.z, age);
            blastDirty = true;
        }

        /// <summary>Convenience overload used by missiles and bandit kills (one of the six slots).</summary>
        public void SetBlast(Vector3 position, float age)
        {
            SetBlast(blastCursor, position, age);
            blastCursor = (blastCursor + 1) % blasts.Length;
        }

        private int blastCursor;

        public float GroundHeight(Vector3 position)
        {
            return Data == null ? 0.0f : Data.SampleHeight(position.x, position.z);
        }

        public Vector3 GetAimPoint(Vector3 origin, Vector3 direction)
        {
            for (float distance = 40.0f; distance <= 1800.0f; distance += 20.0f)
            {
                Vector3 point = origin + direction * distance;
                float ground = Mathf.Max(GroundHeight(point), 0.0f);
                if (point.y <= ground)
                {
                    point.y = ground;
                    return point;
                }
            }
            return origin + direction * 1200.0f;
        }
    }
}
