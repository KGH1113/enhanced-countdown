using System;

namespace EnhancedCountdown.Domain.Countdown;

// Song-position layout of a slowed lead-in. The native countdown ticks one tick interval apart and its last tick
// ("Go") is one interval before the target hit. The slowed lead-in keeps one planet step per tick but plays the
// count at Factor times the native speed, then runs the remaining RealTimeSongLength at the chart's real speed so
// the target hit, its judgement window, and everything after it are untouched. RealTimeSongLength is a whole
// number of native ticks that lasts exactly one slowed tick (or one native tick when the count is sped up), so the
// target hit also lands on the slowed tick grid.
internal sealed class SlowLeadInShape
{
  private SlowLeadInShape(
    int exponent,
    double factor,
    double tickSongInterval,
    int countdownTicks,
    double targetSongPosition,
    double realTimeSongLength
  )
  {
    Exponent = exponent;
    Factor = factor;
    TickSongInterval = tickSongInterval;
    CountdownTicks = countdownTicks;
    TargetSongPosition = targetSongPosition;
    RealTimeSongLength = realTimeSongLength;
  }

  internal int Exponent { get; }
  internal double Factor { get; }
  internal double TickSongInterval { get; }
  internal int CountdownTicks { get; }
  internal double TargetSongPosition { get; }
  internal double RealTimeSongLength { get; }

  // The last slowed tick; from here on the run moves at the chart's real speed.
  internal double SwitchSongPosition => TargetSongPosition - RealTimeSongLength;

  // One tick of "get ready" before the first slowed tick, like the native lead-in.
  internal double StartSongPosition => SwitchSongPosition - CountdownTicks * TickSongInterval;

  internal static SlowLeadInShape Create(
    double targetSongPosition,
    double tickSongInterval,
    int countdownTicks,
    int exponent
  )
  {
    if (!IsFinite(targetSongPosition))
    {
      throw new ArgumentOutOfRangeException(nameof(targetSongPosition));
    }
    if (!IsFinite(tickSongInterval) || tickSongInterval <= 0.0)
    {
      throw new ArgumentOutOfRangeException(nameof(tickSongInterval));
    }
    if (countdownTicks < 1)
    {
      throw new ArgumentOutOfRangeException(nameof(countdownTicks));
    }

    double factor = SlowCountdownTempo.FactorFor(exponent);
    double realTimeSongLength = tickSongInterval * Math.Max(1.0, 1.0 / factor);
    return new SlowLeadInShape(
      exponent,
      factor,
      tickSongInterval,
      countdownTicks,
      targetSongPosition,
      realTimeSongLength
    );
  }

  private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
