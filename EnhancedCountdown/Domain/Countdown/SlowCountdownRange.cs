using System;

namespace EnhancedCountdown.Domain.Countdown;

internal readonly struct SlowCountdownRange : IEquatable<SlowCountdownRange>
{
  internal const int LowestBpm = 30;

  // Keeps one slowed tick at or above 100 ms, longer than every early judgement window.
  internal const int HighestBpm = 600;
  internal const int DefaultMinimumBpm = 60;
  internal const int DefaultMaximumBpm = 240;

  internal SlowCountdownRange(int minimumBpm, int maximumBpm)
  {
    MinimumBpm = Math.Clamp(minimumBpm, LowestBpm, HighestBpm);
    MaximumBpm = Math.Max(MinimumBpm, Math.Clamp(maximumBpm, LowestBpm, HighestBpm));
  }

  internal static SlowCountdownRange Default => new(DefaultMinimumBpm, DefaultMaximumBpm);

  internal int MinimumBpm { get; }
  internal int MaximumBpm { get; }

  internal SlowCountdownRange WithMinimum(int value)
  {
    int minimum = Math.Clamp(value, LowestBpm, HighestBpm);
    return new SlowCountdownRange(minimum, Math.Max(minimum, MaximumBpm));
  }

  internal SlowCountdownRange WithMaximum(int value)
  {
    int maximum = Math.Clamp(value, LowestBpm, HighestBpm);
    return new SlowCountdownRange(Math.Min(MinimumBpm, maximum), maximum);
  }

  public bool Equals(SlowCountdownRange other) => MinimumBpm == other.MinimumBpm && MaximumBpm == other.MaximumBpm;

  public override bool Equals(object obj) => obj is SlowCountdownRange other && Equals(other);

  public override int GetHashCode()
  {
    unchecked
    {
      return (MinimumBpm * 397) ^ MaximumBpm;
    }
  }

  public static bool operator ==(SlowCountdownRange left, SlowCountdownRange right) => left.Equals(right);

  public static bool operator !=(SlowCountdownRange left, SlowCountdownRange right) => !left.Equals(right);
}
