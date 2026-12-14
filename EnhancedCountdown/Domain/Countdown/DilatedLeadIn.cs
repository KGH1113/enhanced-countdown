using System;

namespace EnhancedCountdown.Domain.Countdown;

// A lead-in whose floors, from the one the native scrub rewinds into up to the start floor, run at Factor times
// their chart speed. Everything in that stretch of the chart is dilated alike, so the planet orbits at the count-in
// tempo through the countdown and the start tile, and changes speed only when the first hit lands it on the next
// tile. The dilated stretch starts LeadInAdvance earlier on the song clock instead of pushing the rest of the chart
// later, so from the first hit on the song clock is the chart's own.
internal sealed class DilatedLeadIn
{
  private DilatedLeadIn(
    int startFloor,
    int firstFloor,
    double factor,
    double leadInAdvance,
    double leadInStart,
    double controlStart,
    bool judgesAtChartTiming
  )
  {
    StartFloor = startFloor;
    FirstFloor = firstFloor;
    Factor = factor;
    LeadInAdvance = leadInAdvance;
    LeadInStart = leadInStart;
    ControlStart = controlStart;
    JudgesAtChartTiming = judgesAtChartTiming;
  }

  internal int StartFloor { get; }

  // First dilated floor; every floor from here to StartFloor is dilated.
  internal int FirstFloor { get; }

  // Multiplier applied to the dilated floors' speed; below 1 slows the count-in.
  internal double Factor { get; }

  // How much earlier on the song clock the floors up to the start floor now sit; negative when the count is sped up.
  internal double LeadInAdvance { get; }

  // Song position the dilated lead-in rewinds to, before the game limits it to the start of the song.
  internal double LeadInStart { get; }

  // Song position from which the player may hit.
  internal double ControlStart { get; }

  // The first hit is judged with the chart's own timing windows instead of the dilated tile's.
  internal bool JudgesAtChartTiming { get; }

  internal static DilatedLeadIn Create(
    StartFloorTiming chart,
    int firstFloor,
    double factor,
    double dilatedCountdownEnd,
    double leadInAdvance,
    bool judgesAtChartTiming
  )
  {
    if (double.IsNaN(factor) || double.IsInfinity(factor) || factor <= 0.0)
    {
      throw new ArgumentOutOfRangeException(nameof(factor));
    }

    double leadInStart = dilatedCountdownEnd - (chart.CountdownEnd - chart.LeadInStart) / factor;
    // The first hit keeps its chart position, so with chart timing control starts where the chart starts it, never
    // before the dilated count ends. Otherwise control starts when the dilated count ends, like the native countdown.
    double controlStart = judgesAtChartTiming ? Math.Max(dilatedCountdownEnd, chart.CountdownEnd) : dilatedCountdownEnd;
    return new DilatedLeadIn(
      chart.StartFloor,
      firstFloor,
      factor,
      leadInAdvance,
      leadInStart,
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
