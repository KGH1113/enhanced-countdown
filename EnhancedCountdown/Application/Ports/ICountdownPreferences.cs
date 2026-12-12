using EnhancedCountdown.Domain.Countdown;

namespace EnhancedCountdown.Application.Ports;

internal interface ICountdownPreferences
{
  CountdownMode Mode { get; }
  SlowCountdownRange SlowCountdownRange { get; }
}
