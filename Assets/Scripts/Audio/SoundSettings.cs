using UnityEngine;

namespace Combat.Audio
{
    // Hands the player's audio settings to the mixer and the sound device: once when play starts, then on every change.
    public static class SoundSettings
    {
        // The volume setting of each group, in SoundGroup order
        private static readonly NumberSetting[] volumes =
        {
            GameSettings.MusicVolume, GameSettings.AmbienceVolume, GameSettings.YourWeaponsVolume, GameSettings.EnemyWeaponsVolume,
            GameSettings.EnemiesVolume, GameSettings.ExplosionsAndElementsVolume, GameSettings.HitsAndKillsVolume,
            GameSettings.YourCharacterVolume, GameSettings.PickupsAndWorldVolume, GameSettings.InterfaceVolume
        };

        private static bool connected;

        internal static void Connect()
        {
            if (!connected)
            {
                connected = true;
                GameSettings.OverallVolume.Changed += ApplyVolumes;
                foreach (var volume in volumes) volume.Changed += ApplyVolumes;
                GameSettings.MonoSound.Changed += ApplyMono;
                AudioSettings.OnAudioConfigurationChanged += OnDeviceChanged;
                // Builds only: in the editor another window is in front all the time
#if !UNITY_EDITOR
                GameSettings.MuteInBackground.Changed += () => ApplyMute(Application.isFocused);
                Application.focusChanged += ApplyMute;
#endif
            }
            ApplyMono();
            ApplyVolumes();
        }

        // The mixer skips the ones that didn't change
        private static void ApplyVolumes()
        {
            // Not playing: the next play applies them, and the mixer asset stays as it is
            if (!Application.isPlaying) return;
            SoundMixer.SetOverall(GameSettings.OverallVolume.Value);
            for (int i = 0; i < volumes.Length; i++) SoundMixer.SetVolume((SoundGroup)i, volumes[i].Value);
        }

        // Restarts sound, which cuts off what is playing, so only when it isn't that way already
        private static void ApplyMono()
        {
            if (!Application.isPlaying) return;
            var wanted = GameSettings.MonoSound.Value ? AudioSpeakerMode.Mono : AudioSpeakerMode.Stereo;
            var device = AudioSettings.GetConfiguration();
            if (device.speakerMode == wanted) return;
            device.speakerMode = wanted;
            if (!AudioSettings.Reset(device)) Debug.LogWarning("[Sound] The sound device didn't accept " + wanted + ".");
        }

#if !UNITY_EDITOR
        private static void ApplyMute(bool focused) => AudioListener.volume = GameSettings.MuteInBackground.Value && !focused ? 0f : 1f;
#endif

        // Sound restarted: another device was plugged in, or ApplyMono did it. The mixer may be back at its own levels.
        private static void OnDeviceChanged(bool anotherDevice)
        {
            if (!Application.isPlaying) return;
            if (anotherDevice) ApplyMono();
            SoundMixer.ApplyAll();
        }
    }
}
