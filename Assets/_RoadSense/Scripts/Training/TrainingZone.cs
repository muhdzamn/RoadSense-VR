using UnityEngine;

namespace RoadSense.Training
{
    public class TrainingZone : MonoBehaviour
    {
        public string scenarioName;
        public TrainingActor[] actors;
        public TrainingSignal signal;
        public bool checkRedLight;
        public bool completed;

        private void OnTriggerEnter(Collider other)
        {
            TrainingDriver driver = other.GetComponentInParent<TrainingDriver>();
            if (driver == null || completed) return;
            if (checkRedLight)
            {
                Debug.Log(signal != null && !signal.MainGreen ? "RoadSense assessment: entered junction without green signal." : "RoadSense assessment: green signal entry.");
                return;
            }
            completed = true;
            foreach (TrainingActor actor in actors) if (actor != null) actor.Activate();
            Debug.Log("RoadSense scenario: " + scenarioName + "; approach speed " + (Mathf.Abs(driver.Speed) * 3.6f).ToString("F1") + " km/h");
        }

        public void ResetScenario()
        {
            completed = false;
            foreach (TrainingActor actor in actors) if (actor != null) actor.ResetActor();
        }
    }
}
