using System.Collections.Generic;
using CrashKonijn.Agent.Core;
using CrashKonijn.Goap.Core;
using CrashKonijn.Goap.Runtime;
using UnityEngine;

// Plans each enemy on a timer set by its distance to the player.
// No action, a new action or a plan request skips the timer.
public class GoapControllerMono : MonoBehaviour, IGoapController
{
    [Header("Plans per second, by distance to the player")]
    [Tooltip("Within Near Distance.")]
    [Min(1f)] public float nearRate = 10f;
    [Tooltip("Between Near and Far Distance.")]
    [Min(1f)] public float midRate = 5f;
    [Tooltip("Beyond Far Distance.")]
    [Min(1f)] public float farRate = 2f;
    [Min(0f)] public float nearDistance = 30f;
    [Min(0f)] public float farDistance = 80f;
    [Tooltip("Ignores the rates and plans every enemy every frame, for comparing cost.")]
    public bool planEveryFrame;

    private class Slot
    {
        public IAction Action;
        public bool Requested;
        // Asked while its action couldn't be interrupted; plans once it can
        public bool Waiting;
        public float Last;
        public float Spread;
    }

    private const float ReadoutInterval = 0.5f;

    public static GoapControllerMono Active { get; private set; }

    public int NearCount { get; private set; }
    public int MidCount { get; private set; }
    public int FarCount { get; private set; }
    public float PlansPerSecond { get; private set; }
    public float PlansPerFrame { get; private set; }

    private Goap goap;
    private readonly Dictionary<IMonoGoapActionProvider, Slot> slots = new Dictionary<IMonoGoapActionProvider, Slot>();
    // Reused every frame; the runner skips the empty entries
    private IMonoGoapActionProvider[] queue = new IMonoGoapActionProvider[64];
    private int plans;
    private int frames;
    private float readoutStart;

    private void OnEnable() => Active = this;

    private void OnDisable()
    {
        if (Active == this) Active = null;
    }

    private void OnDestroy()
    {
        if (this.goap != null) this.goap.Events.OnAgentResolve -= this.HandleResolve;
    }

    public void Initialize(IGoap goap)
    {
        this.goap = goap as Goap;
        if (this.goap != null) this.goap.Events.OnAgentResolve += this.HandleResolve;
    }

    private void HandleResolve(IMonoGoapActionProvider provider) => this.SlotOf(provider).Requested = true;

    public void OnUpdate()
    {
        if (this.goap == null) return;
        using var marker = Combat.AI.AIProfiling.Goap.Auto();

        float now = Time.time;
        var player = Combat.AI.AITargets.Player;
        bool hasPlayer = player != null;
        Vector3 from = hasPlayer ? player.position : Vector3.zero;
        this.NearCount = this.MidCount = this.FarCount = 0;

        foreach (var kvp in this.goap.AgentTypeRunners)
        {
            var agents = kvp.Key.Agents.All();
            if (this.queue.Length < agents.Count) this.queue = new IMonoGoapActionProvider[Mathf.NextPowerOfTwo(agents.Count)];

            int n = 0;
            foreach (var provider in agents)
            {
                if (provider.IsNull() || provider.Receiver == null) continue;
                float sqr = hasPlayer ? (provider.Position - from).sqrMagnitude : float.MaxValue;
                if (this.ShouldPlan(provider, this.RateFor(sqr), now)) this.queue[n++] = provider;
            }

            if (n == 0) continue;
            kvp.Value.Run(this.queue);
            System.Array.Clear(this.queue, 0, n);
        }

        this.UpdateReadout();
    }

    public void OnLateUpdate()
    {
        if (this.goap == null) return;
        using var marker = Combat.AI.AIProfiling.Goap.Auto();

        foreach (var runner in this.goap.AgentTypeRunners.Values)
        {
            runner.Complete();
        }
    }

    private float RateFor(float sqrDistance)
    {
        if (sqrDistance <= this.nearDistance * this.nearDistance) { this.NearCount++; return this.nearRate; }
        if (sqrDistance <= this.farDistance * this.farDistance) { this.MidCount++; return this.midRate; }
        this.FarCount++;
        return this.farRate;
    }

    private bool ShouldPlan(IMonoGoapActionProvider provider, float rate, float now)
    {
        var slot = this.SlotOf(provider);
        var state = provider.Receiver.ActionState;
        var action = state.Action;
        bool blocked = state.RunState != null && provider.Receiver is IAgent agent && !state.RunState.MayResolve(agent);

        bool run;
        if (this.planEveryFrame || action == null || action != slot.Action) run = true;
        // Can't re-plan yet, but a request still refreshes its targets
        else if (blocked) run = slot.Requested;
        else run = slot.Requested || slot.Waiting || now - slot.Last >= slot.Spread / Mathf.Max(1f, rate);
        if (!run) return false;

        slot.Action = action;
        slot.Waiting = blocked;
        slot.Requested = false;
        if (blocked) return true;

        slot.Last = now;
        this.plans++;
        using (Combat.AI.AIProfiling.Plan.Auto()) { }
        return true;
    }

    // Each enemy's interval is slightly longer or shorter, so a group that planned together drifts apart
    private Slot SlotOf(IMonoGoapActionProvider provider)
    {
        if (this.slots.TryGetValue(provider, out var slot)) return slot;
        slot = new Slot { Spread = 0.85f + 0.3f * Mathf.Repeat(this.slots.Count * 0.618034f, 1f) };
        this.slots[provider] = slot;
        return slot;
    }

    private void UpdateReadout()
    {
        this.frames++;
        float elapsed = Time.unscaledTime - this.readoutStart;
        if (elapsed < ReadoutInterval) return;
        this.PlansPerSecond = this.plans / elapsed;
        this.PlansPerFrame = this.plans / (float)this.frames;
        this.plans = 0;
        this.frames = 0;
        this.readoutStart = Time.unscaledTime;
    }
}
