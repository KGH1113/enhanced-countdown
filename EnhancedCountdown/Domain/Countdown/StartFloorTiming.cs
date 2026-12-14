namespace EnhancedCountdown.Domain.Countdown;

// The chart's own timing around a playtest start floor, read before Slow mode changes any floor. Song positions use
// the scale of scrConductor.songposition_minusi.
internal readonly struct StartFloorTiming
{
  internal StartFloorTiming(
    int startFloor,
    double nativeTickBpm,
    double leadInStart,
    double countdownEnd,
    double firstHit,
    bool isCheckpoint
  )
  {
    StartFloor = startFloor;
    TickBpm = nativeTickBpm;
    LeadInStart = leadInStart;
    CountdownEnd = countdownEnd;
    FirstHit = firstHit;
    IsCheckpoint = isCheckpoint;
  }

  internal int StartFloor { get; }

  // Real-time tempo of the native countdown ticks.
  internal double TickBpm { get; }

  // Where the native initial scrub rewinds the song to before counting in.
  internal double LeadInStart { get; }

  // Where the native countdown ends and the player takes control.
  internal double CountdownEnd { get; }

  // The first hit, on the tile after the start floor.
  internal double FirstHit { get; }

  // The start floor carries an authored Checkpoint event rather than being a practice start.
  internal bool IsCheckpoint { get; }

  // How long before the first hit the chart hands control to the player.
  internal double ControlWindow => FirstHit - CountdownEnd;
}
