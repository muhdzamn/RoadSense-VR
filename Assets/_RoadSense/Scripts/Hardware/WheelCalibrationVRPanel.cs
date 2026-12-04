using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Target = RoadSense.Hardware.WheelCalibrationUI.Target;

namespace RoadSense.Hardware
{
    /// <summary>
    /// uGUI copy of the calibration screen, shown ONLY while immersive VR is active
    /// (the IMGUI screen cannot be drawn inside a headset).
    ///
    /// It does no calibration itself: every button calls WheelCalibrationUI (same detection,
    /// same saving), so both screens always show the same settings.
    /// It is built as a normal Screen Space canvas; WebXRCarRig turns it into a World Space
    /// panel in front of the player while in VR.
    ///
    /// Controls in VR: wheel "Menu atas / bawah" moves through the buttons one by one,
    /// "Menu pilih" presses the highlighted button, "Menu kembali" closes the screen.
    /// (Those menu buttons must be calibrated once on the flat screen first.)
    /// </summary>
    [RequireComponent(typeof(WheelCalibrationUI))]
    public sealed class WheelCalibrationVRPanel : MonoBehaviour
    {
        static readonly Target[] AxisTargets = { Target.Steering, Target.Throttle, Target.Brake, Target.Clutch };
        static readonly Target[] ButtonTargets = { Target.GearUp, Target.GearDown, Target.Reset, Target.Camera, Target.Recenter,
                                                   Target.MenuUp, Target.MenuDown, Target.MenuSelect, Target.MenuBack };
        static readonly float[] DeadzoneSteps = { 0f, .03f, .06f, .1f, .15f };

        static readonly Color Panel = new Color32(17, 28, 49, 245), Row = new Color32(28, 45, 73, 255);
        static readonly Color ButtonColor = new Color32(52, 133, 235, 255), Selected = new Color32(255, 196, 0, 255);

        WheelInput wheel;
        WheelCalibrationUI calibration;
        GameObject root;
        Text infoText, rawText;
        readonly List<Selectable> order = new List<Selectable>(); // top-to-bottom navigation order
        readonly Dictionary<Target, Text> bindingTexts = new Dictionary<Target, Text>();
        readonly Dictionary<Target, Text> invertTexts = new Dictionary<Target, Text>(), deadzoneTexts = new Dictionary<Target, Text>();
        readonly Dictionary<Target, RectTransform> bars = new Dictionary<Target, RectTransform>();
        Font font;

        public bool Visible => root && root.activeSelf;
        public bool Owns(GameObject go) => go && root && go.transform.IsChildOf(root.transform);
        public Selectable FirstSelectable => order.Count > 0 ? order[0] : null;

        void Awake()
        {
            wheel = GetComponent<WheelInput>();
            calibration = GetComponent<WheelCalibrationUI>();
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Build();
            root.SetActive(false);
        }

        void Update()
        {
            bool show = calibration.IsOpen && RoadSense.XRBridge.WebXRBridge.InImmersiveVR;
            if (show != root.activeSelf)
            {
                root.SetActive(show);
                if (show)
                {
                    calibration.ReleaseEventSystem(); // uGUI needs it in VR
                    if (EventSystem.current) EventSystem.current.SetSelectedGameObject(FirstSelectable ? FirstSelectable.gameObject : null);
                }
            }
            if (show) Refresh();
        }

        // ------------------------------------------------------------------ live values
        void Refresh()
        {
            infoText.text = "Peranti: " + (wheel.DeviceDetected ? wheel.DeviceName : "(tiada - tekan butang pada wheel)") +
                            "\n<color=#FFD54A>" + calibration.Status + "</color>";
            var sb = new System.Text.StringBuilder("Paksi: ");
            for (int i = 0; i < wheel.AxisCount; i++) sb.Append('#').Append(i).Append(' ').Append(wheel.Raw(i).ToString("+0.00;-0.00")).Append("   ");
            sb.Append("\nButang ditekan: ");
            bool any = false;
            for (int i = 0; i < wheel.ButtonCount; i++) if (wheel.ButtonDown(i)) { sb.Append(i).Append(' '); any = true; }
            if (!any) sb.Append('-');
            rawText.text = sb.ToString();

            foreach (var t in AxisTargets)
            {
                var b = calibration.Binding(t);
                bindingTexts[t].text = b.Bound ? "paksi #" + b.axis : "belum";
                invertTexts[t].text = b.invert ? "Invert: YA" : "Invert: tidak";
                deadzoneTexts[t].text = "DZ " + b.deadzone.ToString("0.00");
                float v = t == Target.Steering ? (wheel.ReadSteering(b) + 1f) * .5f : wheel.ReadPedal(b);
                bars[t].anchorMax = new Vector2(Mathf.Clamp01(v), 1f);
            }
            foreach (var t in ButtonTargets)
            {
                int id = calibration.GetButton(t);
                bindingTexts[t].text = id < 0 ? "belum" : "butang " + id + (wheel.ButtonDown(id) ? " (ditekan)" : "");
            }
        }

