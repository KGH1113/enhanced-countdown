using EnhancedCountdown.Domain.Countdown;

namespace EnhancedCountdown.Application.Ports;

internal interface ISlowCountdownRuntime
{
  // Whether this game build has every hook needed to judge the first hit of a dilated lead-in with chart timing.
  bool CanJudgeAtChartTiming { get; }

  // Earliest song position the game's initial scrub rewinds to; a lead-in reaching before it is cut short.
  double EarliestScrubPosition { get; }

  bool TryReadStartFloor(out StartFloorTiming timing, out string failureReason);

  // Multiplies the speed of every floor from the one the native lead-in starts on up to the start floor by factor
  // and rebuilds the floor and level-effect timeline. Floors up to the start floor move earlier on the song clock by
  // the time the dilation adds, so the first hit and every floor after it keep their chart song positions. Returns
  // the first dilated floor, the dilated end of the count and how far the lead-in moved earlier.
  int DilateLeadIn(StartFloorTiming chart, double factor, out double countdownEnd, out double leadInAdvance);

  // Returns dilated floors to their chart speed and song positions. Returns whether anything was restored.
  bool RestoreLeadIn();

  bool IsDilatedStartFloor(scrFloor floor);

  // Switches the dilated start floor between its chart speed and its dilated speed.
  void UseChartSpeedOnStartFloor(bool chartSpeed);

  // Stand-in for scrController.Checkpoint_Update that fades the song in like the game but holds player control until
  // controlStart.
  void HoldCheckpointUntil(scrController controller, double controlStart);

  // Stand-in for scrPlayer.CheckPostHoldFail on the dilated start floor: the player dies after overshooting the
  // first hit by as long as the chart allows, not by the same dilated angle.
  void CheckOvershootAtChartTiming(scrPlayer player, object targetTick, double factor);
}
