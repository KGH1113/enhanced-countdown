using EnhancedCountdown.Domain.Countdown;

namespace EnhancedCountdown.Application.Ports;

internal interface ISlowCountdownRuntime
{
  // Whether this game build has every hook needed to judge the first hit of a dilated lead-in with chart timing.
  bool CanJudgeAtChartTiming { get; }

  // Clip time the game's music scrub seeks to for song position zero.
  double ClipTimeAtSongZero { get; }

  bool TryReadStartFloor(out StartFloorTiming timing, out string failureReason);

  // Multiplies the speed of every floor from the one the native lead-in starts on up to the start floor by factor,
  // then rebuilds the floor and level-effect timeline. Returns the first dilated floor and the dilated end of the
  // count and first hit.
  int DilateLeadIn(StartFloorTiming chart, double factor, out double countdownEnd, out double firstHit);

  // Keeps the video background in step with the song, which trails the song clock by chartDelay.
  void ShiftVideo(double chartDelay);

  // Returns dilated floors to their chart speed and undoes the video shift. Returns whether anything was restored.
  bool RestoreLeadIn();

  bool IsDilatedStartFloor(scrFloor floor);

  // Switches the dilated start floor between its chart speed and its dilated speed.
  void UseChartSpeedOnStartFloor(bool chartSpeed);

  // Moves the song clock and hit times back to the requested scrub position after a shifted scrub, and delays the
  // clip start when the shift reached before the clip's first sample.
  void CompleteShiftedScrub(ShiftedSongStart start);

  // Stand-in for scrController.Checkpoint_Update that fades the song in like the game but holds player control until
  // controlStart.
  void HoldCheckpointUntil(scrController controller, double controlStart);

  // Stand-in for scrPlayer.CheckPostHoldFail on the dilated start floor: the player dies after overshooting the
  // first hit by as long as the chart allows, not by the same dilated angle.
  void CheckOvershootAtChartTiming(scrPlayer player, object targetTick, double factor);
}
