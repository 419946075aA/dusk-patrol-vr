using UnityEngine;
using UnityEngine.XR;

namespace DuskPatrol
{
    /// <summary>
    /// Keeps the headset sharp without flicker or surprises.
    ///
    /// The player picks a render scale in the menu (persisted across launches). While flying the FPS is
    /// only sampled for the log; the eye texture resolution is never changed mid-flight because the
    /// swapchain rebuild shows up as a black frame. In "auto" mode the adaptive value is applied while
    /// paused, which is invisible.
    /// </summary>
    public sealed class PerformanceMonitor : MonoBehaviour
    {
        private const string ScaleKey = "dusk_render_scale";
        private const string ModeKey = "dusk_render_mode";

        private float nextSample;
        private float elapsed;
        private int frames;
        private float scale = 0.9f;
        private float desiredScale = 0.9f;
        private bool userOverride = true;

        public float Scale => scale;
        public bool IsAuto => !userOverride;

        private void Awake()
        {
            Application.targetFrameRate = 72;
            QualitySettings.vSyncCount = 0;
            scale = Mathf.Clamp(PlayerPrefs.GetFloat(ScaleKey, 0.9f), 0.5f, 1.2f);
            desiredScale = scale;
            userOverride = PlayerPrefs.GetInt(ModeKey, 0) == 0;
            ApplyScale();
            Debug.Log("DUSK_RENDER_SCALE " + scale.ToString("0.00") + " auto=" + IsAuto);
        }

        private void Start()
        {
            // XR may initialise after Awake; re-apply once the display exists.
            ApplyScale();
        }

        private void ApplyScale()
        {
            XRSettings.eyeTextureResolutionScale = scale;
        }

        public void SetManualScale(float value)
        {
            userOverride = true;
            scale = Mathf.Clamp(value, 0.5f, 1.2f);
            desiredScale = scale;
            ApplyScale();
            PlayerPrefs.SetFloat(ScaleKey, scale);
            PlayerPrefs.SetInt(ModeKey, 0);
            PlayerPrefs.Save();
            Debug.Log("DUSK_RENDER_SCALE manual " + scale.ToString("0.00"));
        }

        public void SetAuto()
        {
            userOverride = false;
            desiredScale = scale;
            PlayerPrefs.SetInt(ModeKey, 1);
            PlayerPrefs.Save();
            Debug.Log("DUSK_RENDER_SCALE auto from " + scale.ToString("0.00"));
        }

        private void Update()
        {
            bool flying = Time.timeScale > 0.0f;
            if (flying)
            {
                elapsed += Time.unscaledDeltaTime;
                frames++;
            }
            if (Time.unscaledTime >= nextSample)
            {
                nextSample = Time.unscaledTime + 2.0f;
                if (flying && frames > 0)
                {
                    float fps = frames / Mathf.Max(elapsed, 0.001f);
                    if (!userOverride)
                    {
                        if (fps < 78.0f && desiredScale > 0.6f)
                            desiredScale = Mathf.Max(0.6f, desiredScale - 0.05f);
                        else if (fps > 88.0f && desiredScale < 1.0f)
                            desiredScale = Mathf.Min(1.0f, desiredScale + 0.02f);
                    }
                    Debug.Log("DUSK_PERF fps=" + fps.ToString("0.0") + " scale=" + scale.ToString("0.00") + " desired=" + desiredScale.ToString("0.00"));
                }
                else
                {
                    Debug.Log("DUSK_PERF paused scale=" + scale.ToString("0.00") + " desired=" + desiredScale.ToString("0.00"));
                }
                elapsed = 0.0f;
                frames = 0;
            }

            // Apply only while paused: rebuilding the swapchain mid-flight would blink.
            if (!flying && !userOverride && Mathf.Abs(desiredScale - scale) > 0.001f)
            {
                scale = desiredScale;
                ApplyScale();
                PlayerPrefs.SetFloat(ScaleKey, scale);
            }
        }

        public void SetUserOverride(bool enabled)
        {
            userOverride = enabled;
            desiredScale = scale;
        }
    }
}
