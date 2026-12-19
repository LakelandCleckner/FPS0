using System;
using System.Collections.Generic;
using UnityEngine;
using Combat.Loading;
using Combat.Loot;

namespace Combat.Economy
{
    // Currency lying in the world. Pulls toward the player when close; walk over it to take it. Never despawns; pooled.
    public class CoinDrop : MonoBehaviour, IWarmupSource
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [Header("Look")]
        [Tooltip("Spins and bobs. Empty = nothing moves.")]
        [SerializeField] private Transform visual;
        [Tooltip("Tinted to the currency colour.")]
        [SerializeField] private Renderer[] tinted = new Renderer[0];
        [SerializeField] private Light glow;
        [SerializeField] private float spinSpeed = 180f;
        [SerializeField] private float bobHeight = 0.06f;
        [SerializeField] private float bobSpeed = 3f;

        [Header("Magnet")]
        [Tooltip("Pulls toward the player inside this distance (m).")]
        [Min(0f)] [SerializeField] private float magnetRange = 4f;
        [Tooltip("Pull speed at the edge of the range; it speeds up as it closes in (m/s).")]
        [Min(0f)] [SerializeField] private float magnetSpeed = 6f;
        [Tooltip("Height on the player it flies to (m).")]
        [SerializeField] private float targetHeight = 0.9f;

        [Header("Audio")]
        [SerializeField] private AudioClip pickupClip;

        // Fired on pickup: the receiving wallet, the currency and the amount.
        public static event Action<PlayerWallet, CurrencySO, int> Collected;

        private static readonly List<CoinDrop> live = new List<CoinDrop>();
        private static PlayerWallet player;

        // Pickups still in the world.
        public static IReadOnlyList<CoinDrop> Live => live;

        private CurrencySO currency;
        private int amount;
        private Collider trigger;
        private Vector3 visualBase;
        private float phase;
        private float pull;
        private bool taken;

        public CurrencySO Currency => currency;
        public int Amount => amount;
        // Can still take more of its currency (not flying in or taken)
        public bool CanMerge => !taken && pull <= 0f;

        public void Init(CurrencySO c, int value)
        {
            currency = c;
            amount = Mathf.Max(0, value);
            Tint(c != null ? c.color : Color.white);
        }

        // Another drop of the same currency folded into this one
        public void Add(int value) => amount += Mathf.Max(0, value);

        public void AddWarmup(WarmupPlan plan) => plan.AddClip(pickupClip);

        private void Awake()
        {
            if (visual != null) visualBase = visual.localPosition;
            trigger = GetComponent<Collider>();
        }

        // Pooled: every life starts untaken, unpulled, trigger on
        private void OnEnable()
        {
            live.Add(this);
            taken = false;
            pull = 0f;
            if (trigger != null) trigger.enabled = true;
            phase = UnityEngine.Random.value * Mathf.PI * 2f;
        }

        private void OnDisable() => live.Remove(this);

        private void Update()
        {
            if (visual != null)
            {
                visual.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
                visual.localPosition = visualBase + Vector3.up * (Mathf.Sin(Time.time * bobSpeed + phase) * bobHeight);
            }
            Magnet();
        }

        // Inside the range it flies at the player, faster the longer it has been pulled.
        private void Magnet()
        {
            if (taken || magnetRange <= 0f) return;
            if (player == null) player = FindFirstObjectByType<PlayerWallet>();
            if (player == null) return;

            Vector3 target = player.transform.root.position + Vector3.up * targetHeight;
            Vector3 to = target - transform.position;
            if (pull <= 0f && to.sqrMagnitude > magnetRange * magnetRange) return;
            pull += Time.deltaTime;
            float step = magnetSpeed * (1f + pull * 4f) * Time.deltaTime;
            transform.position = to.magnitude <= step ? target : transform.position + to.normalized * step;
        }

        private void Tint(Color c)
        {
            var block = new MaterialPropertyBlock();
            foreach (var r in tinted)
            {
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetColor(BaseColorId, c);
                block.SetColor(ColorId, c);
                r.SetPropertyBlock(block);
            }
            if (glow != null) glow.color = c;
        }

        // Stay as well as Enter, since the pickup moves into the player.
        private void OnTriggerEnter(Collider other) => TryCollect(other);
        private void OnTriggerStay(Collider other) => TryCollect(other);

        private void TryCollect(Collider other)
        {
            if (taken || !other.CompareTag("Player")) return;
            Collect(other);
        }

        // Puts the amount in the player's wallet; false without a wallet.
        public bool Collect(Component who)
        {
            if (taken || who == null) return false;
            var wallet = who.GetComponentInParent<PlayerWallet>();
            if (wallet == null) wallet = who.transform.root.GetComponentInChildren<PlayerWallet>();
            if (wallet == null) return false;

            taken = true;
            if (trigger != null) trigger.enabled = false;

            wallet.Add(currency, amount);
            var playerAudio = wallet.transform.root.GetComponentInChildren<PlayerAudio>();
            if (playerAudio != null && pickupClip != null) playerAudio.Play2D(pickupClip);

            Collected?.Invoke(wallet, currency, amount);
            PickupPool.Release(this);
            return true;
        }

        // Fresh state each play session, even with domain reload off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            live.Clear();
            player = null;
            Collected = null;
        }
    }
}
