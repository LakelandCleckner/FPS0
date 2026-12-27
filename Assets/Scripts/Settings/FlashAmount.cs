using UnityEngine;

// How strong flashes are, from the Flashes setting.
public static class FlashAmount
{
    // What a blast keeps at 0 %, so its reach can still be seen
    private const float LeastBlast = 0.15f;

    public static float Share => GameSettings.Flashes.Value / 100f;
    public static float OfBlast => Mathf.Lerp(LeastBlast, 1f, Share);
}
