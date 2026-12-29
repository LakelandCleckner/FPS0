using UnityEngine;
using UnityEngine.Audio;

namespace Combat.Audio
{
    // Volume of each group and of everything, 0 to 100. 100 is the mixer's own level, 0 is silent.
    public static class SoundMixer
    {
        public const string OverallParameter = "Overall";
        private const float Silent = -80f;

        private static AudioMixer mixer;
        private static float overall = 100f;
        private static float[] volumes = Full();
        private static string[] parameters;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            mixer = null;
            overall = 100f;
            volumes = Full();
        }

        // Name of the group's volume inside the mixer
        public static string Parameter(SoundGroup group)
        {
            if (parameters == null)
            {
                parameters = new string[SoundGroups.Count];
                for (int i = 0; i < parameters.Length; i++) parameters[i] = ((SoundGroup)i).ToString();
            }
            return parameters[(int)group];
        }

        public static float Overall => overall;
        public static float Volume(SoundGroup group) => volumes[(int)group];

        public static void SetOverall(float volume)
        {
            volume = Mathf.Clamp(volume, 0f, 100f);
            if (Mathf.Approximately(volume, overall)) return;
            overall = volume;
            Apply(OverallParameter, volume);
        }

        public static void SetVolume(SoundGroup group, float volume)
        {
            volume = Mathf.Clamp(volume, 0f, 100f);
            if (Mathf.Approximately(volume, volumes[(int)group])) return;
            volumes[(int)group] = volume;
            Apply(Parameter(group), volume);
        }

        // Called from Start, as a mixer ignores values set earlier. Groups at 100 are left alone, so the Audio Mixer window can still move them in play.
        internal static void Attach(AudioMixer target)
        {
            mixer = target;
            ApplyAll();
        }

        // Every volume again, for when sound has restarted
        internal static void ApplyAll()
        {
            if (overall < 100f) Apply(OverallParameter, overall);
            for (int i = 0; i < volumes.Length; i++)
                if (volumes[i] < 100f) Apply(Parameter((SoundGroup)i), volumes[i]);
        }

        // Follows how loud it seems to the ear: 50 is 12 decibels down
        public static float Decibels(float volume)
            => volume <= 0f ? Silent : Mathf.Max(Silent, 40f * Mathf.Log10(volume / 100f));

        private static void Apply(string parameter, float volume)
        {
            if (mixer == null) return;
            if (!mixer.SetFloat(parameter, Decibels(volume)))
                Debug.LogWarning("[Sound] The mixer has no exposed volume named " + parameter + ".");
        }

        private static float[] Full()
        {
            var all = new float[SoundGroups.Count];
            for (int i = 0; i < all.Length; i++) all[i] = 100f;
            return all;
        }
    }
}
