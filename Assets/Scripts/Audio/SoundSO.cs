using UnityEngine;

namespace Combat.Audio
{
    // One sound as data: its clips, how it varies, its group, and how it behaves when a lot is playing.
    [CreateAssetMenu(fileName = "Sound", menuName = "Combat/Audio/Sound")]
    public class SoundSO : ScriptableObject
    {
        [Tooltip("One is picked each time, never the same one twice in a row.")]
        public AudioClip[] clips = new AudioClip[0];
        [Tooltip("The volume slider and the limit this sound falls under.")]
        public SoundGroup group = SoundGroup.PickupsAndWorld;

        [Header("Variation (lowest and highest)")]
        [Tooltip("Volume from 0 to 1, picked between these two each time.")]
        public Vector2 volume = Vector2.one;
        [Tooltip("Pitch, 1 = as recorded, picked between these two each time.")]
        public Vector2 pitch = Vector2.one;

        [Header("Limits")]
        [Tooltip("When its group is full, a sound with a higher number replaces one with a lower number.")]
        [Range(0, 100)] public int importance = 50;
        [Tooltip("Most of this sound playing at once.")]
        [Min(1)] public int mostAtOnce = 4;
        [Tooltip("Shortest time between two plays of the same clip (seconds). A play sooner than this is skipped.")]
        [Min(0f)] public float shortestGap = 0.02f;

        [Header("Distance")]
        [Tooltip("On = heard from a place in the world. Off = the same volume everywhere.")]
        public bool inWorld;
        [Tooltip("Full volume inside this distance (meters).")]
        [Min(0.01f)] public float nearDistance = 1f;
        [Tooltip("Not played at all when it starts farther away than this (meters).")]
        [Min(0.02f)] public float farDistance = 500f;

        [Header("Pause")]
        [Tooltip("Keeps playing while the game is paused, for interface sounds and music.")]
        public bool playsWhilePaused;

        // Any of its clips except the last one played
        public AudioClip Pick(AudioClip previous) => Pick(clips, previous);

        public static AudioClip Pick(AudioClip[] clips, AudioClip previous)
        {
            if (clips == null || clips.Length == 0) return null;
            int start = Random.Range(0, clips.Length);
            for (int i = 0; i < clips.Length; i++)
            {
                var c = clips[(start + i) % clips.Length];
                if (c != null && c != previous) return c;
            }
            return clips[start];
        }

        private void OnValidate()
        {
            volume.x = Mathf.Clamp01(volume.x);
            volume.y = Mathf.Clamp(volume.y, volume.x, 1f);
            pitch.x = Mathf.Clamp(pitch.x, 0.1f, 3f);
            pitch.y = Mathf.Clamp(pitch.y, pitch.x, 3f);
            farDistance = Mathf.Max(farDistance, nearDistance + 0.01f);
        }
    }
}
