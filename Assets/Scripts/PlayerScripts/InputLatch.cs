using UnityEngine;

public enum InputMode { Hold, Toggle, Hybrid }

// Turns a raw button into "is this action on" under Hold / Toggle / Hybrid.
public sealed class InputLatch
{
    private bool latched;
    private bool held;
    private bool heldLast;
    private float pressTime;
    private bool blockUntilRelease;

    public bool Active { get; private set; }
    public bool PressedThisFrame { get; private set; }

    public void Update(bool heldNow, InputMode mode, float hybridThreshold)
    {
        held = heldNow;
        PressedThisFrame = held && !heldLast;
        bool released = !held && heldLast;
        heldLast = held;

        if (released) blockUntilRelease = false;

        switch (mode)
        {
            case InputMode.Hold:
                latched = held && !blockUntilRelease;
                break;

            case InputMode.Toggle:
                if (PressedThisFrame) latched = !latched;
                break;

            case InputMode.Hybrid:
                if (PressedThisFrame)
                {
                    if (latched) { latched = false; blockUntilRelease = true; }
                    else { latched = true; pressTime = Time.unscaledTime; }
                }
                else if (released && latched && Time.unscaledTime - pressTime > hybridThreshold)
                {
                    latched = false;
                }
                break;
        }

        Active = latched;
    }

    // Something took the action away (reload, sprint, swap). A still-held button
    // resumes it afterwards; a latched toggle does not.
    public void Clear()
    {
        if (!held) latched = false;
        Active = latched;
    }

    // Something forced the action off even while held (e.g. sprint stands you up).
    // Held buttons must be released and pressed again.
    public void ForceOff()
    {
        latched = false;
        blockUntilRelease = held;
        Active = false;
    }
}
