using System.Collections.Generic;
using UnityEngine;
using Combat.AI;

namespace Combat.Runs
{
    public enum MapTheme { City, Ruins, Wilderness, Medieval, Dungeon }

    // One run map: its scene, theme, size and look. A run loads the scene into the Dungeon.
    [CreateAssetMenu(fileName = "Map", menuName = "Combat/Runs/Map")]
    public class MapSO : ScriptableObject
    {
        [Tooltip("Stable id; never change it once used.")]
        public string id = "";
        public string displayName = "";
        public MapTheme theme = MapTheme.City;
        [Tooltip("Scene asset path. Pick the scene with the Scene field.")]
        public string scenePath = "";
        [Tooltip("Rough width across, in metres.")]
        [Min(10f)] public float size = 250f;

        [Header("Look")]
        public MapLook look = new MapLook();

        [Header("Variant")]
        [Tooltip("Corrupted version of this map for the high tier activity. Empty for now.")]
        public MapSO variant;

        [Header("Enemies")]
        [Tooltip("Squads only this map adds to the mix. Made behind the loading screen.")]
        public List<EnemySquadSO> squads = new List<EnemySquadSO>();

        public string Label => string.IsNullOrEmpty(displayName) ? name : displayName;
        public bool HasScene => !string.IsNullOrEmpty(scenePath);
        public string SceneName => System.IO.Path.GetFileNameWithoutExtension(scenePath);
    }

    // Sky and light while the map is loaded; the Dungeon's own come back after.
    [System.Serializable]
    public class MapLook
    {
        [Tooltip("Off keeps the Dungeon's sky and light.")]
        public bool apply;
        public Material skybox;
        [Tooltip("Flat ambient light.")]
        [ColorUsage(false, true)] public Color ambient = new Color(0.45f, 0.48f, 0.55f, 1f);
        [Tooltip("Colour of the scene's sun light.")]
        public Color sunColor = Color.white;
        [Min(0f)] public float sunIntensity = 1f;
    }
}
