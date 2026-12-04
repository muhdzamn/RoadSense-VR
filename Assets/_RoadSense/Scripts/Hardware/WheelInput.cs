using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#else
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif

namespace RoadSense.Hardware
{
    /// <summary>One analog axis binding (steering, throttle, brake or clutch).</summary>
    [Serializable]
    public class AxisBinding
    {
        public int axis = -1;          // raw axis index, -1 = not bound
        public bool invert;
        public float deadzone = .03f;
        // Steering: rawMin = full left, rawMax = full right.
        // Pedals:   rawMin = released (rest), rawMax = fully pressed. Can be e.g. -1 -> 1.
        public float rawMin = -1f, rawMax = 1f;
        public bool Bound => axis >= 0;
    }

    /// <summary>Everything the player calibrates. Saved to PlayerPrefs as JSON.</summary>
    [Serializable]
    public class WheelConfig
    {
        public string deviceId = "";   // which wheel this calibration belongs to
        public AxisBinding steering = new AxisBinding();
        public AxisBinding throttle = new AxisBinding();
        public AxisBinding brake = new AxisBinding();
        public AxisBinding clutch = new AxisBinding();
        public int gearUpButton = -1, gearDownButton = -1, resetButton = -1, cameraButton = -1;
        // Added later: old saved JSON without these fields keeps the -1 defaults.
        public int recenterButton = -1, menuUpButton = -1, menuDownButton = -1, menuSelectButton = -1, menuBackButton = -1;
    }

    /// <summary>
    /// Reads a steering wheel (e.g. MOZA R3) as a list of RAW axes and buttons, then turns
    /// them into Steering / Throttle / Brake / Clutch using the saved calibration.
    ///   - WebGL build : raw values come from RoadSenseGamepad.jslib (browser Gamepad API).
    ///   - Editor / PC : raw values come from the Input System (HID joystick / gamepad).
    /// Both paths fill the same RawAxes / RawButtons arrays, so the rest of the code
    /// (calibration screen, car) does not care which platform it runs on.
    /// </summary>
    [DefaultExecutionOrder(-100)] // poll before the car's Update reads the values
    public sealed class WheelInput : MonoBehaviour
    {
        public const int MaxAxes = 16, MaxButtons = 32;
        const string PrefsKey = "RoadSense.WheelConfig.v1";

        // ---------- Singleton: the car calls WheelInput.GetOrCreate() ----------
        static WheelInput instance;
        public static WheelInput GetOrCreate()
        {
            if (instance) return instance;
            instance = FindAnyObjectByType<WheelInput>();
            if (instance) return instance;
            var go = new GameObject("WheelInput");
            instance = go.AddComponent<WheelInput>();
            go.AddComponent<WheelCalibrationUI>();
            go.AddComponent<WheelCalibrationVRPanel>(); // uGUI version of the screen, VR only
            go.AddComponent<WheelMenuNavigator>();
            return instance;
        }

        // ---------- Raw state (what the calibration screen shows) ----------
        public readonly float[] RawAxes = new float[MaxAxes];
        public readonly float[] RawButtons = new float[MaxButtons];
        public int AxisCount { get; private set; }
        public int ButtonCount { get; private set; }
        public string DeviceName { get; private set; } = "";
        public bool DeviceDetected => DeviceName.Length > 0;

        // ---------- Calibrated output (what the car reads) ----------
        public WheelConfig Config { get; private set; } = new WheelConfig();
        /// <summary>True when a device is present AND steering has been calibrated.</summary>
        // Usable as soon as ANY axis is calibrated (e.g. only the pedals), not only steering.
        public bool IsUsable => DeviceDetected && (Config.steering.Bound || Config.throttle.Bound || Config.brake.Bound);
        public bool IsCalibrating { get; set; } // set by the calibration screen
        public float Steering { get; private set; } // -1 left .. +1 right
        public float Throttle { get; private set; } // 0 .. 1
        public float Brake { get; private set; }    // 0 .. 1
        public float Clutch { get; private set; }   // 0 .. 1 (read only, the car is automatic)
        public bool GearUpPressed { get; private set; }   // true for ONE frame
        public bool GearDownPressed { get; private set; }
        public bool ResetPressed { get; private set; }
        public bool CameraPressed { get; private set; }
        public bool RecenterPressed { get; private set; }
        // Menu buttons still work while the car is stopped / the calibration screen is open.
        public bool MenuUpPressed { get; private set; }
        public bool MenuDownPressed { get; private set; }
        public bool MenuSelectPressed { get; private set; }
        public bool MenuBackPressed { get; private set; }

