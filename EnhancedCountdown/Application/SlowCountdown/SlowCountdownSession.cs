using EnhancedCountdown.Domain.Countdown;

namespace EnhancedCountdown.Application.SlowCountdown;

internal sealed class SlowCountdownSession
{
  internal SlowCountdownSession(scrController controller, SlowCountdownRange range)
  {
    Controller = controller;
    Range = range;
    Phase = SlowCountdownPhase.Armed;
  }

  internal scrController Controller { get; }
  internal SlowCountdownRange Range { get; }
  internal SlowCountdownPhase Phase { get; set; }
  internal NativeCountdownSnapshot Native { get; set; }
  internal SlowLeadInShape Shape { get; set; }
  internal SlowLeadInPlan Plan { get; set; }
  internal double? PendingVfxScrubTime { get; set; }
  internal double LastSongPosition { get; set; }
  internal bool SlowMotionActive { get; set; }
}
