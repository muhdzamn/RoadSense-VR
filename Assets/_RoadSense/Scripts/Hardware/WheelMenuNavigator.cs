using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RoadSense.Hardware
{
    /// <summary>
    /// Lets the wheel's menu buttons drive any uGUI menu (Scenario Selection, result screens,
    /// settings) through the normal EventSystem:
    ///   Up / Down -> move the selection to the next Button (uGUI "automatic" navigation)
    ///   Select    -> "submit" the selected Button = the same as clicking it
    ///   Back      -> closes the calibration screen; otherwise ScenarioSelectionSystem uses it.
    /// Runs right after WheelInput (-100) and before normal scripts (0).
    /// </summary>
    [DefaultExecutionOrder(-90)]
    [RequireComponent(typeof(WheelInput))]
    public sealed class WheelMenuNavigator : MonoBehaviour
    {
        WheelInput wheel;
        WheelCalibrationUI calibration;
        WheelCalibrationVRPanel vrPanel;

        void Awake()
        {
            wheel = GetComponent<WheelInput>();
            calibration = GetComponent<WheelCalibrationUI>();
            vrPanel = GetComponent<WheelCalibrationVRPanel>(); // may be added after us: looked up again below
        }

        void Start() { if (!vrPanel) vrPanel = GetComponent<WheelCalibrationVRPanel>(); }

        void Update()
        {
            bool up = wheel.MenuUpPressed, down = wheel.MenuDownPressed, select = wheel.MenuSelectPressed;

            // Calibration screen open. Consume all menu presses so nothing behind it reacts.
            //  - Flat screen (IMGUI): only "Back" (close) works.
            //  - VR (uGUI panel): Up / Down / Select also work, but only inside the panel.
            if (calibration && calibration.IsOpen)
            {
                bool back = wheel.MenuBackPressed && !calibration.IsDetecting;
                wheel.ConsumeMenuButtons();
                if (back) { calibration.SetOpen(false); return; }
                if (calibration.IsDetecting || !vrPanel || !vrPanel.Visible) return;
                Navigate(up, down, select, vrPanel.Owns, vrPanel.FirstSelectable);
                return;
            }

            Navigate(up, down, select, null, null);
        }

        // allowed == null: any menu. Otherwise the selection must stay inside "allowed".
        void Navigate(bool up, bool down, bool select, System.Func<GameObject, bool> allowed, Selectable first)
        {
            if (!up && !down && !select) return;
            var events = EventSystem.current;
            if (!events || !events.enabled) return;

            var current = events.currentSelectedGameObject;
            var selectable = current ? current.GetComponent<Selectable>() : null;
            if (!IsUsable(selectable) || (allowed != null && !allowed(current)))
            {
                // Nothing (valid) selected yet: the first press just highlights the top button.
                if (!first) first = TopMostSelectable();
                if (first) events.SetSelectedGameObject(first.gameObject);
                return;
            }

            if (up) Select(events, selectable.FindSelectableOnUp());
            else if (down) Select(events, selectable.FindSelectableOnDown());
            else ExecuteEvents.Execute(current, new BaseEventData(events), ExecuteEvents.submitHandler);
        }

        static void Select(EventSystem events, Selectable next)
        {
            if (IsUsable(next)) events.SetSelectedGameObject(next.gameObject);
        }

        static bool IsUsable(Selectable s) => s && s.isActiveAndEnabled && s.IsInteractable();

        // The visible, clickable button highest on the screen.
        static Selectable TopMostSelectable()
        {
            Selectable best = null;
            foreach (var s in Selectable.allSelectablesArray)
                if (IsUsable(s) && (!best || s.transform.position.y > best.transform.position.y)) best = s;
            return best;
        }
    }
}
