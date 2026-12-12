namespace EnhancedCountdown.Domain.Countdown;

internal readonly struct SongClipStart
{
  internal SongClipStart(double dspTime, double clipTime)
  {
    DspTime = dspTime;
    ClipTime = clipTime;
  }

  internal double DspTime { get; }
  internal double ClipTime { get; }

  // Clip time follows scrConductor.ScrubMusicToTime: (dsp - dspTimeSong) * pitch - clip offset.
  // A start that would fall before the clip begins is delayed until the clip reaches zero.
  internal static SongClipStart Calculate(double earliestDspTime, double dspTimeSong, double pitch, double clipOffset)
  {
    double clipTime = (earliestDspTime - dspTimeSong) * pitch - clipOffset;
    return clipTime >= 0.0
      ? new SongClipStart(earliestDspTime, clipTime)
      : new SongClipStart(earliestDspTime - clipTime / pitch, 0.0);
  }
}
