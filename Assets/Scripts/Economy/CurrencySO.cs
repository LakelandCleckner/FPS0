using UnityEngine;

namespace Combat.Economy
{
    // One currency (Gold or a rarity coin). Saved by id.
    [CreateAssetMenu(fileName = "Currency", menuName = "Combat/Economy/Currency")]
    public class CurrencySO : ScriptableObject
    {
        [Tooltip("Stable save id; don't change it once saves exist.")]
        public string id = "";
        [Tooltip("Empty = the asset name.")]
        public string displayName = "";
        public Color color = Color.white;
        [Tooltip("Lower shows first.")]
        public int sortOrder;
        [Tooltip("Empty for now.")]
        public Sprite icon;

        public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;
    }
}