        // ------------------------------------------------------------------ build UI in code
        void Build()
        {
            root = new GameObject("Wheel Calibration VR Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; // WebXRCarRig converts it in VR
            canvas.sortingOrder = 30000;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);

            var panel = Box(root.transform, "Panel", Panel, new Vector2(1240, 1040));
            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(28, 28, 20, 20); layout.spacing = 6;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;

            Label(panel, "KALIBRASI STEERING WHEEL (VR)", 34, 46, FontStyle.Bold);
            infoText = Label(panel, "", 24, 64, FontStyle.Normal);
            rawText = Label(panel, "", 20, 58, FontStyle.Normal);

            foreach (var t in AxisTargets)
            {
                var row = RowBox(panel);
                Cell(row, WheelCalibrationUI.Label(t), 170);
                bindingTexts[t] = Cell(row, "", 130);
                var target = t;
                AddButton(row, "Kesan", 130, () => calibration.StartListening(target));
                invertTexts[t] = AddButton(row, "Invert", 190, () => { var b = calibration.Binding(target); b.invert = !b.invert; });
                deadzoneTexts[t] = AddButton(row, "DZ", 130, () => CycleDeadzone(calibration.Binding(target)));
                bars[t] = Bar(row, 300);
            }
            foreach (var t in ButtonTargets)
            {
                var row = RowBox(panel);
                Cell(row, WheelCalibrationUI.Label(t), 300);
                bindingTexts[t] = Cell(row, "", 300);
                var target = t;
                AddButton(row, "Kesan", 130, () => calibration.StartListening(target));
            }
            var bottom = RowBox(panel);
            AddButton(bottom, "Simpan", 260, () => { wheel.Save(); calibration.Status = "Disimpan dalam PlayerPrefs."; });
            AddButton(bottom, "Tutup", 260, () => calibration.SetOpen(false));
            Cell(bottom, "Atas/Bawah = pilih, Pilih = tekan, Kembali = tutup", 600);

            // Explicit, linear navigation: Up/Down walks through every button in order and
            // never jumps to other menus that share the same place in VR.
            for (int i = 0; i < order.Count; i++)
            {
                var nav = new Navigation { mode = Navigation.Mode.Explicit,
                    selectOnUp = order[(i - 1 + order.Count) % order.Count], selectOnDown = order[(i + 1) % order.Count] };
                order[i].navigation = nav;
            }
        }

        static void CycleDeadzone(AxisBinding b)
        {
            int next = 0;
            for (int i = 0; i < DeadzoneSteps.Length; i++) if (b.deadzone >= DeadzoneSteps[i] - .001f) next = (i + 1) % DeadzoneSteps.Length;
            b.deadzone = DeadzoneSteps[next];
        }

        RectTransform Box(Transform parent, string name, Color color, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            var rt = (RectTransform)go.transform; rt.sizeDelta = size;
            return rt;
        }

        RectTransform RowBox(RectTransform parent)
        {
            var row = Box(parent, "Row", Row, Vector2.zero);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 50;
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(10, 10, 4, 4); h.spacing = 10;
            h.childControlWidth = h.childControlHeight = true; h.childForceExpandWidth = h.childForceExpandHeight = false;
            h.childAlignment = TextAnchor.MiddleLeft;
            return row;
        }

        Text Label(RectTransform parent, string value, int size, float height, FontStyle style)
        {
            var t = MakeText(parent, value, size, style);
            t.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return t;
        }

        Text Cell(RectTransform row, string value, float width)
        {
            var t = MakeText(row, value, 24, FontStyle.Normal);
            var le = t.gameObject.AddComponent<LayoutElement>(); le.preferredWidth = width; le.preferredHeight = 42;
            return t;
        }

        Text MakeText(Transform parent, string value, int size, FontStyle style)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = font; t.fontSize = size; t.fontStyle = style; t.color = Color.white; t.text = value;
            t.alignment = TextAnchor.MiddleLeft; t.supportRichText = true; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        // Returns the button's label so Refresh() can change it (e.g. "Invert: YA").
        Text AddButton(RectTransform row, string label, float width, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(label + " Button", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(row, false);
            var le = go.AddComponent<LayoutElement>(); le.preferredWidth = width; le.preferredHeight = 42;
            var button = go.GetComponent<Button>();
            var colors = button.colors;
            colors.normalColor = ButtonColor; colors.highlightedColor = Selected; colors.selectedColor = Selected; colors.pressedColor = Color.white;
            button.colors = colors;
            button.onClick.AddListener(onClick);
            var text = MakeText(go.transform, label, 24, FontStyle.Bold);
            text.alignment = TextAnchor.MiddleCenter; text.color = Color.black;
            var rt = (RectTransform)text.transform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.sizeDelta = Vector2.zero;
            order.Add(button);
            return text;
        }

        RectTransform Bar(RectTransform row, float width)
        {
            var back = Box(row, "Bar", new Color(0f, 0f, 0f, .5f), Vector2.zero);
            var le = back.gameObject.AddComponent<LayoutElement>(); le.preferredWidth = width; le.preferredHeight = 26;
            var fill = Box(back, "Fill", new Color32(80, 200, 120, 255), Vector2.zero);
            fill.anchorMin = Vector2.zero; fill.anchorMax = new Vector2(0f, 1f); fill.pivot = new Vector2(0f, .5f);
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            return fill;
        }
    }
}
