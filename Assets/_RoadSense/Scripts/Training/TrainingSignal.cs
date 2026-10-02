using UnityEngine;

namespace RoadSense.Training
{
    public class TrainingSignal : MonoBehaviour
    {
        public Renderer[] mainRed;
        public Renderer[] mainAmber;
        public Renderer[] mainGreen;
        public Renderer[] sideRed;
        public Renderer[] sideAmber;
        public Renderer[] sideGreen;
        public Material red;
        public Material amber;
        public Material green;
        public Material unlit;
        public bool MainGreen { get; private set; }
        public bool SideGreen { get; private set; }

        private float assessmentStart = -1f;
        public void BeginAssessment() { assessmentStart = Time.time; }

        private void Update()
        {
            float phase = assessmentStart >= 0 ? (Time.time - assessmentStart + 21f) % 40f : Time.timeSinceLevelLoad % 40f;
            MainGreen = phase < 17f;
            SideGreen = phase >= 21f && phase < 36f;
            bool mainYellow = phase >= 17f && phase < 20f;
            bool sideYellow = phase >= 36f && phase < 39f;
            Set(mainRed, !MainGreen && !mainYellow, red);
            Set(mainAmber, mainYellow, amber);
            Set(mainGreen, MainGreen, green);
            Set(sideRed, !SideGreen && !sideYellow, red);
            Set(sideAmber, sideYellow, amber);
            Set(sideGreen, SideGreen, green);
        }

        private void Set(Renderer[] lamps, bool active, Material material)
        {
            foreach (Renderer lamp in lamps) if (lamp != null) lamp.sharedMaterial = active ? material : unlit;
        }
    }
}
