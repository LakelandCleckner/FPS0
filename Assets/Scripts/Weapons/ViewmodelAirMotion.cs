using UnityEngine;

namespace Combat.Weapons
{
    // How the arms and gun move together through a jump: a dip and lift on takeoff, a slow float, a dip on landing.
    // Gives an offset for ViewmodelRig to add on top of whatever plays, so a reload or shot carries on.
    // Position is metres in camera space. Turn is degrees: x raises the muzzle, y turns it right, z rolls the gun left.
    public sealed class ViewmodelAirMotion
    {
        private enum Phase { Ground, Rise, Air, Land }

        private readonly struct Key
        {
            public readonly float Time;
            public readonly Vector3 Value;
            public Key(float time, float x, float y, float z) { Time = time; Value = new Vector3(x, y, z); }
        }

        private const float RiseTime = 0.36f;
        private const float LandTime = 0.42f;
        private const float FloatCycle = 2f;
        private const float MinAirTime = 0.15f;      // steps and slopes leave the ground for less
        private const float JumpVelocity = 1f;
        private const float FullLandingAirTime = 1f; // a jump on flat ground
        private const float JoinTime = 0.12f;

        private static readonly Vector3 AirMove = new Vector3(-0.004f, 0.022f, -0.010f);
        private static readonly Vector3 AirTurn = new Vector3(5f, -1.5f, 3f);

        private static readonly Key[] RiseMove =
        {
            new Key(0f, 0f, 0f, 0f), new Key(0.07f, 0f, -0.016f, 0.002f),
            new Key(0.22f, -0.004f, 0.028f, -0.010f), new Key(RiseTime, -0.004f, 0.022f, -0.010f)
        };
        private static readonly Key[] RiseTurn =
        {
            new Key(0f, 0f, 0f, 0f), new Key(0.08f, -2.4f, 0.5f, -0.8f),
            new Key(0.24f, 6f, -1.5f, 3.5f), new Key(RiseTime, 5f, -1.5f, 3f)
        };
        private static readonly Key[] LandMove =
        {
            new Key(0f, -0.004f, 0.022f, -0.010f), new Key(0.09f, 0.002f, -0.034f, 0.008f),
            new Key(0.22f, 0f, 0.007f, 0.001f), new Key(LandTime, 0f, 0f, 0f)
        };
        private static readonly Key[] LandTurn =
        {
            new Key(0f, 5f, -1.5f, 3f), new Key(0.10f, -4.6f, 1.4f, -3f),
            new Key(0.24f, 1.3f, -0.4f, 0.7f), new Key(LandTime, 0f, 0f, 0f)
        };

        private Phase phase;
        private float time;
        private float airTime;
        private float strength = 1f;
        // What the last phase left over, faded out so a switch never jumps
        private Vector3 restMove, restTurn;

        public Vector3 Move { get; private set; }
        public Vector3 Turn { get; private set; }
        public bool Airborne => phase == Phase.Rise || phase == Phase.Air;

        public void Step(float dt, bool grounded, float verticalVelocity)
        {
            time += dt;
            if (grounded)
            {
                if (Airborne) Enter(Phase.Land, Mathf.Clamp(airTime / FullLandingAirTime, 0.4f, 1.3f));
                else if (phase == Phase.Land && time >= LandTime) Enter(Phase.Ground, 1f);
                airTime = 0f;
            }
            else
            {
                airTime += dt;
                if (!Airborne)
                {
                    if (verticalVelocity > JumpVelocity) Enter(Phase.Rise, 1f);
                    else if (airTime > MinAirTime) Enter(Phase.Air, 1f);   // walked off an edge
                }
                else if (phase == Phase.Rise && time >= RiseTime) Enter(Phase.Air, 1f);
            }

            Sample(out Vector3 move, out Vector3 turn);
            float left = 1f - Mathf.SmoothStep(0f, 1f, time / JoinTime);
            Move = move + restMove * left;
            Turn = turn + restTurn * left;
        }

        public void Reset()
        {
            phase = Phase.Ground;
            time = airTime = 0f;
            restMove = restTurn = Move = Turn = Vector3.zero;
        }

        private void Enter(Phase next, float scale)
        {
            phase = next;
            time = 0f;
            strength = scale;
            Sample(out Vector3 move, out Vector3 turn);
            restMove = Move - move;
            restTurn = Turn - turn;
        }

        private void Sample(out Vector3 move, out Vector3 turn)
        {
            switch (phase)
            {
                case Phase.Rise:
                    move = At(RiseMove, time);
                    turn = At(RiseTurn, time);
                    break;
                case Phase.Air:
                    float s = Mathf.Sin(time / FloatCycle * 2f * Mathf.PI);
                    move = AirMove + new Vector3(-0.0015f, 0.003f, 0f) * s;
                    turn = AirTurn + new Vector3(0.5f, -0.3f, -0.5f) * s;
                    break;
                case Phase.Land:
                    move = At(LandMove, time) * strength;
                    turn = At(LandTurn, time) * strength;
                    break;
                default:
                    move = turn = Vector3.zero;
                    break;
            }
        }

        // Smooth through the middle keys, still at the ends
        private static Vector3 At(Key[] keys, float t)
        {
            int last = keys.Length - 1;
            if (t <= keys[0].Time) return keys[0].Value;
            if (t >= keys[last].Time) return keys[last].Value;
            int i = 0;
            while (t >= keys[i + 1].Time) i++;
            float h = keys[i + 1].Time - keys[i].Time;
            float u = (t - keys[i].Time) / h, u2 = u * u, u3 = u2 * u;
            return keys[i].Value * (2f * u3 - 3f * u2 + 1f) + Slope(keys, i) * (h * (u3 - 2f * u2 + u))
                 + keys[i + 1].Value * (3f * u2 - 2f * u3) + Slope(keys, i + 1) * (h * (u3 - u2));
        }

        private static Vector3 Slope(Key[] keys, int i)
        {
            if (i == 0 || i == keys.Length - 1) return Vector3.zero;
            return (keys[i + 1].Value - keys[i - 1].Value) / (keys[i + 1].Time - keys[i - 1].Time);
        }
    }
}
