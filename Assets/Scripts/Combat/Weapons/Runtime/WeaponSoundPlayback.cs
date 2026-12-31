using UnityEngine;
using Combat.Audio;

namespace Combat.Weapons
{
    // Plays one held weapon's shots, reload, draw and empty click, straight to the ears. What the weapon has no clips for uses the shared sounds.
    public sealed class WeaponSoundPlayback
    {
        private const int ReloadParts = 3;
        private const int WithoutReady = 2;

        // One part's clips and the last one played
        private sealed class Part
        {
            private readonly AudioClip[] clips;
            private AudioClip last;

            public Part(AudioClip[] clips) => this.clips = clips;

            public bool IsSet => clips != null && clips.Length > 0;
            public AudioClip Next() => last = SoundSO.Pick(clips, last);
            public AudioClip At(int index) => clips[Mathf.Max(0, index) % clips.Length];
        }

        private readonly WeaponSO weapon;
        private readonly WeaponAmmo ammo;
        private readonly WeaponSoundsSO own;
        private readonly Part shot, draw, empty, open, shell, close;
        private readonly Part[] magazine;

        // The next part of a magazine reload; past the last = nothing left to play
        private int next = ReloadParts;
        private int last = ReloadParts;

        public WeaponSoundPlayback(WeaponSO weapon, WeaponAmmo ammo)
        {
            this.weapon = weapon;
            this.ammo = ammo;
            own = weapon != null ? weapon.sounds : null;
            shot = new Part(own != null ? own.shot : null);
            draw = new Part(own != null ? own.draw : null);
            empty = new Part(own != null ? own.empty : null);
            open = new Part(own != null ? own.open : null);
            shell = new Part(own != null ? own.shell : null);
            close = new Part(own != null ? own.close : null);
            magazine = new[]
            {
                new Part(own != null ? own.magazineOut : null),
                new Part(own != null ? own.magazineIn : null),
                new Part(own != null ? own.ready : null)
            };
            if (own != null) own.Load();
        }

        public void Shot(int burstIndex)
        {
            AudioClip clip = weapon != null ? weapon.fireClip : null;
            if (shot.IsSet) clip = own.burstInOrder ? shot.At(burstIndex) : shot.Next();
            SoundPlayer.Play(GameSoundsSO.Active.weaponShot, clip);
        }

        public void Empty()
            => SoundPlayer.Play(GameSoundsSO.Active.emptyClick, empty.IsSet ? empty.Next() : weapon != null ? weapon.emptyClip : null);

        public void Draw() => PlayPart(GameSoundsSO.Active.weaponDraw, draw);

        // The handle or slide springing home outside a reload
        public void Ready() => PlayPart(GameSoundsSO.Active.reload, magazine[ReloadParts - 1]);

        // Also when an empty magazine starts it. A stowed weapon that a perk reloads stays silent.
        public void ReloadStarted()
        {
            Stop();
            if (!ammo.IsHeld) return;
            if (ammo.IsShellReload && own != null && own.HasShellReload) PlayPart(GameSoundsSO.Active.reload, open);
            else if (!ammo.IsShellReload && own != null && own.HasMagazineReload)
            {
                // A staged reload starts at the stage it is on, and works the slide only on an empty gun
                next = ammo.IsStagedReload ? (int)ammo.Stage : 0;
                last = ammo.IsStagedReload && !ammo.ReloadFromEmpty ? WithoutReady : ReloadParts;
            }
            else SoundPlayer.Play(GameSoundsSO.Active.reload, weapon != null ? weapon.reloadClip : null);
        }

        public void ShellInserted()
        {
            if (ammo.IsHeld) PlayPart(GameSoundsSO.Active.reload, shell);
        }

        // After the last shell, or when firing cuts the reload short
        public void ShellsDone()
        {
            if (ammo.IsHeld) PlayPart(GameSoundsSO.Active.reload, close);
        }

        // The reload was cancelled: its later parts aren't played
        public void Stop() => next = ReloadParts;

        public void Tick()
        {
            if (next >= last) return;
            if (!ammo.IsHeld) { Stop(); return; }
            // A finished reload counts as full, so a long frame can't skip the last part
            float progress = ammo.IsReloading ? ammo.ReloadProgress : 1f;
            while (next < last && progress >= At(next)) PlayPart(GameSoundsSO.Active.reload, magazine[next++]);
        }

        private float At(int part) => part == 0 ? own.magazineOutAt : part == 1 ? own.magazineInAt : own.readyAt;

        private static void PlayPart(SoundSO sound, Part part)
        {
            if (part.IsSet) SoundPlayer.Play(sound, part.Next());
        }
    }
}
