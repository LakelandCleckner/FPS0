using System;
using System.Collections.Generic;
using UnityEngine;

namespace Combat.Audio
{
    // How a sound file may be used. Saved by number: add at the end, never reorder.
    public enum SoundLicense
    {
        NotChecked = 0,
        NoCreditNeeded = 1,
        CreditNeeded = 2,
        Bought = 3,
        OwnWork = 4,
        MustBeReplaced = 5
    }

    // Where every sound file came from and what its license asks for. Kept beside the files, in the private art repository.
    public class SoundFilesSO : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            public AudioClip clip;
            [Tooltip("The website, pack or person it came from.")]
            public string source = "";
            [Tooltip("Page the file can be found on.")]
            public string link = "";
            public SoundLicense license = SoundLicense.NotChecked;
            [Tooltip("The line to show in the credits, when the license asks for one.")]
            public string credit = "";

            // Why it can't be released yet; null when it can
            public string Problem()
            {
                if (clip == null) return "The file is gone";
                if (license == SoundLicense.NotChecked) return "License not checked";
                if (license == SoundLicense.MustBeReplaced) return "Must be replaced before release";
                if (license == SoundLicense.CreditNeeded && string.IsNullOrWhiteSpace(credit)) return "Needs its credit line";
                return null;
            }
        }

        public List<Entry> files = new List<Entry>();
    }
}
