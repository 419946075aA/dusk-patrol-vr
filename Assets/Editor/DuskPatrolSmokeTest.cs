using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DuskPatrol.Editor
{
    /// <summary>
    /// Headless gameplay smoke test (no headset needed): open the generated scene, wait for the
    /// procedural world, force-start a dogfight, run for a while and validate the render-space
    /// convention plus the absence of runtime exceptions.
    ///
    /// Usage:
    ///   Unity.exe -batchmode -projectPath F:\dusk-patrol-vr
    ///             -executeMethod DuskPatrol.Editor.DuskPatrolSmokeTest.Run
    ///             -logFile Logs/smoke.log
    /// </summary>
    [InitializeOnLoad]
    public static class DuskPatrolSmokeTest
    {
        private const string SessionKey = "DuskPatrolSmokeActive";
        private const float Runtime = 12.0f;

        private static readonly StringBuilder report = new StringBuilder();
        private static float startTime = -1.0f;
        private static float waitStart = -1.0f;
        private static int exceptionCount;
        private static int errorCount;
        private static string lastError = string.Empty;
        private static bool playEntered;
        private static bool validationPassed;
        private static bool evaluated;

        static DuskPatrolSmokeTest()
        {
            EditorApplication.delayCall += OnEditorLoaded;
        }

        private static void OnEditorLoaded()
        {
            if (!SessionState.GetBool(SessionKey, false))
                return;
            if (!EditorApplication.isPlaying)
                return;
            playEntered = true;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            Debug.Log("DUSK_SMOKE_RESUME");
        }

        public static void Run()
        {
            SessionState.SetBool(SessionKey, false);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene("Assets/Scenes/Flight.unity", OpenSceneMode.Single);
            Application.logMessageReceived += OnLog;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            SessionState.SetBool(SessionKey, true);
            Debug.Log("DUSK_SMOKE_BEGIN");
            EditorApplication.EnterPlaymode();
        }

        private static void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Exception)
            {
                exceptionCount++;
                lastError = condition;
            }
            else if (type == LogType.Error)
            {
                errorCount++;
                if (string.IsNullOrEmpty(lastError))
                    lastError = condition;
            }
        }

        private static void Tick()
        {
            if (!EditorApplication.isPlaying)
            {
                if (playEntered)
                    Finish(false, "playmode-exited");
                return;
            }
            playEntered = true;
            if (Time.frameCount < 3)
                return;

            WorldEnvironment environment = Object.FindObjectOfType<WorldEnvironment>();
            FlightController flight = Object.FindObjectOfType<FlightController>();
            if (environment == null || flight == null)
                return;

            if (startTime < 0.0f)
            {
                if (waitStart < 0.0f)
                    waitStart = Time.realtimeSinceStartup;
                if (Time.realtimeSinceStartup - waitStart > 120.0f)
                {
                    Finish(false, "world-timeout");
                    return;
                }
                if (!environment.Ready)
                    return;
                MissionController mission = Object.FindObjectOfType<MissionController>();
                if (mission != null)
                {
                    Time.timeScale = 1.0f;
                    mission.enabled = true;
                    mission.Begin(true);
                }
                startTime = Time.realtimeSinceStartup;
                return;
            }

            Time.timeScale = 1.0f;
            if (Time.realtimeSinceStartup - startTime > Runtime && !evaluated)
            {
                Evaluate(flight);
                evaluated = true;
                Finish(validationPassed && exceptionCount == 0 && errorCount == 0, "completed");
                return;
            }
        }

        private static void Finish(bool ok, string reason)
        {
            if (SessionState.GetBool(SessionKey, false))
                SessionState.SetBool(SessionKey, false);
            Debug.Log("DUSK_SMOKE_REPORT\n" + report);
            Debug.Log("DUSK_SMOKE_RESULT ok=" + (ok ? "TRUE" : "FALSE") + " reason=" + reason +
                      " exceptions=" + exceptionCount + " errors=" + errorCount + " lastError=" + lastError);
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            EditorApplication.Exit(ok ? 0 : 1);
        }

        private static void Evaluate(FlightController flight)
        {
            bool ok = true;
            Camera camera = Camera.main;
            FlightModel model = flight.Model;
            Transform worldRoot = flight.WorldRoot;
            report.AppendLine("model position=" + model.Position.ToString("F1") + " travelled=" + model.DistanceTravelled.ToString("F1") + " speed=" + model.Speed.ToString("F1"));
            if (worldRoot == null)
            {
                report.AppendLine("FAIL: world root missing");
                validationPassed = false;
                return;
            }
            float rootError = (worldRoot.position + model.Position).magnitude;
            report.AppendLine("worldRoot offset error=" + rootError.ToString("F3"));
            if (rootError > 0.5f)
                ok = false;
            if (model.DistanceTravelled < 100.0f)
            {
                report.AppendLine("FAIL: player did not move");
                ok = false;
            }

            EnemyManager enemies = Object.FindObjectOfType<EnemyManager>();
            if (enemies == null)
            {
                report.AppendLine("FAIL: no enemy manager");
                ok = false;
            }
            else
            {
                int alive = 0;
                for (int i = 0; i < enemies.Enemies.Count; i++)
                {
                    EnemyAircraft enemy = enemies.Enemies[i];
                    if (enemy == null || !enemy.IsAlive)
                        continue;
                    alive++;
                    Vector3 worldPosition = enemy.transform.position;
                    Vector3 expectedWorld = enemy.Position + worldRoot.position;
                    float localError = (worldPosition - expectedWorld).magnitude;
                    string line = "bandit " + i + " virtual=" + enemy.Position.ToString("F1") + " error=" + localError.ToString("F2");
                    if (camera != null)
                    {
                        Vector3 renderDirection = (worldPosition - camera.transform.position).normalized;
                        Vector3 virtualDirection = (enemy.Position - model.Position).normalized;
                        float angle = Vector3.Angle(renderDirection, virtualDirection);
                        line += " direction error=" + angle.ToString("F2") + " deg dist=" + Vector3.Distance(enemy.Position, model.Position).ToString("F0");
                        if (angle > 3.0f)
                            ok = false;
                    }
                    report.AppendLine(line);
                    if (localError > 1.0f)
                        ok = false;
                }
                report.AppendLine("alive bandits=" + alive + " player health=" + flight.Health);
            }
            report.AppendLine("validation=" + (ok ? "PASS" : "FAIL"));
            validationPassed = ok;
        }
    }
}
