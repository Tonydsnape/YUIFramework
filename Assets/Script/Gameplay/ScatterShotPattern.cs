using System;
using UnityEngine;

namespace MathRun.Gameplay
{
    // The default pattern is a single straight shot, with no upgrade equipped.
    public struct ScatterShotPattern
    {
        private readonly float _stepDegrees;
        public int Rank { get; private set; }
        public int MaxRank { get; }
        public int ShotCount => 1 + 2 * Rank;

        public static bool IsValid(float stepDegrees, int rank) =>
            stepDegrees >= 1f && stepDegrees <= 90f && rank >= 0 && rank <= Math.Floor(90.0 / stepDegrees);

        public ScatterShotPattern(float stepDegrees, int rank)
        {
            if (!IsValid(stepDegrees, rank))
                throw new ArgumentException("Scatter requires a 1–90 degree step and a rank within the 90 degree half-fan.");
            _stepDegrees = stepDegrees;
            MaxRank = (int)Math.Floor(90.0 / stepDegrees);
            Rank = rank;
        }

        public bool TryUpgrade()
        {
            if (Rank >= MaxRank) return false;
            Rank++;
            return true;
        }

        public Vector2 Velocity(Vector2 mainVelocity, int shotIndex)
        {
            if ((uint)shotIndex >= (uint)ShotCount) throw new ArgumentOutOfRangeException(nameof(shotIndex));
            if (shotIndex == 0) return mainVelocity;
            // Emit the centre first, then pairs at +step, -step, +2*step, -2*step...
            var pair = (shotIndex + 1) / 2;
            var angle = pair * _stepDegrees * ((shotIndex & 1) == 1 ? Mathf.Deg2Rad : -Mathf.Deg2Rad);
            var sin = Mathf.Sin(angle);
            var cos = Mathf.Cos(angle);
            return new Vector2(mainVelocity.x * cos - mainVelocity.y * sin,
                mainVelocity.x * sin + mainVelocity.y * cos);
        }
    }
}
