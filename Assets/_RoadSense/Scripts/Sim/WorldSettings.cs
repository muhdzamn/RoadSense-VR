using UnityEngine;
using UnityEngine.InputSystem;

namespace RoadSense.Sim
{
    /// <summary>Day/night cycle, weather and assist level for Free Drive. N = cycle time of day, V = cycle weather, B = beginner assist level.</summary>
    public class WorldSettings : MonoBehaviour
    {
        public Light sun;
        public ParticleSystem rain;
        public float dayLengthMinutes = 12f;
        [Range(0f, 24f)] public float hour = 10f;
        public bool advanceTime;
        public int weather;                  // 0 clear, 1 overcast, 2 rain, 3 fog
        public Light[] streetLights;
        public PlayerCar car;
        public int assistLevel = 3;          // 3 full beginner, 0 none

        public bool Night => hour < 6.5f || hour > 18.8f;
        public static readonly string[] WeatherNames = { "Clear", "Overcast", "Rain", "Fog" };

        void Start() { assistLevel = Progress.AssistLevel; Apply(); }

        void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.nKey.wasPressedThisFrame) { hour = (hour + 4f) % 24f; }
                if (kb.vKey.wasPressedThisFrame) { weather = (weather + 1) % 4; }
                if (kb.bKey.wasPressedThisFrame) { assistLevel = (assistLevel + 3) % 4; Progress.AssistLevel = assistLevel; Instructor.Instance?.Warn("Assist level " + assistLevel + "/3"); }
                if (kb.tKey.wasPressedThisFrame) advanceTime = !advanceTime;
            }
            if (advanceTime) hour = (hour + Time.deltaTime * 24f / (dayLengthMinutes * 60f)) % 24f;
            Apply();
        }

        void Apply()
        {
            if (sun != null)
            {
                float t = (hour - 6f) / 12f;                       // 0 at sunrise, 1 at sunset
                sun.transform.rotation = Quaternion.Euler(Mathf.Lerp(-10f, 190f, t), 328f, 0f);
                float day = Mathf.Clamp01(Mathf.Sin(t * Mathf.PI) * 1.3f);
                float wx = weather == 0 ? 1f : weather == 1 ? 0.55f : weather == 2 ? 0.4f : 0.5f;
                sun.intensity = Mathf.Lerp(0.02f, 1.6f, day) * wx;
                sun.color = Color.Lerp(new Color(1f, .55f, .3f), new Color(1f, .95f, .85f), Mathf.Clamp01(day * 2f));
                RenderSettings.ambientIntensity = Mathf.Lerp(0.15f, 1f, day) * wx;
                RenderSettings.ambientSkyColor = Color.Lerp(new Color(.03f, .04f, .08f), new Color(.53f, .65f, .74f), day) * wx;
                RenderSettings.ambientEquatorColor = RenderSettings.ambientSkyColor * 0.7f;
                RenderSettings.ambientGroundColor = RenderSettings.ambientSkyColor * 0.35f;
            }
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = weather == 3 ? 15f : weather == 2 ? 120f : 500f;
            RenderSettings.fogEndDistance = weather == 3 ? 140f : weather == 2 ? 520f : 1400f;
            RenderSettings.fogColor = Night ? new Color(.05f, .06f, .09f) : weather == 0 ? new Color(.66f, .75f, .78f) : new Color(.6f, .62f, .64f);
            if (rain != null) { var em = rain.emission; em.enabled = weather == 2; }
            if (streetLights != null) foreach (Light l in streetLights) if (l != null) l.enabled = Night || weather == 3;
            if (car != null) foreach (Light h in car.GetComponentsInChildren<Light>()) if (h.name.StartsWith("Head")) h.enabled = Night || weather >= 2;
            if (Instructor.Instance != null) Instructor.Instance.enabledInstructor = assistLevel >= 1;
        }

        public bool ShowSpeedLimit => assistLevel >= 1;
        public bool ShowGps => assistLevel >= 2;
        public bool ShowReminders => assistLevel >= 3;
        public string TimeLabel => $"{Mathf.FloorToInt(hour):00}:{Mathf.FloorToInt((hour % 1f) * 60f):00}";
    }
}
