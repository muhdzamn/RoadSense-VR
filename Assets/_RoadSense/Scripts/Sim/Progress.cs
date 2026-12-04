using UnityEngine;

namespace RoadSense.Sim
{
    /// <summary>Save/progress via PlayerPrefs. ponytail: swap for JSON file when cloud sync needed.</summary>
    public static class Progress
    {
        public static int LessonsCompleted { get => PlayerPrefs.GetInt("rs_lessons", 0); set { PlayerPrefs.SetInt("rs_lessons", value); PlayerPrefs.Save(); } }
        public static int BestScore { get => PlayerPrefs.GetInt("rs_best", 0); set { PlayerPrefs.SetInt("rs_best", Mathf.Max(BestScore, value)); PlayerPrefs.Save(); } }
        public static bool FreeDriveUnlocked => LessonsCompleted >= 8;
        public static int AssistLevel { get => PlayerPrefs.GetInt("rs_assist", 3); set { PlayerPrefs.SetInt("rs_assist", Mathf.Clamp(value, 0, 3)); PlayerPrefs.Save(); } }
        public static void Reset() { PlayerPrefs.DeleteKey("rs_lessons"); PlayerPrefs.DeleteKey("rs_best"); PlayerPrefs.DeleteKey("rs_assist"); }
    }
}
