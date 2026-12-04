using UnityEngine;
using Combat.Sources;
using Combat.Weapons;

namespace Combat.Events
{
    // Retired: WeaponFireController publishes ShotFired and DryFire itself, so forwarding here doubled them.
    // Kept so existing prefabs keep a valid component; safe to remove from them.
    [RequireComponent(typeof(WeaponFireController))]
    public class WeaponEventBridge : MonoBehaviour
    {
        [SerializeField] private WeaponFireController controller;
        [SerializeField] private WeaponDamageSource damageSource;
    }
}