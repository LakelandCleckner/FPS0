using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Audio;
using Combat.Loading;

namespace Combat.Audio
{
    // What happened to one sound since play started, for the Sound Library.
    public sealed class SoundHistory
    {
        public int Played { get; internal set; }
        // Skipped: the same clip played a moment ago, it started too far away, or more important sounds filled its limit
        public int TooSoon { get; internal set; }
        public int TooFar { get; internal set; }
        public int NoRoom { get; internal set; }
        // Played, then replaced before it ended
        public int Replaced { get; internal set; }

        // The last play, for the gap between plays and picking a different clip
        internal double Time = double.MinValue;
        internal AudioClip Clip;
    }

    // A sound that is playing right now.
    public struct PlayingSound
    {
        public SoundSO Sound;
        public AudioClip Clip;
        // Meters from the ears; below 0 = the same volume everywhere
        public float Distance;
    }

    // Plays every sound in the game from a fixed set of sources and keeps each group to its limit. Lives across scenes.
    public class SoundPlayer : MonoBehaviour
    {
        // A replaced sound fades this long, so it doesn't click (seconds)
        private const float FadeSeconds = 0.03f;
        // On top of the group limits, for sounds that are fading out
        private const int FadingSources = 6;
        // Distances closer than this count as equal, so the older sound goes (meters)
        private const float SameDistance = 1f;
        private const float ListenerSearchInterval = 0.5f;

        private static readonly ProfilerMarker playMarker = new ProfilerMarker("Combat.Audio.Play");

        // One source and what it is playing
        private sealed class Voice
        {
            public AudioSource Source;
            public Transform At;
            public SoundSO Sound;
            public Transform Follow;
            public float Volume;
            public double Started;
            public float FadeLeft;
        }

        private sealed class Group
        {
            public AudioMixerGroup Output;
            public int Limit;
            public PoolStat Stat;
            public readonly List<Voice> Playing = new List<Voice>();
        }

        private static SoundPlayer instance;

        private readonly Group[] groups = new Group[SoundGroups.Count];
        private readonly Stack<Voice> free = new Stack<Voice>();
        private readonly List<Voice> fading = new List<Voice>();
        private readonly Dictionary<SoundSO, SoundHistory> histories = new Dictionary<SoundSO, SoundHistory>();
        private Transform listener;
        private double nextListenerSearch;

        // ------------------------------------------------------------------ playing

        // The same volume everywhere. A clip given here is used instead of the sound's own.
        public static void Play(SoundSO sound, AudioClip clip = null)
        {
            if (instance != null) instance.Begin(sound, clip, null, Vector3.zero, false);
        }

        // From a fixed spot, when the sound is set to be in the world
        public static void PlayAt(SoundSO sound, Vector3 position, AudioClip clip = null)
        {
            if (instance != null) instance.Begin(sound, clip, null, position, true);
        }

        // From something that moves; stays where it was if that is destroyed
        public static void PlayOn(SoundSO sound, Transform follow, AudioClip clip = null)
        {
            if (instance != null && follow != null) instance.Begin(sound, clip, follow, follow.position, true);
        }

