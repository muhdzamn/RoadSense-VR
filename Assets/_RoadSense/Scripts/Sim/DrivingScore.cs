using UnityEngine;

namespace RoadSense.Sim
{
    /// <summary>Four weighted categories, each 0-100, overall is the weighted mean. Deductions decay slowly with clean driving.</summary>
    public class DrivingScore : MonoBehaviour
    {
        public static DrivingScore Instance { get; private set; }
        public float rules = 100f, control = 100f, parking = 100f, safety = 100f;
        public float recoveryPerMinute = 2f;

        void Awake() => Instance = this;

        public int Overall => Mathf.RoundToInt(rules * 0.35f + control * 0.25f + parking * 0.15f + safety * 0.25f);

        public void Register(Violation v)
        {
            switch (v)
            {
                case Violation.Speeding: rules -= 4f; break;
                case Violation.RedLight: rules -= 12f; safety -= 6f; break;
                case Violation.StopSign: rules -= 8f; break;
                case Violation.GiveWay: rules -= 6f; safety -= 4f; break;
                case Violation.NoSignal: rules -= 3f; break;
                case Violation.WrongSide: rules -= 10f; safety -= 8f; break;
                case Violation.LaneDeparture: control -= 2f; break;
                case Violation.HarshBrake: case Violation.HarshAccel: control -= 1.5f; break;
                case Violation.Collision: safety -= 12f; control -= 4f; break;
                case Violation.Pedestrian: safety -= 20f; rules -= 5f; break;
                case Violation.Parking: parking -= 8f; break;
            }
            Clamp();
        }

        public void ParkingResult(float accuracy01) { parking = Mathf.Lerp(parking, accuracy01 * 100f, 0.5f); Clamp(); }

        void Update()
        {
            float r = recoveryPerMinute / 60f * Time.deltaTime;
            rules = Mathf.Min(100f, rules + r); control = Mathf.Min(100f, control + r); safety = Mathf.Min(100f, safety + r * 0.5f);
        }

        void Clamp()
        {
            rules = Mathf.Clamp(rules, 0f, 100f); control = Mathf.Clamp(control, 0f, 100f);
            parking = Mathf.Clamp(parking, 0f, 100f); safety = Mathf.Clamp(safety, 0f, 100f);
        }

        public string Report() => $"Driving Score: {Overall}/100\n\nTraffic Rules: {rules:0}%\nVehicle Control: {control:0}%\nParking: {parking:0}%\nSafety: {safety:0}%";
        public void ResetScore() { rules = control = parking = safety = 100f; }
    }
}
