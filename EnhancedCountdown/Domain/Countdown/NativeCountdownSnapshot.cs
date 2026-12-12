namespace EnhancedCountdown.Domain.Countdown;

// The native middle-start countdown as the game computes it, expressed independently of the song clock anchor.
internal readonly struct NativeCountdownSnapshot
{
  internal NativeCountdownSnapshot(
    double tickIntervalSeconds,
    double targetSongPosition,
    int countdownTicks,
    double pitch,
    double calibration,
    double addOffset,
    double clipOffset
  )
  {
    TickIntervalSeconds = tickIntervalSeconds;
    TargetSongPosition = targetSongPosition;
    CountdownTicks = countdownTicks;
    Pitch = pitch;
    Calibration = calibration;
    AddOffset = addOffset;
    ClipOffset = clipOffset;
  }

  // Real seconds between native countdown ticks.
  internal double TickIntervalSeconds { get; }

  // Song position of the hit the countdown leads into (the tile after the checkpoint).
  internal double TargetSongPosition { get; }
  internal int CountdownTicks { get; }
  internal double Pitch { get; }
  internal double Calibration { get; }
  internal double AddOffset { get; }

  // Clip time that song position minus add offset maps to (separate countdown time).
  internal double ClipOffset { get; }

  internal double TickBpm => 60.0 / TickIntervalSeconds;
  internal double TickSongInterval => TickIntervalSeconds * Pitch;
}