        private void Begin(SoundSO sound, AudioClip clip, Transform follow, Vector3 position, bool placed)
        {
            if (sound == null) return;
            using var _ = playMarker.Auto();

            if (!histories.TryGetValue(sound, out var history)) histories[sound] = history = new SoundHistory();
            if (clip == null) clip = sound.Pick(history.Clip);
            if (clip == null) return;

            double now = Time.unscaledTimeAsDouble;
            if (clip == history.Clip && now - history.Time < sound.shortestGap) { history.TooSoon++; return; }

            bool inWorld = placed && sound.inWorld;
            float distance = inWorld ? DistanceTo(position) : 0f;
            if (inWorld && distance > sound.farDistance) { history.TooFar++; return; }

            var group = groups[(int)sound.group];
            if (!MakeRoom(group, sound, distance)) { history.NoRoom++; return; }

            history.Played++;
            history.Time = now;
            history.Clip = clip;

            var voice = TakeVoice();
            voice.Sound = sound;
            voice.Follow = inWorld ? follow : null;
            voice.Volume = Random.Range(sound.volume.x, sound.volume.y);
            voice.Started = now;
            if (inWorld) voice.At.position = position;

            var source = voice.Source;
            source.clip = clip;
            source.outputAudioMixerGroup = group.Output;
            source.volume = voice.Volume;
            source.pitch = Random.Range(sound.pitch.x, sound.pitch.y);
            source.spatialBlend = inWorld ? 1f : 0f;
            source.minDistance = sound.nearDistance;
            source.maxDistance = sound.farDistance;
            source.priority = 200 - sound.importance;
            source.ignoreListenerPause = sound.playsWhilePaused;
            source.Play();

            group.Playing.Add(voice);
            group.Stat.Out(false);
        }

        // ------------------------------------------------------------------ limits

        // False when everything playing matters more than the new sound
        private bool MakeRoom(Group group, SoundSO sound, float distance)
        {
            if (group.Limit <= 0) return false;

            int same = 0;
            foreach (var v in group.Playing) if (v.Sound == sound) same++;
            bool soundFull = same >= sound.mostAtOnce;
            if (!soundFull && group.Playing.Count < group.Limit) return true;

            int weakest = Weakest(group, soundFull ? sound : null, out float weakestDistance);
            if (weakest < 0) return false;
            int importance = group.Playing[weakest].Sound.importance;
            if (sound.importance < importance) return false;
            if (sound.importance == importance && distance > weakestDistance + SameDistance) return false;

            var replaced = group.Playing[weakest];
            Remove(group, weakest);
            histories[replaced.Sound].Replaced++;
            replaced.FadeLeft = FadeSeconds;
            fading.Add(replaced);
            return true;
        }

        // Least important, then farthest, then oldest; only = look at this sound alone
        private int Weakest(Group group, SoundSO only, out float weakestDistance)
        {
            int weakest = -1;
            weakestDistance = 0f;
            for (int i = 0; i < group.Playing.Count; i++)
            {
                var v = group.Playing[i];
                if (only != null && v.Sound != only) continue;
                float distance = v.Source.spatialBlend > 0f ? DistanceTo(v.At.position) : 0f;
                if (weakest >= 0 && !IsWeaker(v, distance, group.Playing[weakest], weakestDistance)) continue;
                weakest = i;
                weakestDistance = distance;
            }
            return weakest;
        }

        private static bool IsWeaker(Voice a, float aDistance, Voice b, float bDistance)
        {
            if (a.Sound.importance != b.Sound.importance) return a.Sound.importance < b.Sound.importance;
            if (Mathf.Abs(aDistance - bDistance) > SameDistance) return aDistance > bDistance;
            return a.Started < b.Started;
        }

        // Meters from the ears; 0 while no scene has a listener
        private float DistanceTo(Vector3 position)
        {
            var ears = FindListener();
            return ears != null ? Vector3.Distance(ears.position, position) : 0f;
        }

        private Transform FindListener()
        {
            if (listener == null || !listener.gameObject.activeInHierarchy)
            {
                double now = Time.unscaledTimeAsDouble;
                if (now >= nextListenerSearch)
                {
                    nextListenerSearch = now + ListenerSearchInterval;
                    var found = FindFirstObjectByType<AudioListener>();
                    listener = found != null ? found.transform : null;
                }
            }
            return listener;
        }

        // ------------------------------------------------------------------ sources

        // Every source is counted by a group or fading, so when none is free the oldest fade ends early
        private Voice TakeVoice()
        {
            if (free.Count == 0) EndFade(0);
            return free.Pop();
        }

        private void EndFade(int index)
        {
            var voice = fading[index];
            fading.RemoveAt(index);
            Release(voice);
        }

