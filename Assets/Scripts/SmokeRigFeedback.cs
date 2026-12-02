using UnityEngine;
using UnityEngine.XR;

namespace DuskPatrol
{
    public sealed class SmokeRigFeedback : MonoBehaviour
    {
        [SerializeField] private TextMesh statusText;
        [SerializeField] private Transform target;
        [SerializeField] private Renderer targetRenderer;

        private InputDevice leftHand;
        private InputDevice rightHand;
        private float hapticCooldown;
        private bool inputSeen;

        private void Awake()
        {
            Application.targetFrameRate = 72;
            QualitySettings.vSyncCount = 0;
        }

        private void Update()
        {
            if (!leftHand.isValid)
                leftHand = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            if (!rightHand.isValid)
                rightHand = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);

            Vector2 stick = Vector2.zero;
            if (leftHand.isValid)
                leftHand.TryGetFeatureValue(CommonUsages.primary2DAxis, out stick);

            float trigger = 0.0f;
            if (rightHand.isValid)
                rightHand.TryGetFeatureValue(CommonUsages.trigger, out trigger);

            target.Rotate(0.0f, (20.0f + stick.x * 100.0f) * Time.deltaTime, 0.0f, Space.World);
            target.localScale = Vector3.one * (1.0f + trigger * 0.5f);
            targetRenderer.material.color = Color.Lerp(new Color(0.95f, 0.55f, 0.2f), new Color(0.3f, 0.9f, 0.85f), trigger);

            hapticCooldown -= Time.deltaTime;
            if (trigger > 0.8f && hapticCooldown <= 0.0f)
            {
                rightHand.SendHapticImpulse(0, 0.35f, 0.08f);
                hapticCooldown = 0.3f;
            }

            if (!inputSeen && (stick.sqrMagnitude > 0.05f || trigger > 0.1f))
            {
                inputSeen = true;
                Debug.Log("DUSK_SMOKE_INPUT_OK");
            }

            string left = leftHand.isValid ? "LEFT OK" : "LEFT WAIT";
            string right = rightHand.isValid ? "RIGHT OK" : "RIGHT WAIT";
            statusText.text = "DUSK PATROL VR\n" + left + "  " + right + "\nSTICK " + stick.x.ToString("0.00") + "  TRIGGER " + trigger.ToString("0.00");
        }
    }
}
