using UnityEngine;
using UnityEngine.Rendering.Universal;

// Mixes the color a player can't see into the ones they can. White and gray stay as they are.
public static class WorldColorFilter
{
    // Red, green and blue out, each from red, green and blue in, in percent
    private static readonly Vector3[] None = { new Vector3(100f, 0f, 0f), new Vector3(0f, 100f, 0f), new Vector3(0f, 0f, 100f) };
    private static readonly Vector3[] RedWeak = { new Vector3(100f, 0f, 0f), new Vector3(47.9f, 47.7f, 4.4f), new Vector3(59.7f, -68.9f, 109.2f) };
    private static readonly Vector3[] GreenWeak = { new Vector3(100f, 0f, 0f), new Vector3(16.3f, 72.5f, 11.2f), new Vector3(45.5f, -64.6f, 119.1f) };
    private static readonly Vector3[] BlueWeak = { new Vector3(74.1f, -40.7f, 66.6f), new Vector3(7.5f, 58.5f, 34f), new Vector3(0f, 0f, 100f) };

    public static void Show(ChannelMixer mixer)
    {
        var kind = GameSettings.WorldFilter.Value;
        mixer.active = kind != GameSettings.WorldFilterKind.Off;
        var full = kind == GameSettings.WorldFilterKind.RedWeak ? RedWeak : kind == GameSettings.WorldFilterKind.GreenWeak ? GreenWeak
                 : kind == GameSettings.WorldFilterKind.BlueWeak ? BlueWeak : None;
        float share = GameSettings.WorldFilterStrength.Value / 100f;
        Vector3 red = Vector3.Lerp(None[0], full[0], share), green = Vector3.Lerp(None[1], full[1], share), blue = Vector3.Lerp(None[2], full[2], share);
        mixer.redOutRedIn.Override(red.x);
        mixer.redOutGreenIn.Override(red.y);
        mixer.redOutBlueIn.Override(red.z);
        mixer.greenOutRedIn.Override(green.x);
        mixer.greenOutGreenIn.Override(green.y);
        mixer.greenOutBlueIn.Override(green.z);
        mixer.blueOutRedIn.Override(blue.x);
        mixer.blueOutGreenIn.Override(blue.y);
        mixer.blueOutBlueIn.Override(blue.z);
    }
}
