using System;

namespace EnhancedCountdown.Domain.Countdown;

// A lead-in whose floors, from the one the native scrub rewinds into up to the start floor, run at Factor times
// their chart speed. Everything in that stretch of the chart is dilated alike, so the planet orbits at the count-in
// tempo through the countdown and the start tile, and changes speed only when the first hit lands it on the next
// tile. The rest of the chart keeps its speed but starts ChartDelay later on the song clock.
internal sealed class DilatedLeadIn
{
  private DilatedLeadIn(
    int startFloor,
    int firstFloor,
    double factor,
    double chartDelay,
    double controlStart,
    bool judgesAtChartTiming
  )
  {
    StartFloor = startFloor;
    FirstFloor = firstFloor;
    Factor = factor;
    ChartDelay = chartDelay;
    ControlStart = controlStart;
    JudgesAtChartTiming = judgesAtChartTiming;
  }

  internal int StartFloor { get; }

  // First dilated floor; every floor from here to StartFloor is dilated.
  internal int FirstFloor { get; }

  // Multiplier applied to the dilated floors' speed; below 1 slows the count-in.
  internal double Factor { get; }

  // How much later the first hit (and every floor after it) sits on the song clock than in the chart. The song is
  // started this much earlier so it still lines up with the chart from the first hit on.
  internal double ChartDelay { get; }

  // Song position from which the player may hit.
  internal double ControlStart { get; }

  // The first hit is judged with the chart's own timing windows instead of the dilated tile's.
  internal bool JudgesAtChartTiming { get; }

  internal static DilatedLeadIn Create(
    StartFloorTiming chart,
    int firstFloor,
    double factor,
    double dilatedCountdownEnd,
    double dilatedFirstHit,
    bool judgesAtChartTiming
  )
  {
    if (double.IsNaN(factor) || double.IsInfinity(factor) || factor <= 0.0)
    {
      throw new ArgumentOutOfRangeException(nameof(factor));
    }

    // With chart timing the player also gets control the chart's own time before the first hit, never before the
    // count ends. Otherwise control starts when the dilated count ends, like the native countdown.
    double controlStart = judgesAtChartTiming
      ? Math.Max(dilatedCountdownEnd, dilatedFirstHit - chart.ControlWindow)
      : dilatedCountdownEnd;
    return new DilatedLeadIn(
      chart.StartFloor,
      firstFloor,
      factor,
      dilatedFirstHit - chart.FirstHit,
      controlStart,
      judgesAtChartTiming
    );
  }

  // An angle the planet reached on the dilated start tile, moved to where it would be at chart speed after the
  // same time relative to the reference angle.
  internal double ToChartAngle(double angle, double referenceAngle) =>
    referenceAngle + (angle - referenceAngle) / Factor;

  // The start tile's tempo at chart speed.
  internal double ToChartBpm(double dilatedBpm) => dilatedBpm / Factor;
}
