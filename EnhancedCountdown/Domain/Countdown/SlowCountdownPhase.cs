namespace EnhancedCountdown.Domain.Countdown;

internal enum SlowCountdownPhase
{
  // Slow mode will dilate the lead-in once the game has laid out the run's floor timeline.
  Armed,

  // The lead-in floors run at the count-in tempo until the run ends.
  Dilated,
}
