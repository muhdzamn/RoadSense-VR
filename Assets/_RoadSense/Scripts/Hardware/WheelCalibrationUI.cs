using UnityEngine;
using UnityEngine.InputSystem;

namespace RoadSense.Hardware
{
    /// <summary>
    /// Simple in-game calibration screen (IMGUI, so it needs no Canvas/prefab in the scene).
    /// Open/close with F3 or the "Wheel" button in the top-right corner.
    ///
    /// How "Kesan" (detect) works:
    ///   1. We take a snapshot (baseline) of every raw axis / button.
    ///   2. The player moves the wheel or presses a pedal / button.
    ///   3. The axis that moved furthest from the baseline (or the button that went down)
    ///      becomes the binding.
    ///   4. For axes we then record the range for a few seconds (full lock / full press).
    /// </summary>
    [RequireComponent(typeof(WheelInput))]
    public sealed class WheelCalibrationUI : MonoBehaviour
    {
        public enum Target { None, Steering, Throttle, Brake, Clutch, GearUp, GearDown, Reset, Camera, Recenter, MenuUp, MenuDown, MenuSelect, MenuBack }
        enum Phase { Detect, Range }

        const float DetectThreshold = .35f; // how far an axis must move to count as "this one"
        const float RangeSeconds = 4f;

        WheelInput wheel;
        bool open;
        Target listening = Target.None;
        Phase phase;
        float phaseTimer;
        readonly float[] baseline = new float[WheelInput.MaxAxes];
        readonly bool[] baselineButtons = new bool[WheelInput.MaxButtons];
        float rangeMin, rangeMax, rest;
        string status = "";
        /// <summary>Last message for the player (also shown by the VR panel).</summary>
        public string Status { get => status; set => status = value; }
        Vector2 scroll;

        void Awake() => wheel = GetComponent<WheelInput>();

        void Update()
        {
            var k = Keyboard.current;
            if (k != null && k.f3Key.wasPressedThisFrame) SetOpen(!open);
            if (k != null && k.escapeKey.wasPressedThisFrame && listening != Target.None) { listening = Target.None; status = "Dibatalkan."; }
            if (listening != Target.None) Listen();
        }

        public bool IsOpen => open;
        /// <summary>True while waiting for the player to press a button (menu buttons must not act then).</summary>
        public bool IsDetecting => listening != Target.None;

        /// <summary>Opens / closes the screen. Also called from the Scenario Selection menu.</summary>
        public void SetOpen(bool value)
        {
            if (open == value) return;
            open = value;
            listening = Target.None;
            wheel.IsCalibrating = open; // car ignores the wheel while you calibrate
            status = "";
            // Flat screen: stop clicks / wheel menu buttons from also pressing uGUI buttons behind
            // this IMGUI screen. In VR the uGUI panel (WheelCalibrationVRPanel) needs the EventSystem.
            var events = UnityEngine.EventSystems.EventSystem.current;
            if (open && !RoadSense.XRBridge.WebXRBridge.InImmersiveVR && events && events.enabled) { events.enabled = false; disabledEvents = events; }
            else if (!open) ReleaseEventSystem();
        }
        UnityEngine.EventSystems.EventSystem disabledEvents;

        /// <summary>Turns the EventSystem back on (used when VR starts while this screen is open).</summary>
        public void ReleaseEventSystem()
        {
            if (disabledEvents) { disabledEvents.enabled = true; disabledEvents = null; }
        }

        // ------------------------------------------------------------------ detection
        public void StartListening(Target t)
        {
            listening = t; phase = Phase.Detect; phaseTimer = 0f;
            for (int i = 0; i < WheelInput.MaxAxes; i++) baseline[i] = wheel.Raw(i);
            for (int i = 0; i < WheelInput.MaxButtons; i++) baselineButtons[i] = wheel.ButtonDown(i);
            status = t == Target.Steering ? "Pusing wheel ke KANAN..."
                   : IsAxis(t) ? $"Tekan pedal {Label(t)} perlahan-lahan..."
                   : $"Tekan butang untuk {Label(t)}...";
        }

