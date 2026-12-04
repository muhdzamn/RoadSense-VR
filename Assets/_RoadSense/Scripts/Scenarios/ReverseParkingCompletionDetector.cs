using UnityEngine;

namespace RoadSense.Scenarios
{
    public sealed class ReverseParkingCompletionDetector : MonoBehaviour
    {
        public ReverseParkingScenario scenario;
        bool IsPlayer(Collider other) => scenario && scenario.player && other.attachedRigidbody == scenario.player.Body;
        void OnTriggerEnter(Collider other) { if (IsPlayer(other)) scenario.PlayerInTargetZone = true; }
        void OnTriggerStay(Collider other) { if (IsPlayer(other)) scenario.PlayerInTargetZone = true; }
        void OnTriggerExit(Collider other) { if (IsPlayer(other)) scenario.PlayerInTargetZone = false; }
    }
}
