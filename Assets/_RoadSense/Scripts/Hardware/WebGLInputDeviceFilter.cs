#if UNITY_WEBGL && !UNITY_EDITOR
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;

namespace RoadSense.Hardware
{
    /// <summary>
    /// WebGL build only. Unity's Input System also tries to turn every browser gamepad into an
    /// Input System device. The MOZA R3 reports so many buttons/axes that this fails with
    /// "exceeds maximum supported state bit size of 511" (a harmless but noisy error).
    ///
    /// We do not need that device: the wheel is read by RoadSenseGamepad.jslib (WheelInput).
    /// So we tell the Input System to only create the device types the game uses. Non-standard
    /// gamepads (joysticks / wheels) are then simply ignored by the Input System.
    /// </summary>
    static class WebGLInputDeviceFilter
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Apply()
        {
            // Layouts derived from these are allowed too (e.g. WebGLGamepad from Gamepad).
            InputSystem.settings.supportedDevices = new ReadOnlyArray<string>(new[]
            {
                "Keyboard", "Mouse", "Pen", "Touchscreen", "Gamepad",   // normal browser input
                "TrackedDevice", "XRHMD", "XRController"                // headset / VR controllers
            });
            Debug.Log("[WheelInput] Input System limited to keyboard/mouse/touch/gamepad/XR; the wheel is read by RoadSenseGamepad.jslib.");
        }
    }
}
#endif