        void Listen()
        {
            if (!wheel.DeviceDetected) { status = "Tiada wheel dikesan."; return; }
            phaseTimer += Time.unscaledDeltaTime;

            if (!IsAxis(listening))
            {
                for (int i = 0; i < wheel.ButtonCount; i++)
                    if (wheel.ButtonDown(i) && !baselineButtons[i]) { SetButton(listening, i); status = $"{Label(listening)} = butang {i}"; listening = Target.None; return; }
                return;
            }

            var binding = Binding(listening);
            if (phase == Phase.Detect)
            {
                int best = -1; float bestDelta = DetectThreshold;
                for (int i = 0; i < wheel.AxisCount; i++)
                {
                    float d = Mathf.Abs(wheel.Raw(i) - baseline[i]);
                    if (d > bestDelta) { bestDelta = d; best = i; }
                }
                if (best < 0) return;
                binding.axis = best;
                rest = baseline[best];
                rangeMin = rangeMax = wheel.Raw(best);
                phase = Phase.Range; phaseTimer = 0f;
                if (listening == Target.Steering)
                {
                    // We asked for RIGHT. If the raw value went down, right is negative -> invert.
                    binding.invert = wheel.Raw(best) < rest;
                    status = $"Paksi {best} dipilih. Sekarang pusing PENUH kiri dan kanan ({RangeSeconds:0} s)...";
                }
                else
                {
                    binding.invert = false;
                    status = $"Paksi {best} dipilih. Tekan pedal sampai PENUH ({RangeSeconds:0} s)...";
                }
                return;
            }

            // Phase.Range: remember the extremes while the player moves the control.
            float v = wheel.Raw(binding.axis);
            rangeMin = Mathf.Min(rangeMin, v); rangeMax = Mathf.Max(rangeMax, v);
            if (phaseTimer < RangeSeconds) return;

            if (listening == Target.Steering)
            {
                // Keep the centre symmetric around the rest position (wheel was centred at start).
                float half = Mathf.Max(rangeMax - rest, rest - rangeMin);
                if (half < .1f) half = 1f; // nothing recorded: assume full -1..1
                binding.rawMin = rest - half; binding.rawMax = rest + half;
            }
            else
            {
                // Pedal: rawMin = rest, rawMax = the value furthest from rest.
                // This is how pedals that rest at -1 (or at +1) are handled.
                binding.rawMin = rest;
                binding.rawMax = (rangeMax - rest) >= (rest - rangeMin) ? rangeMax : rangeMin;
                if (Mathf.Abs(binding.rawMax - rest) < .1f) binding.rawMax = rest + 1f;
            }
            status = $"{Label(listening)} siap: paksi {binding.axis}, min {binding.rawMin:0.00}, max {binding.rawMax:0.00}. Jangan lupa Simpan.";
            listening = Target.None;
        }

