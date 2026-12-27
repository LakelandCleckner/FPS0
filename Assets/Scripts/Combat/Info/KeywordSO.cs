using UnityEngine;
using UnityEngine.Serialization;

namespace Combat.Info
{
    // A rules word shown as a link in descriptions (Burn, Slow, Shield). Hover or click it for its popup.
    [CreateAssetMenu(fileName = "Keyword", menuName = "Combat/Info/Keyword")]
    public class KeywordSO : ScriptableObject
    {
        [Tooltip("Stable id. Generators look up built-in keywords by it (slow, pool, explode, stack, precision, shield).")]
        public string id = "";
        public string displayName = "";
        [FormerlySerializedAs("color")] public Color authoredColor = new Color(0.55f, 0.8f, 1f, 1f);
        public Sprite icon;
        [Tooltip("General rule, shown at the top of the popup. Numbers for the specific source are added under it.")]
        [TextArea(2, 6)] public string description = "";

        // Keywords made in an element's color follow the player's color set
        public Color color => ColorSets.Keyword(authoredColor);

        public string Name => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
    }
}
