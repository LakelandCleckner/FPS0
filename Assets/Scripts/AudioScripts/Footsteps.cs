using UnityEngine;
using System.Collections;
using Combat.Audio;

public class Footsteps : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PlayerMovement playerMovement;

    [Header("Footstep Settings")]
    [SerializeField] private float minSpeedToStep = 0.2f;
    [SerializeField] private float baseStepDelay = 0.5f;

    private bool isStepping;

    void Update()
    {
        if (playerMovement == null) return;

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

        SoundPlayer.PlayOn(GameSoundsSO.Active.footstep, transform);

        // Faster movement = shorter delay
        float delay = baseStepDelay / Mathf.Max(speed, 1f);
        delay = Mathf.Clamp(delay, 0.25f, 0.7f);

        yield return new WaitForSeconds(delay);

        isStepping = false;
    }
}