        // ------------------------------------------------------------------ GUI
        void OnGUI()
        {
            // Bottom-right toggle button (always visible).
            if (GUI.Button(new Rect(Screen.width - 136, Screen.height - 44, 120, 28), open ? "Tutup (F3)" : "Wheel (F3)")) SetOpen(!open);

            // Browsers hide gamepads until the first button press / wheel move.
            // Bottom of the screen: the top is used by the car HUD, Training history and the menus.
            var prompt = new Rect(Screen.width / 2f - 230, Screen.height - 62, 460, 46);
            if (!open && !wheel.DeviceDetected)
                GUI.Box(prompt, "Tekan mana-mana butang pada wheel\n(atau pandu dengan keyboard: W / A / S / D)");
            else if (!open && !wheel.IsUsable)
                GUI.Box(prompt, $"Wheel dikesan: {wheel.DeviceName}\nTekan F3 untuk kalibrasi");

            if (!open) return;
            GUILayout.BeginArea(new Rect(Screen.width / 2f - 330, 88, 660, Mathf.Max(200, Mathf.Min(Screen.height - 100, 720))), GUI.skin.box);
            scroll = GUILayout.BeginScrollView(scroll);

            GUILayout.Label("<b>Kalibrasi Steering Wheel</b>", Rich());
            GUILayout.BeginHorizontal();
            GUILayout.Label("Peranti: " + (wheel.DeviceDetected ? wheel.DeviceName : "(tiada — tekan butang pada wheel)"));
            if (GUILayout.Button("Peranti seterusnya", GUILayout.Width(150))) wheel.SelectNextDevice();
            GUILayout.EndHorizontal();
            if (status.Length > 0) GUILayout.Label("<color=yellow>" + status + "</color>", Rich());

            // Live raw axes: helps you see which index moves.
            GUILayout.Label($"<b>Paksi mentah ({wheel.AxisCount})</b>", Rich());
            for (int i = 0; i < wheel.AxisCount; i++)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"#{i}", GUILayout.Width(30));
                GUILayout.HorizontalSlider(wheel.Raw(i), -1f, 1f, GUILayout.Width(300));
                GUILayout.Label(wheel.Raw(i).ToString("+0.000;-0.000"), GUILayout.Width(70));
                GUILayout.EndHorizontal();
            }
            string pressed = "";
            for (int i = 0; i < wheel.ButtonCount; i++) if (wheel.ButtonDown(i)) pressed += i + " ";
            GUILayout.Label($"Butang ditekan ({wheel.ButtonCount}): " + (pressed.Length > 0 ? pressed : "-"));

            GUILayout.Space(6);
            GUILayout.Label("<b>Paksi</b>", Rich());
            AxisRow(Target.Steering, true);
            AxisRow(Target.Throttle, false);
            AxisRow(Target.Brake, false);
            AxisRow(Target.Clutch, false);

            GUILayout.Space(6);
            GUILayout.Label("<b>Butang</b>", Rich());
            ButtonRow(Target.GearUp); ButtonRow(Target.GearDown); ButtonRow(Target.Reset); ButtonRow(Target.Camera);
            ButtonRow(Target.Recenter);
            GUILayout.Label("<b>Butang menu</b> (Scenario Selection, keputusan, tetapan)", Rich());
            ButtonRow(Target.MenuUp); ButtonRow(Target.MenuDown); ButtonRow(Target.MenuSelect); ButtonRow(Target.MenuBack);

