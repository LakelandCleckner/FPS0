using System.Collections.Generic;
using UnityEngine;

namespace Combat.Audio
{
    // One weapon's own clips. How loud they are and how many play at once comes from the shared sounds; an empty part uses the shared clip.
    public class WeaponSoundsSO : ScriptableObject
    {
        [Header("Clips (one is picked each time, never the same one twice in a row)")]
        public AudioClip[] shot = new AudioClip[0];
        [Tooltip("The first shot of a burst plays the first clip, the second shot the second, and so on.")]
        public bool burstInOrder;
        public AudioClip[] draw = new AudioClip[0];
        public AudioClip[] empty = new AudioClip[0];

        [Header("Magazine reload")]
        public AudioClip[] magazineOut = new AudioClip[0];
        public AudioClip[] magazineIn = new AudioClip[0];
        [Tooltip("The slide, bolt or whatever makes it ready to fire.")]
        public AudioClip[] ready = new AudioClip[0];
        [Tooltip("When each part plays, as a share of the reload time, so a faster reload still lines up.")]
        [Range(0f, 0.95f)] public float magazineOutAt = 0.1f;
        [Range(0f, 0.95f)] public float magazineInAt = 0.5f;
        [Range(0f, 0.95f)] public float readyAt = 0.78f;

        [Header("Reload one at a time")]
        public AudioClip[] open = new AudioClip[0];
        public AudioClip[] shell = new AudioClip[0];
        public AudioClip[] close = new AudioClip[0];

        public bool HasMagazineReload => magazineOut.Length > 0 || magazineIn.Length > 0 || ready.Length > 0;
        public bool HasShellReload => open.Length > 0 || shell.Length > 0 || close.Length > 0;

        // Every clip that is set
        public IEnumerable<AudioClip> All()
        {
            foreach (var part in new[] { shot, draw, empty, magazineOut, magazineIn, ready, open, shell, close })
                foreach (var clip in part)
                    if (clip != null) yield return clip;
        }

        // Loads in the background, so the first play isn't late
        public void Load()
        {
            foreach (var clip in All())
                if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
        }
    }
}
