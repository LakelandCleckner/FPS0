using UnityEngine;
using System.Collections;
using Combat.Loading;

public class Footsteps : MonoBehaviour, IWarmupSource
{
    [Header("References")]
    [SerializeField] private PlayerMovement playerMovement;
    [SerializeField] private PlayerAudio playerAudio;

    [Header("Footstep Settings")]
    [SerializeField] private AudioClip[] footstepClips;
    [SerializeField] private float minSpeedToStep = 0.2f;
    [SerializeField] private float baseStepDelay = 0.5f;

    private bool isStepping;

    public void AddWarmup(WarmupPlan plan)
    {
        foreach (var clip in footstepClips) plan.AddClip(clip);
    }

    void Update()
    {
        if (playerMovement == null || playerAudio == null) return;

        float speed = playerMovement.CurrentSpeed;

        if (speed > minSpeedToStep && playerMovement.IsGrounded)
        {
            if (!isStepping)
            {
                StartCoroutine(Footstep(speed));
            }
        }
    }

    IEnumerator Footstep(float speed)
    {
        isStepping = true;

        // Pick random clip
        AudioClip clip = footstepClips[Random.Range(0, footstepClips.Length)];

        // Slight pitch variation
        float pitch = Random.Range(0.95f, 1.05f);

        // Play clip from PlayerAudio 3D
        playerAudio.Play3D(clip, 1f, pitch);

        // Faster movement = shorter delay
        float delay = baseStepDelay / Mathf.Max(speed, 1f);
        delay = Mathf.Clamp(delay, 0.25f, 0.7f);

        yield return new WaitForSeconds(delay);

        isStepping = false;
    }
}