            GUILayout.Space(8);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Simpan")) { wheel.Save(); status = "Disimpan dalam PlayerPrefs."; }
            if (GUILayout.Button("Muat semula")) { wheel.Load(); status = "Tetapan dimuat semula."; }
            if (GUILayout.Button("Padam tetapan")) { wheel.ResetConfig(); status = "Tetapan dipadam."; }
            if (GUILayout.Button("Tutup")) SetOpen(false);
            GUILayout.EndHorizontal();
            GUILayout.Label("Esc = batal pengesanan. Kereta tidak bergerak semasa skrin ini dibuka.");

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void AxisRow(Target t, bool steering)
        {
            var b = Binding(t);
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.BeginHorizontal();
            GUILayout.Label(Label(t), GUILayout.Width(80));
            GUILayout.Label(b.Bound ? $"paksi #{b.axis}" : "belum", GUILayout.Width(70));
            GUI.enabled = listening == Target.None && wheel.DeviceDetected;
            if (GUILayout.Button("Kesan", GUILayout.Width(70))) StartListening(t);
            GUI.enabled = true;
            if (GUILayout.Button("Buang", GUILayout.Width(60))) b.axis = -1;
            b.invert = GUILayout.Toggle(b.invert, "Invert", GUILayout.Width(70));
            // Output preview, calculated the same way the car will read it.
            float output = steering ? wheel.ReadSteering(b) : wheel.ReadPedal(b);
            GUILayout.HorizontalSlider(output, steering ? -1f : 0f, 1f, GUILayout.Width(120));
            GUILayout.Label(output.ToString("0.00"), GUILayout.Width(40));
            GUILayout.EndHorizontal();
            if (b.Bound)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"Deadzone {b.deadzone:0.00}", GUILayout.Width(100));
                b.deadzone = GUILayout.HorizontalSlider(b.deadzone, 0f, .3f, GUILayout.Width(90));
                GUILayout.Label($"{(steering ? "Kiri" : "Lepas")} {b.rawMin:+0.00;-0.00}", GUILayout.Width(85));
                b.rawMin = GUILayout.HorizontalSlider(b.rawMin, -1f, 1f, GUILayout.Width(90));
                GUILayout.Label($"{(steering ? "Kanan" : "Penuh")} {b.rawMax:+0.00;-0.00}", GUILayout.Width(85));
                b.rawMax = GUILayout.HorizontalSlider(b.rawMax, -1f, 1f, GUILayout.Width(90));
                GUILayout.EndHorizontal();
            }
            GUILayout.EndVertical();
        }

        void ButtonRow(Target t)
        {
            int current = GetButton(t);
            GUILayout.BeginHorizontal();
            GUILayout.Label(Label(t), GUILayout.Width(120));
            GUILayout.Label(current >= 0 ? $"butang {current}" + (wheel.ButtonDown(current) ? " (ditekan)" : "") : "belum", GUILayout.Width(140));
            GUI.enabled = listening == Target.None && wheel.DeviceDetected;
            if (GUILayout.Button("Kesan", GUILayout.Width(70))) StartListening(t);
            GUI.enabled = true;
            if (GUILayout.Button("Buang", GUILayout.Width(60))) SetButton(t, -1);
            GUILayout.EndHorizontal();
        }

        // ------------------------------------------------------------------ helpers
        public static bool IsAxis(Target t) => t == Target.Steering || t == Target.Throttle || t == Target.Brake || t == Target.Clutch;

        public AxisBinding Binding(Target t)
        {
            var c = wheel.Config;
            switch (t)
            {
                case Target.Steering: return c.steering;
                case Target.Throttle: return c.throttle;
                case Target.Brake: return c.brake;
                default: return c.clutch;
            }
        }

        public int GetButton(Target t)
        {
            var c = wheel.Config;
            switch (t)
            {
                case Target.GearUp: return c.gearUpButton;
                case Target.GearDown: return c.gearDownButton;
                case Target.Reset: return c.resetButton;
                case Target.Recenter: return c.recenterButton;
                case Target.MenuUp: return c.menuUpButton;
                case Target.MenuDown: return c.menuDownButton;
                case Target.MenuSelect: return c.menuSelectButton;
                case Target.MenuBack: return c.menuBackButton;
                default: return c.cameraButton;
            }
        }

        public void SetButton(Target t, int value)
        {
            var c = wheel.Config;
            switch (t)
            {
                case Target.GearUp: c.gearUpButton = value; break;
                case Target.GearDown: c.gearDownButton = value; break;
                case Target.Reset: c.resetButton = value; break;
                case Target.Camera: c.cameraButton = value; break;
                case Target.Recenter: c.recenterButton = value; break;
                case Target.MenuUp: c.menuUpButton = value; break;
                case Target.MenuDown: c.menuDownButton = value; break;
                case Target.MenuSelect: c.menuSelectButton = value; break;
                case Target.MenuBack: c.menuBackButton = value; break;
            }
        }

        public static string Label(Target t)
        {
            switch (t)
            {
                case Target.Steering: return "Steering";
                case Target.Throttle: return "Minyak";
                case Target.Brake: return "Brek";
                case Target.Clutch: return "Klac";
                case Target.GearUp: return "Gear naik (D)";
                case Target.GearDown: return "Gear turun (R)";
                case Target.Reset: return "Reset kereta";
                case Target.Recenter: return "Recenter VR";
                case Target.MenuUp: return "Menu atas";
                case Target.MenuDown: return "Menu bawah";
                case Target.MenuSelect: return "Menu pilih";
                case Target.MenuBack: return "Menu kembali";
                default: return "Tukar kamera";
            }
        }

        static GUIStyle rich;
        static GUIStyle Rich() => rich ??= new GUIStyle(GUI.skin.label) { richText = true };
    }
}
