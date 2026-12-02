using System;
using System.IO;
using System.Linq;
using ByteDance.PICO.XR;
using ByteDance.PICO.XR.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.SpatialTracking;
using UnityEngine.XR;
using UnityEngine.XR.Management;
using Unity.XR.CoreUtils;

namespace DuskPatrol.Editor
{
    public static class DuskPatrolSetup
    {
        private const string PackageId = "com.duskpatrol.vr";
        private const string SmokeScenePath = "Assets/Scenes/Smoke.unity";
        private const string FlightScenePath = "Assets/Scenes/Flight.unity";

        [MenuItem("Dusk Patrol/1. Configure Project", false, 1)]
        public static void MenuConfigure()
        {
            Configure();
        }

        [MenuItem("Dusk Patrol/2. Rebuild Flight Scene", false, 2)]
        public static void MenuRebuildScene()
        {
            Configure();
            CreateFlightScene();
        }

        [MenuItem("Dusk Patrol/3. Build APK", false, 3)]
        public static void MenuBuildApk()
        {
            BuildAndroid();
        }

        public static void Configure()
        {
            EnsureFolder("Assets", "Scenes");
            EnsureFolder("Assets", "XR");

            PlayerSettings.companyName = "caiyuemao";
            PlayerSettings.productName = "Dusk Patrol VR";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, PackageId);
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.runInBackground = true;
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            QualitySettings.antiAliasing = 2;
            EnsureAppIcon();

            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            ConfigurePicoLoader();

            var settings = PXR_Settings.GetSettings();
            if (settings == null)
            {
                const string settingsPath = "Assets/XR/Settings/PXR_Settings.asset";
                settings = AssetDatabase.LoadAssetAtPath<PXR_Settings>(settingsPath);
                if (settings == null)
                {
                    settings = ScriptableObject.CreateInstance<PXR_Settings>();
                    AssetDatabase.CreateAsset(settings, settingsPath);
                    AssetDatabase.SaveAssets();
                }
                EditorBuildSettings.AddConfigObject("ByteDance.PICO.XR.Settings", settings, true);
            }
            settings.appMode = PXR_Settings.AppMode.XR;
            settings.reprojectionMode = PxrReprojectionMode.None;
            EditorUtility.SetDirty(settings);

            var projectConfig = PXR_ProjectSetting.GetProjectConfig();
            projectConfig.isSpatialAdapter = false;
            projectConfig.isDataCollectionDisabled = true;
            projectConfig.latelatching = true;
            PXR_ProjectSetting.SaveAssets();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            PXR_Utils.UpdateSDKSymbols();
            Debug.Log("DUSK_CONFIGURE_OK " + PackageId);
        }

        public static void CreateSmokeScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var originObject = new GameObject("XR Origin");
            originObject.AddComponent<PXR_Manager>();
            var origin = originObject.AddComponent<XROrigin>();
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;

