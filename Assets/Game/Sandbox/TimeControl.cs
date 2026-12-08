namespace Mothership.Game.Sandbox
{
    /// <summary>
    /// Pause and game speed for the presentation. The sim always steps at its fixed rate; a faster speed runs more
    /// steps per real second and pausing runs none, so the sim itself never knows about either. Orders given while
    /// paused wait in the fleet's queue and apply on the first step after resuming.
    /// </summary>
    public sealed class TimeControl
    {
        /// <summary>At most this many steps per frame at 1x (scaled by the speed, never below one); a slower frame
        /// drops the rest of its time rather than falling ever further behind.</summary>
        public const int MaxStepsPerFramePerSpeed = 5;

        /// <summary>A wide range for testing (watch a hit frame by frame, skip a long pod flight); the finished game
        /// will offer fewer.</summary>
        private static readonly float[] Speeds = { 0.05f, 0.1f, 0.25f, 0.5f, 1f, 2f, 4f, 8f, 16f, 32f };
        private const int NormalSpeedIndex = 4;

        private readonly float _stepSeconds;
        private int _speedIndex = NormalSpeedIndex;
        private float _accumulator;

        public TimeControl(float stepSeconds)
        {
            _stepSeconds = stepSeconds;
        }

        public bool Paused { get; private set; }

        /// <summary>0.05x to 32x: slow motion below 1x, for watching short events; fast forward above it. With a
        /// busy sim the frame cap can hold a high speed back.</summary>
        public float Speed => Speeds[_speedIndex];

        /// <summary>How far the picture is between the last two steps, 0..1, for interpolation.</summary>
        public float Alpha => _accumulator / _stepSeconds;

        public void TogglePause() => Paused = !Paused;

        /// <summary>Pauses or resumes.</summary>
        public void SetPaused(bool paused) => Paused = paused;

        /// <summary>Sets the nearest available speed (0.05x to 32x).</summary>
        public void SetSpeed(float speed)
        {
            var best = 0;
            for (var i = 1; i < Speeds.Length; i++)
            {
                if (System.Math.Abs(Speeds[i] - speed) < System.Math.Abs(Speeds[best] - speed))
                {
                    best = i;
                }
            }

            _speedIndex = best;
        }

        public void Faster() => _speedIndex = System.Math.Min(_speedIndex + 1, Speeds.Length - 1);

        public void Slower() => _speedIndex = System.Math.Max(_speedIndex - 1, 0);

        /// <summary>The number of sim steps to run for a frame that took this long in real time.</summary>
        public int StepsFor(float frameSeconds)
        {
            if (Paused)
            {
                return 0;
            }

            _accumulator += frameSeconds * Speed;
            var cap = System.Math.Max(1, (int)System.Math.Ceiling(MaxStepsPerFramePerSpeed * Speed));
            var steps = 0;
            while (_accumulator >= _stepSeconds && steps < cap)
            {
                _accumulator -= _stepSeconds;
                steps++;
            }

            if (steps == cap && _accumulator >= _stepSeconds)
            {
                _accumulator = 0f; // too far behind: drop time rather than spiral
            }

            return steps;
        }
    }
}