        /// <summary>The running instance (null before the car created it).</summary>
        public static WheelInput Current => instance;
        /// <summary>Set by ScenarioSelectionSystem: it resets to the current scenario's spawn point,
        /// so the car must not do its own reset as well.</summary>
        public static bool ResetHandledExternally { get; set; }

        readonly bool[] prevDown = new bool[MaxButtons];
        int selectedSlot = -1;      // which pad we read (browser slot / device list index)
        int forcedSlot = -1;        // set by "next device" button
        float nextScan;

        void Awake()
        {
            if (instance && instance != this) { Destroy(gameObject); return; }
            instance = this;
            DontDestroyOnLoad(gameObject);
            Load();
#if UNITY_WEBGL && !UNITY_EDITOR
            RSGP_Init();
#endif
        }

        void Update()
        {
            // Look for (new) devices twice a second: cheap, and handles plug / unplug.
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + .5f;
                ChooseDevice();
            }
            ReadRaw();
            ApplyCalibration();
        }

        // ===================== Platform backends =====================
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void RSGP_Init();
        [DllImport("__Internal")] static extern int RSGP_SlotCount();
        [DllImport("__Internal")] static extern string RSGP_GetId(int slot);
        [DllImport("__Internal")] static extern int RSGP_Read(int slot, float[] axes, int maxAxes, float[] buttons, int maxButtons, int[] counts);
        readonly int[] counts = new int[2];

        // Note: the browser lists NO gamepad until the user presses a button / moves the
        // wheel while the page has focus. Until then SlotCount may be > 0 but all ids are "".
        List<string> ListDeviceNames()
        {
            var names = new List<string>();
            int n = RSGP_SlotCount();
            for (int i = 0; i < n; i++) names.Add(RSGP_GetId(i) ?? "");
            return names;
        }

        void ReadRaw()
        {
            if (selectedSlot < 0 || RSGP_Read(selectedSlot, RawAxes, MaxAxes, RawButtons, MaxButtons, counts) == 0)
            { AxisCount = ButtonCount = 0; DeviceName = ""; selectedSlot = -1; return; }
            AxisCount = counts[0]; ButtonCount = counts[1];
        }
#else
        // Editor / desktop: use the Input System. A MOZA wheel appears as a HID "Joystick".
        readonly List<InputDevice> devices = new List<InputDevice>();
        readonly List<AxisControl> axisControls = new List<AxisControl>();
        readonly List<ButtonControl> buttonControls = new List<ButtonControl>();
        InputDevice boundDevice;

        static bool IsWheelCandidate(InputDevice d) =>
            d is Joystick || d is Gamepad ||
            (d.description.interfaceName == "HID" && !(d is Keyboard) && !(d is Mouse) && !(d is Pointer));

        List<string> ListDeviceNames()
        {
            devices.Clear();
            foreach (var d in InputSystem.devices) if (d.added && IsWheelCandidate(d)) devices.Add(d);
            var names = new List<string>();
            foreach (var d in devices) names.Add(string.IsNullOrEmpty(d.description.product) ? d.displayName : d.description.product);
            return names;
        }

        void ReadRaw()
        {
            var device = selectedSlot >= 0 && selectedSlot < devices.Count ? devices[selectedSlot] : null;
            if (device == null || !device.added) { AxisCount = ButtonCount = 0; DeviceName = ""; selectedSlot = -1; boundDevice = null; return; }
            if (device != boundDevice) CacheControls(device);
            AxisCount = Mathf.Min(axisControls.Count, MaxAxes);
            ButtonCount = Mathf.Min(buttonControls.Count, MaxButtons);
            for (int i = 0; i < AxisCount; i++) RawAxes[i] = axisControls[i].ReadValue();
            for (int i = 0; i < ButtonCount; i++) RawButtons[i] = buttonControls[i].ReadValue();
        }

        // Split the device's controls into a flat list of axes and a flat list of buttons,
        // so they behave like the browser's axes[] / buttons[] arrays.
        void CacheControls(InputDevice device)
        {
            boundDevice = device; axisControls.Clear(); buttonControls.Clear();
            foreach (var c in device.allControls)
            {
                if (c.synthetic) continue; // skip derived controls such as stick/up, stick/left
                if (c is ButtonControl b)
                {
                    // Gamepad triggers are "buttons" with analog values: treat them as axes.
                    if (c.name.IndexOf("trigger", StringComparison.OrdinalIgnoreCase) >= 0) axisControls.Add(b);
                    else buttonControls.Add(b);
                }
                else if (c is AxisControl a) axisControls.Add(a);
            }
        }
#endif

