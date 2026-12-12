using System;

namespace EnhancedCountdown.Domain.Countdown;

// Anchors a SlowLeadInShape to the DSP clock. Times named "visual" are the clock the conductor uses for
// songposition_minusi; audio events are scheduled one input calibration earlier, matching the native countdown.
internal sealed class SlowLeadInPlan
{
  internal const double MinimumFadeSeconds = 0.05;

  private SlowLeadInPlan(
    SlowLeadInShape shape,
    double pitch,
    double calibration,
    double startTime,
    double switchTime,
    double targetTime,
    double dspTimeSong,
    SongClipStart audioStart,
    double fadeEndAudioTime
  )
  {
    Shape = shape;
    Pitch = pitch;
    Calibration = calibration;
    StartTime = startTime;
    SwitchTime = switchTime;
    TargetTime = targetTime;
    DspTimeSong = dspTimeSong;
    AudioStart = audioStart;
    FadeEndAudioTime = fadeEndAudioTime;
  }

  internal SlowLeadInShape Shape { get; }
  internal double Factor => Shape.Factor;
  internal double Pitch { get; }
  internal double Calibration { get; }

  // Visual time at which the slowed lead-in is at its start position.
  internal double StartTime { get; }

  // Visual time of the last slowed tick; the native song clock is exact from here on.
  internal double SwitchTime { get; }

  // Visual time of the target hit.
  internal double TargetTime { get; }

  // scrConductor.dspTimeSong for the real chart timeline that the run joins at SwitchTime.
  internal double DspTimeSong { get; }

  // The song stays silent during the slowed count and starts, sample-scheduled, at the switch.
  internal SongClipStart AudioStart { get; }
  internal double FadeEndAudioTime { get; }

  internal double SlowedSongRate => Shape.Factor * Pitch;

  internal static SlowLeadInPlan Create(
    SlowLeadInShape shape,
    double pitch,
    double calibration,
    double addOffset,
    double clipOffset,
    double startTime
  )
  {
    if (shape == null)
    {
      throw new ArgumentNullException(nameof(shape));
    }
    if (double.IsNaN(pitch) || double.IsInfinity(pitch) || pitch <= 0.0)
    {
      throw new ArgumentOutOfRangeException(nameof(pitch));
    }

    double slowedSongRate = shape.Factor * pitch;
    double switchTime = startTime + (shape.SwitchSongPosition - shape.StartSongPosition) / slowedSongRate;
    double targetTime = switchTime + shape.RealTimeSongLength / pitch;
    double dspTimeSong = AlignDspTimeSong(switchTime, shape.SwitchSongPosition, pitch, calibration, addOffset);
    SongClipStart audioStart = SongClipStart.Calculate(switchTime - calibration, dspTimeSong, pitch, clipOffset);
    double fadeEndAudioTime = Math.Max(targetTime - calibration, audioStart.DspTime + MinimumFadeSeconds);
    return new SlowLeadInPlan(
      shape,
      pitch,
      calibration,
      startTime,
      switchTime,
      targetTime,
      dspTimeSong,
      audioStart,
      fadeEndAudioTime
    );
  }

  // Inverse of the conductor formula songposition_minusi = (dspTime - dspTimeSong - calibration) * pitch - addoffset.
  internal static double AlignDspTimeSong(
    double visualTime,
    double songPosition,
    double pitch,
    double calibration,
    double addOffset
  )
  {
    return visualTime - calibration - (songPosition + addOffset) / pitch;
  }

  internal bool IsSlowed(double visualTime) => visualTime < SwitchTime;

  internal double SongPositionAt(double visualTime)
  {
    double switchPosition = Shape.SwitchSongPosition;
    return IsSlowed(visualTime)
      ? switchPosition - (SwitchTime - visualTime) * SlowedSongRate
      : switchPosition + (visualTime - SwitchTime) * Pitch;
  }

  // Replacement for scrConductor.GetCountdownTime(index): the audio time of slowed tick index, where index
  // CountdownTicks - 1 is the last tick ("Go") at the switch.
  internal double CountdownTickAudioTime(int index)
  {
    int ticksBeforeSwitch = Shape.CountdownTicks - 1 - index;
    return SwitchTime - ticksBeforeSwitch * Shape.TickSongInterval / SlowedSongRate - Calibration;
  }

  internal double VolumeFractionAt(double audioTime)
  {
    double start = AudioStart.DspTime;
    if (audioTime <= start)
    {
      return 0.0;
    }
    double end = FadeEndAudioTime;
    return audioTime >= end ? 1.0 : (audioTime - start) / (end - start);
  }
}
