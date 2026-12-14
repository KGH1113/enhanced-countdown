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
  internal DilatedLeadIn LeadIn { get; set; }

  // Set while the initial scrub runs, so only its music seek is shifted.
  internal bool InitialScrubRunning { get; set; }

  // Cleared when a chart-timing stand-in fails on this build; the first hit is then judged as dilated.
  internal bool ChartTimingUsable { get; set; } = true;
}
