using UnityEngine;
using UnityEngine.UI;

namespace RoadSense.Sim
{
    /// <summary>Drives the uGUI HUD built by the scene builder. All refs are plain Text/Image/RawImage.</summary>
    public class HudUI : MonoBehaviour
    {
        public PlayerCar car;
        public WorldSettings world;
        public Text speed, speedUnit, limit, gear, rpm, fuel, score, objective, detail, instructor, banner, gps, gpsDist, clock, hint, lessonList;
        public Image limitRing, leftArrow, rightArrow, fuelBar, rpmBar, instructorBg, collisionWarn;
        public RawImage minimap, mirror;
        public GameObject pausePanel, reportPanel;
        public Text report;

        static readonly Color ok = new Color(.2f, .85f, .45f), warn = new Color(.95f, .35f, .25f), tip = new Color(.25f, .55f, .95f);
        float warnFlash;

        void Update()
        {
            if (car == null) return;
            RuleMonitor rm = RuleMonitor.Instance;
            speed.text = Mathf.RoundToInt(car.SpeedKmh).ToString();
            bool over = rm != null && car.SpeedKmh > rm.CurrentSpeedLimit + 3f;
            speed.color = over ? warn : Color.white;
            if (limit != null) { limit.text = rm != null ? rm.CurrentSpeedLimit.ToString("0") : "-"; limit.transform.parent.gameObject.SetActive(world == null || world.ShowSpeedLimit); }
            gear.text = car.GearLabel + (car.manualTransmission ? " M" : " A");
            rpm.text = Mathf.RoundToInt(car.Rpm / 100f) * 100 + " rpm";
            if (rpmBar != null) rpmBar.fillAmount = Mathf.InverseLerp(0f, car.maxRpm, car.Rpm);
            fuel.text = $"Fuel {car.fuelLitres / car.tankLitres * 100f:0}%";
            if (fuelBar != null) { fuelBar.fillAmount = car.fuelLitres / car.tankLitres; fuelBar.color = fuelBar.fillAmount < 0.15f ? warn : ok; }
            leftArrow.color = car.Indicator == -1 && car.IndicatorLit ? ok : new Color(1f, 1f, 1f, .15f);
            rightArrow.color = car.Indicator == 1 && car.IndicatorLit ? ok : new Color(1f, 1f, 1f, .15f);

            DrivingScore ds = DrivingScore.Instance;
            if (ds != null) { score.text = $"Score {ds.Overall}"; score.color = ds.Overall >= 80 ? ok : ds.Overall >= 60 ? Color.yellow : warn; }

            LessonManager lm = LessonManager.Instance;
            if (lm != null)
            {
                var st = lm.CurrentStep;
                objective.text = lm.Running ? $"Lesson {lm.lessonIndex + 1}: {lm.Current.title}\n{st?.prompt}" : lm.FreeDrive ? "Free Drive" : "Press Enter to start the next lesson";
                detail.text = st?.detail != null ? st.detail() : "";
                banner.text = lm.Banner;
                if (pausePanel != null) pausePanel.SetActive(lm.Paused && !lm.Running && !lm.FreeDrive);
                if (lessonList != null)
                {
                    string s = "";
                    for (int i = 0; i < lm.lessons.Count; i++) s += (i < Progress.LessonsCompleted ? "[done] " : i == Progress.LessonsCompleted ? "[next] " : "[locked] ") + (i + 1) + ". " + lm.lessons[i].title + "\n";
                    s += Progress.FreeDriveUnlocked ? "\nF. Free Drive (unlocked)" : "\nFree Drive unlocks after lesson 8  (Ctrl+F to preview)";
                    lessonList.text = s;
                }
            }

            Instructor ins = Instructor.Instance;
            if (ins != null)
            {
                instructor.text = ins.Current;
                instructorBg.color = ins.Current == "" ? Color.clear : ins.IsWarning ? new Color(warn.r, warn.g, warn.b, .85f) : new Color(tip.r, tip.g, tip.b, .8f);
            }

            Navigation nav = Navigation.Instance;
            bool showGps = nav != null && nav.HasRoute && (world == null || world.ShowGps);
            gps.text = showGps ? nav.Instruction : "";
            gpsDist.text = showGps ? $"{nav.DistanceToDestination:0} m to {nav.DestinationName}" : "";

            if (world != null && clock != null) clock.text = world.TimeLabel + "  " + WorldSettings.WeatherNames[world.weather] + "  Assist " + world.assistLevel + "/3";

            // Collision warning: anything with a rigidbody within braking distance ahead.
            if (collisionWarn != null)
            {
                bool danger = false;
                if (world == null || world.assistLevel >= 2)
                {
                    float look = 3f + car.SpeedKmh * 0.18f;
                    danger = car.ForwardSpeed > 2f && Physics.SphereCast(car.transform.position + Vector3.up * 0.8f + car.transform.forward * 2.3f, 0.8f, car.transform.forward, out RaycastHit h, look, ~0, QueryTriggerInteraction.Ignore) && h.rigidbody != null;
                }
                warnFlash += Time.deltaTime * 8f;
                collisionWarn.enabled = danger && Mathf.Sin(warnFlash) > 0f;
            }

            if (hint != null) hint.text = "W/S drive  A/D steer  Space handbrake  Q/E signals  H horn  C camera  M manual  R reset  Esc pause  N time  V weather  B assist";
        }
    }
}
