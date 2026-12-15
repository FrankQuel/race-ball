using System;
using UnityEngine;

namespace RaceBall.StageThree
{
    public static class RaceEnvironment
    {
        public static bool Production { get; private set; }
        public static bool Dedicated { get; private set; }
        public static string Value => Production ? "production" : "development";
        public static string Read(string key) => Environment.GetEnvironmentVariable(key)?.Trim() ?? "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Initialize()
        {
            string value = Read("RACE_BALL_ENV");
#if UNITY_EDITOR
            if (value.Length == 0) value = UnityEditor.EditorPrefs.GetString("RaceBall.Environment", "production");
#endif
            Production = !string.Equals(value, "development", StringComparison.OrdinalIgnoreCase);
            Dedicated = Production && Read("RACE_BALL_SERVER") == "1" && !Application.isEditor;
        }
    }
}