            var cameraFloor = new GameObject("Camera Floor");
            cameraFloor.transform.SetParent(originObject.transform, false);
            origin.CameraFloorOffsetObject = cameraFloor;

            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetParent(cameraFloor.transform, false);
            cameraObject.transform.localPosition = new Vector3(0.0f, 1.2f, 0.0f);
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.035f, 0.045f, 0.09f);
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 10000.0f;
            cameraObject.AddComponent<AudioListener>();
            ConfigureTracking(cameraObject, XRNode.Head);
            origin.Camera = camera;

            CreateController("Left Controller", cameraFloor.transform, XRNode.LeftHand, new Color(0.25f, 0.55f, 1.0f));
            CreateController("Right Controller", cameraFloor.transform, XRNode.RightHand, new Color(1.0f, 0.35f, 0.2f));

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.25f, 0.28f, 0.38f);
            var lightObject = new GameObject("Sun");
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1.0f, 0.78f, 0.58f);
            light.intensity = 1.2f;
            lightObject.transform.rotation = Quaternion.Euler(35.0f, -30.0f, 0.0f);

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(3.0f, 1.0f, 3.0f);
            ground.GetComponent<Renderer>().sharedMaterial = CreateMaterial("Ground", new Color(0.12f, 0.16f, 0.22f));

            var target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            target.name = "Input Target";
            target.transform.position = new Vector3(0.0f, 1.4f, 3.0f);
            var targetRenderer = target.GetComponent<Renderer>();
            targetRenderer.sharedMaterial = CreateMaterial("Target", new Color(0.95f, 0.55f, 0.2f));

            var textObject = new GameObject("Status");
            textObject.transform.position = new Vector3(0.0f, 2.25f, 3.0f);
            var text = textObject.AddComponent<TextMesh>();
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.fontSize = 48;
            text.characterSize = 0.012f;
            text.color = new Color(1.0f, 0.9f, 0.65f);

            var feedback = originObject.AddComponent<SmokeRigFeedback>();
            var serialized = new SerializedObject(feedback);
            serialized.FindProperty("statusText").objectReferenceValue = text;
            serialized.FindProperty("target").objectReferenceValue = target.transform;
            serialized.FindProperty("targetRenderer").objectReferenceValue = targetRenderer;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, SmokeScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(SmokeScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("DUSK_SCENE_OK " + SmokeScenePath);
        }

        public static void CreateFlightScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EnsureFolder("Assets", "Materials");
            EnsureFolder("Assets", "Resources");
            EnsureFolder("Assets/Resources", "Materials");

            var skyMaterial = EnsureMaterialAsset("Assets/Materials/DuskSky.mat", "DuskPatrol/DuskSky");
            var vertexColorMaterial = EnsureMaterialAsset("Assets/Resources/Materials/VertexColor.mat", "DuskPatrol/VertexColor");
            EnsureFxMaterial("FxAdditive", "DuskPatrol/Fx", 1.0f, 1.0f);
            EnsureFxMaterial("FxAlpha", "DuskPatrol/Fx", 5.0f, 10.0f);
            EnsureFxMaterial("FxHud", "DuskPatrol/FxHud", 5.0f, 10.0f);
            RenderSettings.skybox = skyMaterial;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.35f, 0.32f, 0.42f);

            var worldObject = new GameObject("World Environment");
            var environment = worldObject.AddComponent<WorldEnvironment>();
            var environmentSerialized = new SerializedObject(environment);
            environmentSerialized.FindProperty("skyMaterial").objectReferenceValue = skyMaterial;
            environmentSerialized.ApplyModifiedPropertiesWithoutUndo();
            var worldRoot = new GameObject("World Objects").transform;
            worldRoot.position = Vector3.zero;

            var flightRoot = new GameObject("Flight Rig");
            flightRoot.transform.position = new Vector3(900.0f, 430.0f, 1500.0f);
            var manager = flightRoot.AddComponent<PXR_Manager>();
            manager.openMRC = false;
            manager.foveationLevel = FoveationLevel.Med;
            manager.foveatedRenderingMode = ByteDance.PICO.XR.FoveatedRenderingMode.FixedFoveatedRendering;
            flightRoot.AddComponent<PerformanceMonitor>();
            var flight = flightRoot.AddComponent<FlightController>();
            var music = flightRoot.AddComponent<AudioSource>();
            music.clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/theme.wav");
            music.loop = true;
            music.playOnAwake = true;
            music.volume = 0.2f;
            music.spatialBlend = 0.0f;
            flightRoot.AddComponent<AudioDirector>();
            flightRoot.AddComponent<CombatFx>();
            var missiles = flightRoot.AddComponent<MissileSystem>();
            var enemies = flightRoot.AddComponent<EnemyManager>();
            var escorts = flightRoot.AddComponent<EscortManager>();
            flightRoot.AddComponent<EnemyIndicatorSystem>();
            var targetLock = flightRoot.AddComponent<TargetLockSystem>();
            var mission = flightRoot.AddComponent<MissionController>();
            flightRoot.AddComponent<CockpitDisplay>();
            flightRoot.AddComponent<DeviceDebug>();
            var gameFlow = flightRoot.AddComponent<GameFlowController>();
            flightRoot.AddComponent<SquadCommandSystem>();

            var originObject = new GameObject("XR Origin");
            originObject.transform.SetParent(flightRoot.transform, false);
            originObject.transform.localPosition = new Vector3(0.0f, 1.0f, 5.59f);
            originObject.transform.localRotation = Quaternion.Euler(10.9f, 0.0f, 0.0f);
            var origin = originObject.AddComponent<XROrigin>();
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;

            var cameraFloor = new GameObject("Camera Floor");
            cameraFloor.transform.SetParent(originObject.transform, false);
            origin.CameraFloorOffsetObject = cameraFloor;
            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetParent(cameraFloor.transform, false);
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.nearClipPlane = 0.08f;
            camera.farClipPlane = 10000.0f;
            cameraObject.AddComponent<AudioListener>();
            ConfigureTracking(cameraObject, XRNode.Head);
            origin.Camera = camera;
            CreateController("Left Controller", cameraFloor.transform, XRNode.LeftHand, new Color(0.25f, 0.55f, 1.0f));
            var rightController = CreateController("Right Controller", cameraFloor.transform, XRNode.RightHand, new Color(1.0f, 0.35f, 0.2f));

            var lightObject = new GameObject("Sun");
            var sunlight = lightObject.AddComponent<Light>();
            sunlight.type = LightType.Directional;
            sunlight.color = new Color(1.0f, 0.76f, 0.56f);
            sunlight.intensity = 1.1f;
            sunlight.shadows = LightShadows.None;
            lightObject.transform.rotation = Quaternion.Euler(27.0f, -48.0f, 0.0f);

            var trim = CreateMaterial("Cockpit Trim", new Color(0.20f, 0.22f, 0.30f));
            // The instrument panel is drawn by CockpitDisplay on a world-space canvas. Solid cockpit
            // boxes kept clipping into the eye line, so the shell is intentionally left open.

            var stick = CreateCockpitCube(flightRoot.transform, "Control Stick", new Vector3(-0.45f, 1.35f, 6.0f), new Vector3(0.07f, 0.35f, 0.07f), trim);
            var throttle = CreateCockpitCube(flightRoot.transform, "Throttle", new Vector3(0.55f, 1.35f, 6.0f), new Vector3(0.08f, 0.3f, 0.08f), trim);

            var flightSerialized = new SerializedObject(flight);
            flightSerialized.FindProperty("environment").objectReferenceValue = environment;
            flightSerialized.FindProperty("xrOrigin").objectReferenceValue = origin;
            flightSerialized.FindProperty("worldRoot").objectReferenceValue = worldRoot;
            flightSerialized.FindProperty("controlStick").objectReferenceValue = stick.transform;
            flightSerialized.FindProperty("throttle").objectReferenceValue = throttle.transform;
            flightSerialized.ApplyModifiedPropertiesWithoutUndo();

            var gameFlowSerialized = new SerializedObject(gameFlow);
            gameFlowSerialized.FindProperty("mission").objectReferenceValue = mission;
            gameFlowSerialized.FindProperty("flight").objectReferenceValue = flight;
            gameFlowSerialized.FindProperty("enemies").objectReferenceValue = enemies;
            gameFlowSerialized.FindProperty("rightController").objectReferenceValue = rightController.transform;
            gameFlowSerialized.ApplyModifiedPropertiesWithoutUndo();

            var missileSerialized = new SerializedObject(missiles);
            missileSerialized.FindProperty("flight").objectReferenceValue = flight;
            missileSerialized.FindProperty("environment").objectReferenceValue = environment;
            missileSerialized.FindProperty("worldRoot").objectReferenceValue = worldRoot;
            missileSerialized.FindProperty("enemies").objectReferenceValue = enemies;
            missileSerialized.FindProperty("targetLock").objectReferenceValue = targetLock;
            missileSerialized.ApplyModifiedPropertiesWithoutUndo();

            var enemySerialized = new SerializedObject(enemies);
            enemySerialized.FindProperty("flight").objectReferenceValue = flight;
            enemySerialized.FindProperty("environment").objectReferenceValue = environment;
            enemySerialized.FindProperty("worldRoot").objectReferenceValue = worldRoot;
            enemySerialized.FindProperty("escorts").objectReferenceValue = escorts;
            enemySerialized.ApplyModifiedPropertiesWithoutUndo();

            var escortSerialized = new SerializedObject(escorts);
            escortSerialized.FindProperty("flight").objectReferenceValue = flight;
            escortSerialized.FindProperty("enemies").objectReferenceValue = enemies;
            escortSerialized.FindProperty("worldRoot").objectReferenceValue = worldRoot;
            escortSerialized.ApplyModifiedPropertiesWithoutUndo();

            var missionSerialized = new SerializedObject(mission);
            missionSerialized.FindProperty("flight").objectReferenceValue = flight;
            missionSerialized.FindProperty("environment").objectReferenceValue = environment;
            missionSerialized.FindProperty("worldRoot").objectReferenceValue = worldRoot;
            missionSerialized.FindProperty("missiles").objectReferenceValue = missiles;
            missionSerialized.FindProperty("enemies").objectReferenceValue = enemies;
            missionSerialized.FindProperty("escorts").objectReferenceValue = escorts;
            missionSerialized.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, FlightScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(FlightScenePath, true) };
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("DUSK_FLIGHT_SCENE_OK " + FlightScenePath);
        }

        public static void BuildAndroid()
        {
            if (!File.Exists(FlightScenePath))
                CreateFlightScene();
            EnsureCockpitMaterials();
            EnsureAppIcon();
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(FlightScenePath, true) };
            Directory.CreateDirectory("Build");
            var options = new BuildPlayerOptions
            {
                scenes = new[] { FlightScenePath },
                locationPathName = Path.GetFullPath("Build/DuskPatrolVR-Flight.apk"),
                target = BuildTarget.Android,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
                throw new Exception("Android build failed: " + report.summary.result);
            Debug.Log("DUSK_BUILD_OK " + options.locationPathName);
        }

        /// <summary>One-shot entry point: configure, rebuild the scene and produce the APK.</summary>
        public static void BuildAll()
        {
            Configure();
            CreateFlightScene();
            BuildAndroid();
        }

        /// <summary>Configure player settings (MSAA, graphics API, XR loader) and build without touching the scene.</summary>
        public static void ConfigureAndBuild()
        {
            Configure();
            BuildAndroid();
        }

        private static void CreateFxMaterial(string name, string shaderName, float srcBlend, float dstBlend)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogWarning("DUSK_FX_SHADER_MISSING " + shaderName);
                shader = Shader.Find("DuskPatrol/Fx");
            }
            var material = new Material(shader);
            material.SetFloat("_SrcBlend", srcBlend);
            material.SetFloat("_DstBlend", dstBlend);
            material.SetColor("_Color", Color.white);
            AssetDatabase.CreateAsset(material, "Assets/Resources/Materials/" + name + ".mat");
        }

        /// <summary>
        /// Reuse an existing material asset instead of recreating it. Recreating assets that the scene
        /// already references leaves broken file references and produced a corrupt level0 in the APK.
        /// </summary>
        private static void EnsureFxMaterial(string name, string shaderName, float srcBlend, float dstBlend)
        {
            string path = "Assets/Resources/Materials/" + name + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                Shader wanted = Shader.Find(shaderName);
                if (wanted != null && existing.shader != wanted)
                {
                    existing.shader = wanted;
                    EditorUtility.SetDirty(existing);
                }
                existing.SetFloat("_SrcBlend", srcBlend);
                existing.SetFloat("_DstBlend", dstBlend);
                existing.SetColor("_Color", Color.white);
                EditorUtility.SetDirty(existing);
                return;
            }
            CreateFxMaterial(name, shaderName, srcBlend, dstBlend);
        }

        private static Material EnsureMaterialAsset(string path, string shaderName)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
                return existing;
            Shader shader = Shader.Find(shaderName);
            var material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>
        /// Resource materials used by the runtime cockpit shell (CockpitShell.cs). They live in
        /// Resources so they are always included in the player build.
        /// </summary>
        /// <summary>Applies the generated launcher icon so PICO users see it after install.</summary>
        private static void EnsureAppIcon()
        {
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/AppIcon/icon_1024.png");
            if (icon == null)
            {
                Debug.LogWarning("DUSK_ICON_MISSING");
                return;
            }
            try
            {
                PlayerSettings.SetIcons(NamedBuildTarget.Android, new[] { icon }, IconKind.Application);
                Debug.Log("DUSK_ICON_OK " + icon.width + "x" + icon.height);
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning("DUSK_ICON_FAILED " + exception.Message);
            }
        }
        private static void EnsureCockpitMaterials()
        {
            EnsureFolder("Assets", "Resources");
            EnsureFolder("Assets/Resources", "Materials");
            EnsureColorMaterial("CockpitDark", new Color(0.075f, 0.08f, 0.115f));
            EnsureColorMaterial("CockpitTrim", new Color(0.21f, 0.23f, 0.31f));
        }

        private static void EnsureColorMaterial(string name, Color color)
        {
            string path = "Assets/Resources/Materials/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Standard"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.color = color;
            material.SetFloat("_Glossiness", 0.25f);
            material.SetFloat("_Metallic", 0.15f);
            EditorUtility.SetDirty(material);
        }

        private static GameObject CreateCockpitCube(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
        {
            var gameObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            gameObject.name = name;
            gameObject.transform.SetParent(parent, false);
            gameObject.transform.localPosition = position;
            gameObject.transform.localScale = scale;
            gameObject.GetComponent<Renderer>().sharedMaterial = material;
            UnityEngine.Object.DestroyImmediate(gameObject.GetComponent<Collider>());
            return gameObject;
        }

        private static void ConfigurePicoLoader()
        {
            var buildTargetSettings = AssetDatabase.FindAssets("t:XRGeneralSettingsPerBuildTarget")
                .Select(guid => AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(AssetDatabase.GUIDToAssetPath(guid)))
                .FirstOrDefault();
            if (buildTargetSettings == null)
            {
                buildTargetSettings = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(buildTargetSettings, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
            }

            var generalSettings = buildTargetSettings.SettingsForBuildTarget(BuildTargetGroup.Android);
            if (generalSettings == null)
            {
                generalSettings = ScriptableObject.CreateInstance<XRGeneralSettings>();
                AssetDatabase.AddObjectToAsset(generalSettings, buildTargetSettings);
                buildTargetSettings.SetSettingsForBuildTarget(BuildTargetGroup.Android, generalSettings);
                generalSettings.Manager = ScriptableObject.CreateInstance<XRManagerSettings>();
                AssetDatabase.AddObjectToAsset(generalSettings.Manager, buildTargetSettings);
            }

            if (generalSettings.Manager != null)
            {
                while (generalSettings.Manager.activeLoaders.Count > 0)
                {
                    var loaderName = generalSettings.Manager.activeLoaders[0].GetType().FullName;
                    XRPackageMetadataStore.RemoveLoader(generalSettings.Manager, loaderName, BuildTargetGroup.Android);
                }
                XRPackageMetadataStore.AssignLoader(generalSettings.Manager, "ByteDance.PICO.XR.PXR_Loader", BuildTargetGroup.Android);
                EditorUtility.SetDirty(generalSettings.Manager);
                EditorUtility.SetDirty(generalSettings);
                EditorUtility.SetDirty(buildTargetSettings);
            }
        }

        private static void ConfigureTracking(GameObject gameObject, XRNode node)
        {
            var driver = gameObject.AddComponent<TrackedPoseDriver>();
            if (node == XRNode.Head)
                driver.SetPoseSource(TrackedPoseDriver.DeviceType.GenericXRDevice, TrackedPoseDriver.TrackedPose.Center);
            else
                driver.SetPoseSource(TrackedPoseDriver.DeviceType.GenericXRController,
                    node == XRNode.LeftHand ? TrackedPoseDriver.TrackedPose.LeftPose : TrackedPoseDriver.TrackedPose.RightPose);
            driver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
            driver.updateType = TrackedPoseDriver.UpdateType.BeforeRender;
        }

        private static GameObject CreateController(string name, Transform parent, XRNode node, Color color)
        {
            var controller = new GameObject(name);
            controller.transform.SetParent(parent, false);
            ConfigureTracking(controller, node);
            // No visible controller mesh: a tracked cube floating next to the canopy breaks the cockpit
            // illusion (and blocks a corner of the view). The menu pointer line is the only visual.
            return controller;
        }

        private static Material CreateMaterial(string name, Color color)
        {
            EnsureFolder("Assets", "Materials");
            string path = "Assets/Materials/" + name + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                existing.color = color;
                EditorUtility.SetDirty(existing);
                return existing;
            }
            var material = new Material(Shader.Find("Standard")) { color = color };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void EnsureFolder(string parent, string name)
        {
            var path = parent + "/" + name;
            if (!AssetDatabase.IsValidFolder(path))
                AssetDatabase.CreateFolder(parent, name);
        }
    }
}
