using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Combat.Audio.EditorTools
{
    // Plays a sound from the Sound Library. In play mode it goes through the game's own player and limits; otherwise through one hidden source.
    internal sealed class SoundPreview
    {
        public const int CrowdSize = 20;
        private const float CrowdSeconds = 1.5f;

        private struct CrowdPlay
        {
            public SoundSO Sound;
            public double Time;
            public float Distance;
        }

        private readonly List<CrowdPlay> crowd = new List<CrowdPlay>();
        private AudioSource source;
        private AudioClip lastClip;

        // Null when it played, otherwise why it didn't
        public string Play(SoundSO sound, float distance)
        {
            if (Application.isPlaying) return PlayInGame(sound, distance);

            var clip = sound.Pick(lastClip);
            if (clip == null) return "It has no clip.";
            if (sound.inWorld && distance > sound.farDistance) return $"It isn't played when it starts farther away than {sound.farDistance:0.#} meters.";

            if (source == null)
                source = EditorUtility.CreateGameObjectWithHideFlags("Sound Library preview", HideFlags.HideAndDontSave, typeof(AudioSource)).GetComponent<AudioSource>();
            lastClip = clip;
            source.Stop();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.clip = clip;
            source.pitch = Random.Range(sound.pitch.x, sound.pitch.y);
            source.volume = Random.Range(sound.volume.x, sound.volume.y) * Loudness(sound, distance);
            source.Play();
            return null;
        }

        private static string PlayInGame(SoundSO sound, float distance)
        {
            if (!SoundPlayer.Ready) return "The sound player isn't running.";
            var ears = SoundPlayer.Ears;
            if (ears == null) return "No scene has an audio listener.";

            SoundPlayer.Histories.TryGetValue(sound, out var history);
            int played = history?.Played ?? 0, far = history?.TooFar ?? 0, room = history?.NoRoom ?? 0;
            SoundPlayer.PlayAt(sound, ears.position + ears.forward * distance);
            if (!SoundPlayer.Histories.TryGetValue(sound, out history)) return "It wasn't played.";
            if (history.Played > played) return null;
            if (history.TooFar > far) return $"It isn't played when it starts farther away than {sound.farDistance:0.#} meters.";
            if (history.NoRoom > room) return "Skipped: more important sounds fill its limit.";
            return "Skipped: it has no clip, or the same clip played a moment ago.";
        }

        // Many plays within a moment, all around the player and at half to one and a half times the distance
        public void Crowd(SoundSO sound, float distance)
        {
            for (int i = 0; i < CrowdSize; i++)
                crowd.Add(new CrowdPlay
                {
                    Sound = sound,
                    Time = EditorApplication.timeSinceStartup + Random.Range(0f, CrowdSeconds),
                    Distance = distance * Random.Range(0.5f, 1.5f)
                });
        }

        // Called every editor update, to play the crowd as its times come up
        public void Tick()
        {
            if (crowd.Count == 0) return;
            var ears = SoundPlayer.Ears;
            if (ears == null) { crowd.Clear(); return; }

            double now = EditorApplication.timeSinceStartup;
            for (int i = crowd.Count - 1; i >= 0; i--)
            {
                var play = crowd[i];
                if (play.Time > now) continue;
                crowd.RemoveAt(i);
                if (play.Sound == null) continue;
                var around = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
                SoundPlayer.PlayAt(play.Sound, ears.position + around * play.Distance);
            }
        }

        // Share of full volume left at a distance, the same curve the game's sources use
        public static float Loudness(SoundSO sound, float distance)
            => sound.inWorld ? sound.nearDistance / Mathf.Max(sound.nearDistance, distance) : 1f;

        public void Stop()
        {
            crowd.Clear();
            if (source != null) source.Stop();
        }

        public void Clear()
        {
            crowd.Clear();
            if (source != null) Object.DestroyImmediate(source.gameObject);
            source = null;
        }
    }
}
