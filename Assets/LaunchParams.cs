using System;
using UnityEngine;

namespace RoadSense.Sim
{
    public static class LaunchParams
    {
        public static string Scenario { get; private set; } = "";
        public static string LinkCode { get; private set; } = "";

#if UNITY_EDITOR
        public static string EditorTestUrl = "";
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Read()
        {
            string url = Application.absoluteURL;
#if UNITY_EDITOR
            if (string.IsNullOrEmpty(url)) url = EditorTestUrl;
#endif
            if (string.IsNullOrEmpty(url)) return;

            int hash = url.IndexOf('#');
            if (hash >= 0) url = url.Substring(0, hash);
            int q = url.IndexOf('?');
            if (q < 0 || q == url.Length - 1) return;

            foreach (var pair in url.Substring(q + 1).Split('&'))
            {
                int eq = pair.IndexOf('=');
                if (eq <= 0) continue;
                string key = Uri.UnescapeDataString(pair.Substring(0, eq)).ToLowerInvariant();
                string value = Uri.UnescapeDataString(pair.Substring(eq + 1));
                if (key == "scenario") Scenario = value.Trim().ToLowerInvariant();
                else if (key == "code") LinkCode = value.Trim();
            }
        }
    }
}