        private static void Remove(Group group, int index)
        {
            int end = group.Playing.Count - 1;
            group.Playing[index] = group.Playing[end];
            group.Playing.RemoveAt(end);
            group.Stat.In();
        }

        private void Release(Voice voice)
        {
            voice.Source.Stop();
            voice.Source.clip = null;
            voice.Sound = null;
            voice.Follow = null;
            free.Push(voice);
        }

        private void LateUpdate()
        {
            bool paused = AudioListener.pause;
            foreach (var group in groups)
                for (int i = group.Playing.Count - 1; i >= 0; i--)
                {
                    var v = group.Playing[i];
                    bool held = paused && !v.Source.ignoreListenerPause;
                    if (!held && !v.Source.isPlaying)
                    {
                        Remove(group, i);
                        Release(v);
                        continue;
                    }
                    if (v.Follow != null) v.At.position = v.Follow.position;
                }

            for (int i = fading.Count - 1; i >= 0; i--)
            {
                var v = fading[i];
                // Stopped the frame after it reaches silence
                if (v.FadeLeft <= 0f || !v.Source.isPlaying) { EndFade(i); continue; }
                v.FadeLeft -= Time.unscaledDeltaTime;
                v.Source.volume = v.Volume * Mathf.Clamp01(v.FadeLeft / FadeSeconds);
                if (v.Follow != null) v.At.position = v.Follow.position;
            }
        }

        // ------------------------------------------------------------------ what the Sound Library shows

        public static bool Ready => instance != null;
        // Where the player hears from; null while no scene has a listener
        public static Transform Ears => instance != null ? instance.FindListener() : null;
        // By sound, since play started; null when not playing
        public static IReadOnlyDictionary<SoundSO, SoundHistory> Histories => instance != null ? instance.histories : null;

        public static void GroupUse(SoundGroup id, out int playing, out int limit)
        {
            var group = instance != null ? instance.groups[(int)id] : null;
            playing = group != null ? group.Playing.Count : 0;
            limit = group != null ? group.Limit : 0;
        }

        // Every sound playing in the group; the ones fading out are left out
        public static void GetPlaying(SoundGroup id, List<PlayingSound> into)
        {
            into.Clear();
            if (instance == null) return;
            foreach (var v in instance.groups[(int)id].Playing)
                into.Add(new PlayingSound
                {
                    Sound = v.Sound,
                    Clip = v.Source.clip,
                    Distance = v.Source.spatialBlend > 0f ? instance.DistanceTo(v.At.position) : -1f
                });
        }

        // ------------------------------------------------------------------ setup

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Create()
        {
            var go = new GameObject("SoundPlayer");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SoundPlayer>();
        }

        private void Awake()
        {
            var sounds = GameSoundsSO.Active;
            int total = FadingSources;
            for (int i = 0; i < groups.Length; i++)
            {
                var id = (SoundGroup)i;
                var entry = sounds.groups.Find(g => g != null && g.group == id);
                var group = groups[i] = new Group { Stat = PoolStats.Add("Sounds", SoundGroups.Label(id)) };
                if (entry == null) continue;
                group.Output = entry.output;
                group.Limit = Mathf.Max(0, entry.mostAtOnce);
                for (int n = 0; n < group.Limit; n++) group.Stat.Made();
                total += group.Limit;
            }

            for (int i = 0; i < total; i++) free.Push(MakeVoice(i));

            // The Hub has no loading screen, so the shared sounds load here
            foreach (var sound in sounds.Shared())
                foreach (var clip in sound.clips)
                    if (clip != null && clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
        }

        private void Start()
        {
            SoundSettings.Connect();
            SoundMixer.Attach(GameSoundsSO.Active.mixer);
        }

        private Voice MakeVoice(int index)
        {
            var go = new GameObject("Source " + (index + 1));
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            return new Voice { Source = source, At = go.transform };
        }
    }
}
