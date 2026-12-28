using UnityEngine;

namespace Combat.UI
{
    // Holding left or right speeds a slider up: steps close enough together count as held.
    public sealed class HeldSteps
    {
        private const float HeldGap = 0.2f;
        private const int SlowSteps = 8;
        private const int FastStep = 5;

        private int held;
        private float steppedAt;

        // How many slider steps this press moves.
        public int Next()
        {
            held = Time.unscaledTime - steppedAt < HeldGap ? held + 1 : 0;
            steppedAt = Time.unscaledTime;
            return held > SlowSteps ? FastStep : 1;
        }
    }
}
