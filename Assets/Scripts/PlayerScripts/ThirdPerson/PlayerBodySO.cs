using UnityEngine;

// One playable body: its model, its first person arms and the few numbers the skeleton can't tell
[CreateAssetMenu(menuName = "FPS0/Player Body", fileName = "Body_New")]
public class PlayerBodySO : ScriptableObject
{
    [Tooltip("Body model with meshes 'Body' and 'Legs'. Empty = the body already in the prefab.")]
    public GameObject model;
    [Tooltip("First person arms model on the shared arms skeleton. Empty = arms stay as they are.")]
    public GameObject arms;
    [Tooltip("How far the gun is held out in front, for big bellies (m).")]
    [Range(0f, 0.2f)] public float gunForward = 0f;
    [Tooltip("How far back the body is drawn when looking down (m).")]
    [Range(0f, 0.5f)] public float legsBack = 0.2f;
    [Tooltip("Where the left hand fetches magazines, from the hips (m).")]
    public Vector3 belt = new Vector3(-0.2f, 0.1f, 0.1f);
}
