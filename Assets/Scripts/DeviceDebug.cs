using System.Collections;
using System.IO;
using UnityEngine;

namespace DuskPatrol
{
    /// <summary>
    /// Release-safe device diagnostics. Launching the activity with extras lets us drive the game
    /// without a controller (useful for on-device acceptance runs and for the demo stage):
    ///
    ///   adb shell am start -n com.duskpatrol.vr/com.unity3d.player.UnityPlayerActivity \
    ///       -e dusk_autostart quick -e dusk_capture 1
    ///
    ///   dusk_autostart = quick | mission   -> skip the menu
    ///   dusk_capture   = 1                -> write eye-buffer screenshots into persistentDataPath
    /// </summary>
    public sealed class DeviceDebug : MonoBehaviour
    {
        public static string Autostart { get; private set; }
        public static bool Capture { get; private set; }
        public static string InitialView { get; private set; }
        public static string DebugPhase { get; private set; }

        [SerializeField] private FlightController flight;
        [SerializeField] private MissionController mission;

        private int shotIndex;

        private void Awake()
        {
            if (flight == null)
                flight = Rig.Find<FlightController>(this);
            if (mission == null)
                mission = Rig.Find<MissionController>(this);
            Autostart = null;
            Capture = false;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
                {
                    string autostart = intent.Call<string>("getStringExtra", "dusk_autostart");
                    string capture = intent.Call<string>("getStringExtra", "dusk_capture");
                    string view = intent.Call<string>("getStringExtra", "dusk_view");
                    string phase = intent.Call<string>("getStringExtra", "dusk_phase");
                    if (!string.IsNullOrEmpty(autostart))
                        Autostart = autostart;
                    if (!string.IsNullOrEmpty(view))
                        InitialView = view;
                    if (!string.IsNullOrEmpty(phase))
                        DebugPhase = phase;
                    Capture = capture == "1";
                }
            }
            catch (System.Exception exception)
            {
                Debug.Log("DUSK_DEBUG_INTENT_FAILED " + exception.Message);
            }
#endif
            Debug.Log("DUSK_DEBUG_INTENT autostart=" + (Autostart ?? "none") + " capture=" + Capture);
        }

        private void Start()
        {
            if (Capture)
                StartCoroutine(CaptureRoutine());
            if (!string.IsNullOrEmpty(InitialView))
                StartCoroutine(ApplyInitialView());
            if (!string.IsNullOrEmpty(DebugPhase))
                StartCoroutine(ApplyDebugPhase());
        }

        private System.Collections.IEnumerator ApplyDebugPhase()
        {
            yield return null;
            yield return null;
            yield return null;
            if (mission == null)
                mission = Rig.Find<MissionController>(this);
            if (mission == null)
                yield break;
            if (DebugPhase == "return")
                mission.DebugJumpToReturn();
        }

        private System.Collections.IEnumerator ApplyInitialView()
        {
            yield return null;
            yield return null;
            if (flight == null)
                flight = Rig.Find<FlightController>(this);
            if (flight == null)
                yield break;
            flight.SetView(InitialView == "chase" ? ViewMode.Chase : ViewMode.Cockpit);
        }

        private IEnumerator CaptureRoutine()
        {
            float[] times = { 2.0f, 6.0f, 12.0f, 20.0f, 30.0f, 45.0f };
            float start = Time.realtimeSinceStartup;
            for (int i = 0; i < times.Length; i++)
            {
                while (Time.realtimeSinceStartup - start < times[i])
                    yield return null;
                string path = Path.Combine(Application.persistentDataPath, "shot_" + shotIndex.ToString("00") + ".png");
                shotIndex++;
                try
                {
                    Texture2D texture = ScreenCapture.CaptureScreenshotAsTexture();
                    if (texture != null)
                    {
                        byte[] png = texture.EncodeToPNG();
                        File.WriteAllBytes(path, png);
                        Object.Destroy(texture);
                        Debug.Log("DUSK_DEBUG_SHOT " + path + " bytes=" + png.Length);
                    }
                    else
                    {
                        Debug.Log("DUSK_DEBUG_SHOT_FAILED null texture");
                    }
                }
                catch (System.Exception exception)
                {
                    Debug.Log("DUSK_DEBUG_SHOT_FAILED " + exception.Message);
                }
                yield return new WaitForEndOfFrame();
            }
        }
    }
}
