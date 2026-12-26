using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using TMPro;
using Combat.Core;
using Combat.Loading;

namespace Combat.Feedback
{
    // Pools floating damage numbers; size, lifetime and rise come from the hit relative to recent damage, the look from its damage type.
    public class DamageNumberPool : MonoBehaviour
    {
        public static DamageNumberPool Instance { get; private set; }

        [Header("Prefab & Pool")]
        [SerializeField] private DamageNumber numberPrefab;
        [Tooltip("Numbers made at scene start, so a big chain of kills doesn't create them mid-fight.")]
        [SerializeField] private int poolSize = 150;

        [Header("Relative Sizing")]
        [Tooltip("Log-distance from the reference that maps to the SMALLEST size.")]
        [SerializeField] private float minLogDistance = -0.69f; // ~0.5x typical
        [Tooltip("Log-distance from the reference that maps to the LARGEST size.")]
        [SerializeField] private float maxLogDistance = 0.69f;  // ~2x typical
        [SerializeField] private float minSize = 2.5f;
        [SerializeField] private float maxSize = 12f;

        [Header("Relative Lifetime")]
        [SerializeField] private float minLifetime = 0.6f;
        [SerializeField] private float maxLifetime = 2.5f;

        [Header("Motion")]
        [Tooltip("Rise speed for the smallest numbers; bigger ones rise slower.")]
        [SerializeField] private float baseRiseSpeed = 1.5f;
        [Tooltip("How much bigger numbers slow their rise (0 = none, 1 = strong).")]
        [Range(0f, 1f)] [SerializeField] private float riseSlowdown = 0.6f;
        [SerializeField] private float horizontalDrift = 0.3f;

        // Fonts now come from the damage type, not the pool. (Kept here only as a
        // fallback if a type has no font assigned.)
        [Header("Fallback Font")]
        [SerializeField] private TMP_FontAsset fallbackFont;

        private readonly Queue<DamageNumber> available = new Queue<DamageNumber>();
        private readonly List<DamageNumber> live = new List<DamageNumber>();
        private PoolStat stat;

        // Hits queued this frame by target and type; each shows as one number in LateUpdate
        private struct Pending { public Vector3 Pos; public float Amount; public DamageTypeSO Type; public bool Debuffed; }
        private readonly List<Pending> pending = new List<Pending>();
        private static readonly ProfilerMarker MergedMarker = new ProfilerMarker("Combat.DamageNumber.Merged");
        private static readonly ProfilerMarker CreateMarker = new ProfilerMarker("Combat.DamageNumber.Create");
        private static readonly ProfilerMarker MoveMarker = new ProfilerMarker("Combat.DamageNumber.Move");
        private readonly Dictionary<(object, DamageTypeSO), int> pendingIndex = new Dictionary<(object, DamageTypeSO), int>();

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            stat = PoolStats.Add("Damage numbers", "Floating", this);
            for (int i = 0; i < poolSize; i++)
                available.Enqueue(CreateOne());
        }

        private DamageNumber CreateOne()
        {
            using var _ = CreateMarker.Auto();
            var n = Instantiate(numberPrefab, transform);
            n.Prepare();
            n.gameObject.SetActive(false);
            stat.Made();
            return n;
        }

        // One loop for every number out; the last one fills the gap a finished one leaves
        private void Update()
        {
            if (live.Count == 0) return;
            using var _ = MoveMarker.Auto();
            float dt = Time.deltaTime;
            var facing = Facing();
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var n = live[i];
                if (n.Tick(dt, facing)) continue;
                int last = live.Count - 1;
                live[i] = live[last];
                live.RemoveAt(last);
                n.gameObject.SetActive(false);
                available.Enqueue(n);
                stat.In();
            }
        }

        // Numbers face the way the camera looks
        private static Quaternion Facing()
        {
            var cam = Camera.main;
            return cam != null ? Quaternion.LookRotation(cam.transform.forward) : Quaternion.identity;
        }

        // For the loading screen's warm-up
        public int FreeCount => available.Count;
        public void AddFree() => available.Enqueue(CreateOne());

        // Adds to this frame's number for the target and type, so many hits on one target in a frame show once
        public void SpawnMerged(object target, Vector3 worldPos, float amount, DamageTypeSO type, bool isDebuffed)
        {
            if (target == null) { Spawn(worldPos, amount, type, false, isDebuffed); return; }
            var key = (target, type);
            if (pendingIndex.TryGetValue(key, out int i))
            {
                var p = pending[i];
                p.Amount += amount;
                p.Pos = worldPos;
                p.Debuffed |= isDebuffed;
                pending[i] = p;
                return;
            }
            pendingIndex[key] = pending.Count;
            pending.Add(new Pending { Pos = worldPos, Amount = amount, Type = type, Debuffed = isDebuffed });
        }

        private void LateUpdate()
        {
            if (pending.Count == 0) return;
            using var _ = MergedMarker.Auto();
            for (int i = 0; i < pending.Count; i++)
            {
                var p = pending[i];
                Spawn(p.Pos, p.Amount, p.Type, false, p.Debuffed);
            }
            pending.Clear();
            pendingIndex.Clear();
        }

        // Spawn a number. The damage type supplies font/gradient/style for the
        // current crit/debuff combination.
        public void Spawn(Vector3 worldPos, float amount, DamageTypeSO type, bool isCrit, bool isDebuffed)
        {
            var shown = GameSettings.DamageNumbers.Value;
            if (shown == GameSettings.DamageNumberChoice.Off || shown == GameSettings.DamageNumberChoice.CriticalOnly && !isCrit)
            {
                // Hidden hits still count, so the ones that show keep their usual size
                if (DamageMagnitudeReference.Instance != null) DamageMagnitudeReference.Instance.Report(amount);
                return;
            }

            bool created = available.Count == 0;
            var n = created ? CreateOne() : available.Dequeue();
            stat.Out(created);

            // Relative magnitude: where does this hit sit vs recent typical damage?
            float logDist = DamageMagnitudeReference.Instance != null
                ? DamageMagnitudeReference.Instance.GetLogDistance(amount)
                : 0f;
            float magT = Mathf.InverseLerp(minLogDistance, maxLogDistance, logDist);

            float size = Mathf.Lerp(minSize, maxSize, magT) * GameSettings.DamageNumberSize.Value / 100f;
            float life = Mathf.Lerp(minLifetime, maxLifetime, magT) * GameSettings.DamageNumberTime.Value / 100f;
            float rise = baseRiseSpeed * (1f - riseSlowdown * magT);

            // feed the reference AFTER computing, so a hit sizes against the
            // range it arrived into, not one it just shifted
            if (DamageMagnitudeReference.Instance != null)
                DamageMagnitudeReference.Instance.Report(amount);

            // type-driven look (font / gradient / style) for this crit/debuff state
            VertexGradient gradient;
            TMP_FontAsset font;
            FontStyles style;
            if (type != null)
            {
                gradient = type.GetGradient(isCrit, isDebuffed);
                font = type.font != null ? type.font : fallbackFont;
                style = type.GetStyle(isCrit, isDebuffed);
            }
            else
            {
                gradient = new VertexGradient(Color.white);
                font = fallbackFont;
                style = FontStyles.Normal;
            }

            live.Add(n);
            n.Activate(
                worldPos: worldPos,
                facing: Facing(),
                content: DamageNumberFormatter.Format(amount),
                gradient: gradient,
                font: font,
                style: style,
                lifetime: life,
                riseSpeed: rise,
                horizontalDrift: horizontalDrift,
                fontSize: size);
        }
    }
}