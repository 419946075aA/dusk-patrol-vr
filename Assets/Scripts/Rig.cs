using UnityEngine;
using UnityEngine.XR;

namespace DuskPatrol
{
    /// <summary>Small runtime lookup helpers so the generated scene stays easy to rebuild.</summary>
    public static class Rig
    {
        /// <summary>
        /// True only for a live *controller* device. PICO hands over the same XRNode to hand tracking
        /// when the controllers go to sleep, and hand devices report garbage for sticks/buttons.
        /// </summary>
        public static bool IsController(InputDevice device)
        {
            if (!device.isValid)
                return false;
            if ((device.characteristics & InputDeviceCharacteristics.Controller) != 0)
                return true;
            // Fallback: some runtimes omit the Controller flag but still expose controller features.
            if ((device.characteristics & InputDeviceCharacteristics.HandTracking) != 0)
                return false;
            return device.TryGetFeatureValue(CommonUsages.trigger, out _);
        }

        public static InputDevice GetController(XRNode node)
        {
            InputDevice device = InputDevices.GetDeviceAtXRNode(node);
            return IsController(device) ? device : default;
        }

        public static T Find<T>(MonoBehaviour owner) where T : Component
        {
            if (owner != null)
            {
                T local = owner.GetComponentInParent<T>();
                if (local != null)
                    return local;
                local = owner.GetComponentInChildren<T>();
                if (local != null)
                    return local;
            }
            return Object.FindObjectOfType<T>();
        }

        public static Transform FindRoot(string name)
        {
            GameObject found = GameObject.Find(name);
            return found != null ? found.transform : null;
        }

        public static void SetLayerRecursive(GameObject root, int layer)
        {
            if (root == null)
                return;
            root.layer = layer;
            foreach (Transform child in root.transform)
                SetLayerRecursive(child.gameObject, layer);
        }
    }
}
