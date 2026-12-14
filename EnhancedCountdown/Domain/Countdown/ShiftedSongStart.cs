namespace EnhancedCountdown.Domain.Countdown;

// How the initial music scrub is moved so the song trails the song clock by a chart delay. The game's scrub sets
// the clip and the clock together; the scrub is pointed at the earlier song position and the clock is moved forward
// again afterwards. A clip cannot start before its first sample, so any part of the shift that would need one is
// covered by scheduling the clip later instead.
internal readonly struct ShiftedSongStart
{
  private ShiftedSongStart(double scrubPosition, double clockCorrection, double startDelay)
  {
    ScrubPosition = scrubPosition;
    ClockCorrection = clockCorrection;
    StartDelay = startDelay;
  }

  // Song position to hand to the game's music scrub.
  internal double ScrubPosition { get; }

  // Song positions the clock must be moved forward by after the scrub to return to the requested position.
  internal double ClockCorrection { get; }

  // Song-position seconds by which the clip's scheduled start must be pushed back.
  internal double StartDelay { get; }

  internal bool ChangesScrub => ClockCorrection != 0.0 || StartDelay > 0.0;

  // clipTimeAtSongZero is the clip time the game seeks to for song position zero.
  internal static ShiftedSongStart Calculate(double requestedPosition, double chartDelay, double clipTimeAtSongZero)
  {
    double shiftedPosition = requestedPosition - chartDelay;
    double clipTime = shiftedPosition + clipTimeAtSongZero;
    double startDelay = clipTime < 0.0 ? -clipTime : 0.0;
    double scrubPosition = shiftedPosition + startDelay;
    return new ShiftedSongStart(scrubPosition, requestedPosition - scrubPosition, startDelay);
  }
}
