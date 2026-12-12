using EnhancedCountdown.Domain.Countdown;

namespace EnhancedCountdown.Application.Ports;

internal interface ISlowCountdownRuntime
{
  // The conductor clock that songposition_minusi is computed from.
  double VisualTime { get; }

  // The audio DSP clock used for scheduled sounds.
  double AudioTime { get; }

  string GetCompatibilityFailureReason();
  bool IsActiveConductor(scrConductor conductor);
  bool TryReadNativeCountdown(out NativeCountdownSnapshot snapshot, out string failureReason);

  // Moves the run onto the slowed timeline: song clock, countdown and hit sounds, delayed song start, and the
  // level-effect tweens already started by the scrub.
  void Apply(SlowLeadInPlan plan);
  void OverrideSongPosition(double songPosition, double deltaSongPosition);

  // Slows the tweens of a level effect that started while the lead-in is slowed.
  void SlowStartedEffect(ffxPlusBase effect);
  void UpdateSlowMotion(double factor);
  void EndSlowMotion();

  // Stand-in for scrController.Checkpoint_Update while the lead-in owns the song volume and the start of play.
  void UpdateCheckpointHold(scrController controller, bool allowPlayerControl, double volumeFraction);
  bool IsHoldingCheckpoint(scrController controller);
  void SetSongVolumeFraction(double fraction);

  // Puts the run back on the native real-speed timeline at the given song position.
  void RealignToNativeTimeline(double songPosition);
}
