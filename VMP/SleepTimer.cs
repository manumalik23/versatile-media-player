using System;

namespace VMP
{
    public enum SleepTimerMode
    {
        Off,
        Duration,     // pause after a set time
        EndOfVideo    // stop when the current video ends instead of playing the next one
    }

    /// <summary>
    /// The sleep timer's clock and rules, with no UI: the player asks it what to do on
    /// each tick. For a set time, the volume fades out over the last
    /// <see cref="FadeDuration"/> so playback does not stop abruptly.
    /// </summary>
    public sealed class SleepTimer
    {
        public static readonly TimeSpan FadeDuration = TimeSpan.FromSeconds(20);

        public SleepTimerMode Mode { get; private set; } = SleepTimerMode.Off;
        public DateTime DeadlineUtc { get; private set; }
        public TimeSpan Length { get; private set; }

        public bool IsActive => Mode != SleepTimerMode.Off;

        public void StartDuration(TimeSpan length, DateTime nowUtc)
        {
            if (length <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(length));

            Mode = SleepTimerMode.Duration;
            Length = length;
            DeadlineUtc = nowUtc + length;
        }

        public void StartEndOfVideo()
        {
            Mode = SleepTimerMode.EndOfVideo;
            Length = TimeSpan.Zero;
        }

        public void Cancel()
        {
            Mode = SleepTimerMode.Off;
            Length = TimeSpan.Zero;
        }

        /// <summary>Time left for a set-time timer; zero otherwise.</summary>
        public TimeSpan Remaining(DateTime nowUtc) =>
            Mode == SleepTimerMode.Duration && DeadlineUtc > nowUtc ? DeadlineUtc - nowUtc : TimeSpan.Zero;

        /// <summary>True once a set-time timer has run out.</summary>
        public bool HasExpired(DateTime nowUtc) =>
            Mode == SleepTimerMode.Duration && nowUtc >= DeadlineUtc;

        /// <summary>
        /// Volume multiplier for a set-time timer: 1 until the fade starts, then down to 0
        /// at the deadline. Always 1 for the other modes.
        /// </summary>
        public double VolumeFactor(DateTime nowUtc)
        {
            if (Mode != SleepTimerMode.Duration)
                return 1;

            TimeSpan remaining = Remaining(nowUtc);
            return remaining >= FadeDuration
                ? 1
                : Math.Clamp(remaining.TotalMilliseconds / FadeDuration.TotalMilliseconds, 0, 1);
        }
    }
}
