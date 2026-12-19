#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace Combat.Runs
{
    // Editor only: a run on a map asked for from the Map Lab before play mode, handed to the run launch as the Dungeon loads.
    public static class MapLabLaunch
    {
        private const string MapKey = "FPS0.MapLab.LaunchMap";
        private const string TierKey = "FPS0.MapLab.LaunchTier";

        public static void Set(MapSO map, int tier)
        {
            SessionState.SetString(MapKey, AssetDatabase.GetAssetPath(map));
            SessionState.SetInt(TierKey, Mathf.Max(1, tier));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Take()
        {
            string path = SessionState.GetString(MapKey, "");
            if (string.IsNullOrEmpty(path)) return;
            int tier = SessionState.GetInt(TierKey, 1);
            SessionState.EraseString(MapKey);
            SessionState.EraseInt(TierKey);
            var map = AssetDatabase.LoadAssetAtPath<MapSO>(path);
            if (map == null) { Debug.LogWarning("[Map Lab] No map at " + path + "."); return; }
            RunLaunch.Request(tier, stay: true);
            RunLaunch.RequestMap(map);
        }
    }
}
#endif
