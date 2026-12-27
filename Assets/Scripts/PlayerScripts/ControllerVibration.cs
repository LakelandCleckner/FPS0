using UnityEngine;
using UnityEngine.InputSystem;
using Combat.Core;
using Combat.Weapons;

// Shakes the controller when the player shoots and when something hits them. PlayerInputRouter puts it on the player.
public class ControllerVibration : MonoBehaviour
{
    private const float ShotSeconds = 0.09f;
    private const float HurtSeconds = 0.25f;
    // Damage that shakes at full strength
    private const float FullHurtDamage = 40f;
    private const float LightestHurt = 0.35f;
    // Fast weapons shake less per shot, so holding the trigger isn't one long full shake
    private const float FastRoundsPerMinute = 900f, SlowRoundsPerMinute = 90f;
    private const float FastShot = 0.3f;
    // Smaller changes aren't sent
    private const float Step = 0.02f;

    private struct Shake
    {
        public float Strength, Left, Length;
        public float Now => Left > 0f ? Strength * Left / Length : 0f;

        public void Start(float strength, float length)
        {
            if (strength < Now) return;
            Strength = strength;
            Left = Length = length;
        }
    }

    private WeaponLoadout loadout;
    private WeaponFireController weapon;
    private PlayerHurtbox hurtbox;
    private Shake shot, hurt;
    private Gamepad shaking;
    private float sentLow, sentHigh;

    private void Start()
    {
        loadout = GetComponentInChildren<WeaponLoadout>(true);
        hurtbox = GetComponentInChildren<PlayerHurtbox>(true);
        if (loadout != null) { loadout.OnWeaponEquipped += Hold; Hold(loadout.Active); }
        if (hurtbox != null) hurtbox.Damaged += Hurt;
    }

    private void OnDestroy()
    {
        Stop();
        Hold(null);
        if (loadout != null) loadout.OnWeaponEquipped -= Hold;
        if (hurtbox != null) hurtbox.Damaged -= Hurt;
    }

    private void OnDisable() => Stop();

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) Stop();
    }

    private void Hold(WeaponFireController next)
    {
        if (weapon != null) weapon.OnFired -= Shot;
        weapon = next;
        if (weapon != null) weapon.OnFired += Shot;
    }

    private void Shot()
    {
        var source = weapon.DamageSource;
        float speed = source != null ? source.ResolvedRPM : FastRoundsPerMinute;
        shot.Start(Mathf.Lerp(1f, FastShot, Mathf.InverseLerp(SlowRoundsPerMinute, FastRoundsPerMinute, speed)), ShotSeconds);
    }

    private void Hurt(Transform attacker, Vector3 from, float damage)
        => hurt.Start(Mathf.Lerp(LightestHurt, 1f, damage / FullHurtDamage), HurtSeconds);

    private void Update()
    {
        var pad = ActiveDevice.UsingController ? ActiveDevice.Pad : null;
        float strength = GameSettings.Vibration.Value / 100f;
        // A menu stops time
        if (pad == null || strength <= 0f || Time.timeScale == 0f) { Stop(); return; }

        // The low motor is the heavy one: hits use it most, shots the light one
        Send(pad, Mathf.Clamp01(hurt.Now + shot.Now * 0.4f) * strength, Mathf.Clamp01(shot.Now + hurt.Now * 0.4f) * strength);
        shot.Left -= Time.unscaledDeltaTime;
        hurt.Left -= Time.unscaledDeltaTime;
    }

    private void Send(Gamepad pad, float low, float high)
    {
        if (shaking != null && shaking != pad) Stop();
        bool ending = low <= 0f && high <= 0f && (sentLow > 0f || sentHigh > 0f);
        if (!ending && Mathf.Abs(low - sentLow) < Step && Mathf.Abs(high - sentHigh) < Step) return;
        pad.SetMotorSpeeds(low, high);
        shaking = pad;
        sentLow = low;
        sentHigh = high;
    }

    private void Stop()
    {
        shot.Left = hurt.Left = 0f;
        if (shaking != null && shaking.added && (sentLow > 0f || sentHigh > 0f)) shaking.SetMotorSpeeds(0f, 0f);
        shaking = null;
        sentLow = sentHigh = 0f;
    }
}
