using UnityEngine;

namespace RoadSense.Scenarios
{
    public sealed class EmergencyBrakeTrigger : MonoBehaviour
    {
        public EmergencyBrakingScenario scenario;
        public void RequestEmergencyBraking() { if (scenario) scenario.BeginEmergencyBraking(); }
    }
}
