using System;

namespace EnhancedCountdown.Domain.Countdown;

internal static class SlowCountdownTempo
{
  internal const int MaximumExponentMagnitude = 16;
  private const double Tolerance = 1e-9;

  // Returns e so that nativeBpm * 2^e is the count-in tempo. e is 0 when the native tempo is already in range.
  internal static int ChooseExponent(double nativeBpm, SlowCountdownRange range)
  {
    if (double.IsNaN(nativeBpm) || double.IsInfinity(nativeBpm) || nativeBpm <= 0.0)
    {
      return 0;
    }

    // Lowest exponent reaching the minimum and highest exponent staying under the maximum.
    int lowest = (int)Math.Ceiling(Log2(range.MinimumBpm / nativeBpm) - Tolerance);
    int highest = (int)Math.Floor(Log2(range.MaximumBpm / nativeBpm) + Tolerance);
    if (lowest <= highest)
    {
      return ClampExponent(Math.Clamp(0, lowest, highest));
    }

    // No power of two lands inside, so lowest overshoots the maximum and highest undershoots the minimum.
    double above = Log2(nativeBpm * Math.Pow(2.0, lowest) / range.MaximumBpm);
    double below = Log2(range.MinimumBpm / (nativeBpm * Math.Pow(2.0, highest)));
    int chosen;
    if (Math.Abs(above - below) <= Tolerance)
    {
      chosen = Math.Abs(lowest) <= Math.Abs(highest) ? lowest : highest;
    }
    else
    {
      chosen = above < below ? lowest : highest;
    }
    return ClampExponent(chosen);
  }

  internal static double FactorFor(int exponent) => Math.Pow(2.0, ClampExponent(exponent));

  private static int ClampExponent(int exponent) =>
    Math.Clamp(exponent, -MaximumExponentMagnitude, MaximumExponentMagnitude);

  private static double Log2(double value) => Math.Log(value, 2.0);
}
