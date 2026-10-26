using UnityEngine;

namespace RoadSense.Scenarios
{
    public sealed class ReverseParkingLineDetector : MonoBehaviour
    {
        public ReverseParkingScenario scenario;
        void OnTriggerEnter(Collider other) { if (scenario) scenario.RegisterParkingLine(other); }
        void OnTriggerStay(Collider other) { if (scenario) scenario.RegisterParkingLine(other); }
    }
}