        void ChooseDevice()
        {
            var names = ListDeviceNames();
            int pick = -1;
            if (forcedSlot >= 0 && forcedSlot < names.Count && names[forcedSlot].Length > 0) pick = forcedSlot;
            // 1) the device we calibrated last time, 2) anything called MOZA, 3) first device.
            if (pick < 0 && Config.deviceId.Length > 0) pick = names.FindIndex(n => n == Config.deviceId);
            if (pick < 0) pick = names.FindIndex(n => n.IndexOf("moza", StringComparison.OrdinalIgnoreCase) >= 0);
            if (pick < 0) pick = names.FindIndex(n => n.Length > 0);
            if (pick != selectedSlot && pick >= 0) Debug.Log($"[WheelInput] Using device #{pick}: {names[pick]}");
            selectedSlot = pick;
            DeviceName = pick >= 0 ? names[pick] : "";
        }

        /// <summary>Calibration screen: switch to the next connected device.</summary>
        public void SelectNextDevice()
        {
            var names = ListDeviceNames();
            for (int step = 1; step <= names.Count; step++)
            {
                int i = (Mathf.Max(selectedSlot, 0) + step) % names.Count;
                if (names[i].Length > 0) { forcedSlot = i; ChooseDevice(); return; }
            }
        }

        // ===================== Calibration math =====================
        void ApplyCalibration()
        {
            bool live = DeviceDetected && !IsCalibrating;
            Steering = live ? ReadSteering(Config.steering) : 0f;
            Throttle = live ? ReadPedal(Config.throttle) : 0f;
            Brake = live ? ReadPedal(Config.brake) : 0f;
            Clutch = live ? ReadPedal(Config.clutch) : 0f;
            GearUpPressed = live && JustPressed(Config.gearUpButton);
            GearDownPressed = live && JustPressed(Config.gearDownButton);
            ResetPressed = live && JustPressed(Config.resetButton);
            CameraPressed = live && JustPressed(Config.cameraButton);
            RecenterPressed = DeviceDetected && JustPressed(Config.recenterButton);
            MenuUpPressed = DeviceDetected && JustPressed(Config.menuUpButton);
            MenuDownPressed = DeviceDetected && JustPressed(Config.menuDownButton);
            MenuSelectPressed = DeviceDetected && JustPressed(Config.menuSelectButton);
            MenuBackPressed = DeviceDetected && JustPressed(Config.menuBackButton);
            for (int i = 0; i < MaxButtons; i++) prevDown[i] = i < ButtonCount && RawButtons[i] > .5f;
        }

        /// <summary>Marks this frame's menu presses as used, so later scripts ignore them.</summary>
        public void ConsumeMenuButtons() => MenuUpPressed = MenuDownPressed = MenuSelectPressed = MenuBackPressed = false;

        public float Raw(int axis) => axis >= 0 && axis < AxisCount ? RawAxes[axis] : 0f;
        public bool ButtonDown(int button) => button >= 0 && button < ButtonCount && RawButtons[button] > .5f;
        bool JustPressed(int button) => ButtonDown(button) && !prevDown[button];

        /// <summary>Maps raw [rawMin..rawMax] to [-1..1] with a deadzone around the centre.</summary>
        public float ReadSteering(AxisBinding b)
        {
            if (!b.Bound) return 0f;
            float v = Mathf.InverseLerp(b.rawMin, b.rawMax, Raw(b.axis)) * 2f - 1f;
            if (b.invert) v = -v;
            if (Mathf.Abs(v) < b.deadzone) return 0f;
            // Rescale so the output starts at 0 right after the deadzone (no jump).
            return Mathf.Sign(v) * Mathf.InverseLerp(b.deadzone, 1f, Mathf.Abs(v));
        }

        /// <summary>Maps raw [rest..pressed] to [0..1]. Works for pedals resting at -1 or 0.</summary>
        public float ReadPedal(AxisBinding b)
        {
            if (!b.Bound) return 0f;
            float v = Mathf.InverseLerp(b.rawMin, b.rawMax, Raw(b.axis)); // InverseLerp also handles rawMin > rawMax
            if (b.invert) v = 1f - v;
            return v < b.deadzone ? 0f : Mathf.InverseLerp(b.deadzone, 1f, v);
        }

        // ===================== Save / load =====================
        public void Save()
        {
            Config.deviceId = DeviceName;
            PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(Config));
            PlayerPrefs.Save(); // WebGL: stored in the browser's IndexedDB
            Debug.Log("[WheelInput] Calibration saved: " + JsonUtility.ToJson(Config));
        }

        public void Load()
        {
            string json = PlayerPrefs.GetString(PrefsKey, "");
            Config = string.IsNullOrEmpty(json) ? new WheelConfig() : JsonUtility.FromJson<WheelConfig>(json) ?? new WheelConfig();
        }

        public void ResetConfig() { Config = new WheelConfig(); PlayerPrefs.DeleteKey(PrefsKey); }
    }
}
