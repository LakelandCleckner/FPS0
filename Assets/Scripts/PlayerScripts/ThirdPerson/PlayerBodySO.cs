using UnityEngine;

// One playable body: its model, its first person arms and the few numbers the skeleton can't tell
[CreateAssetMenu(menuName = "FPS0/Player Body", fileName = "Body_New")]
public class PlayerBodySO : ScriptableObject
{
    [Tooltip("Saved with the player's character. Never change it once players have saves. Empty = characters on this body aren't saved.")]
    public string id = "";
    [Tooltip("Body model with meshes 'Body' and 'Legs'. Empty = the body already in the prefab.")]
    public GameObject model;
    [Tooltip("First person arms model on the shared arms skeleton. Empty = arms stay as they are.")]
    public GameObject arms;
    [Header("Collision")]
    [Tooltip("Standing height (m). Up to 2: enemies' walkable areas only guarantee that much room.")]
    [Range(1.2f, 2f)] public float height = 2f;
    [Tooltip("Half the width (m). Up to 0.42, so the player fits wherever enemies walk.")]
    [Range(0.2f, 0.42f)] public float radius = 0.36f;
    [Tooltip("Crouched height (m). The crouched camera stays 0.12 below this.")]
    [Range(0.85f, 1.2f)] public float crouchedHeight = 1.2f;

    [Header("Eyes and fit")]
    [Tooltip("Height of the eyes above the floor while holding a gun, standing and crouched (m). The camera goes here.")]
    public Vector2 eyeHeight = new Vector2(1.54f, 1.08f);
    [Tooltip("Where the eyes sit from the head bone, up and forward (m).")]
    public Vector2 eyesFromHead = new Vector2(0.14f, 0.09f);
    [Tooltip("How far the gun is held out in front, for big bellies (m).")]
    [Range(0f, 0.2f)] public float gunForward = 0f;
    [Tooltip("How far back the body is drawn when looking down (m).")]
    [Range(0f, 0.5f)] public float legsBack = 0.2f;
    [Tooltip("Where the left hand fetches magazines, from the hips (m).")]
    public Vector3 belt = new Vector3(-0.2f, 0.1f, 0.1f);
}
