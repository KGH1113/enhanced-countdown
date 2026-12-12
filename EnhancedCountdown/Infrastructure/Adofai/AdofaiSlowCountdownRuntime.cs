using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using EnhancedCountdown.Application.Ports;
using EnhancedCountdown.Domain.Countdown;
using EnhancedCountdown.Infrastructure.Compatibility;
using UnityEngine;
using UnityEngine.Video;

namespace EnhancedCountdown.Infrastructure.Adofai;

internal sealed class AdofaiSlowCountdownRuntime : ISlowCountdownRuntime
{
  // Lead for rescheduling the song when a slowed lead-in is cancelled.
  private const double RealignStartLeadSeconds = 0.05;

  // Level-effect tweens slowed with the lead-in and their own time scale before slowing. Only these follow the song
  // clock; other tweens (the planet orbit pop-up, the orbit ring, UI fades) are real-time in the game and stay so.
  private readonly Dictionary<Tween, float> slowedTweens = new();
  private bool slowMotionActive;
  private double slowMotionFactor = 1.0;
  private VideoPlayer slowedVideo;

  public double VisualTime => ADOBase.conductor != null ? ADOBase.conductor.dspTime : AudioSettings.dspTime;
  public double AudioTime => AudioSettings.dspTime;

  public string GetCompatibilityFailureReason()
  {
    if (AdofaiRuntimeApi.ConductorUpdateMethod == null)
    {
      return "scrConductor.Update was not found";
    }
    if (AdofaiRuntimeApi.CheckpointUpdateMethod == null)
    {
      return "scrController.Checkpoint_Update was not found";
    }
    return null;
  }

  public bool IsActiveConductor(scrConductor conductor)
  {
    return conductor != null && ReferenceEquals(conductor, ADOBase.conductor);
  }

  public bool TryReadNativeCountdown(out NativeCountdownSnapshot snapshot, out string failureReason)
  {
    snapshot = default;
    scrConductor conductor = ADOBase.conductor;
    scrLevelMaker levelMaker = ADOBase.lm;
    if (conductor?.song == null || levelMaker?.listFloors == null)
    {
      failureReason = "the conductor or level is unavailable";
      return false;
    }
    if (GCS.d_oldConductor || GCS.d_webglConductor)
    {
      failureReason = "the legacy conductor is active";
      return false;
    }
    if (conductor.fastTakeoff)
    {
      failureReason = "the level has no countdown (fast takeoff)";
      return false;
    }
    int checkpoint = GCS.checkpointNum;
    if (checkpoint <= 0 || checkpoint >= levelMaker.listFloors.Count - 1)
    {
      failureReason = "there is no tile after the start tile";
      return false;
    }
    double pitch = conductor.song.pitch;
    int ticks = conductor.countdownTicks;
    if (pitch <= 0.0 || ticks < 1)
    {
      failureReason = "the song pitch or countdown length is not positive";
      return false;
    }

    // GetCountdownTime is linear in its index; index `ticks` is the hit the countdown leads into. Values are
    // relative to the current dspTimeSong, which cancels out of the interval and the song position.
    double interval = conductor.GetCountdownTime(1) - conductor.GetCountdownTime(0);
    double targetSongPosition =
      (conductor.GetCountdownTime(ticks) - conductor.dspTimeSong) * pitch - conductor.addoffset;
    if (!IsFinite(interval) || interval <= 0.0 || !IsFinite(targetSongPosition))
    {
      failureReason = "the native countdown tempo is invalid";
      return false;
    }

    snapshot = new NativeCountdownSnapshot(
      interval,
      targetSongPosition,
      ticks,
      pitch,
      scrConductor.calibration_i,
      conductor.addoffset,
      ClipOffset(conductor)
    );
    failureReason = null;
    return true;
  }

  public void Apply(SlowLeadInPlan plan)
  {
    scrConductor conductor = RequireConductor();
    conductor.dspTimeSong = plan.DspTimeSong;
    conductor.songposition_minusi = plan.SongPositionAt(conductor.dspTime);
    conductor.deltaSongPos = 0.0;
    RefreshPlanetAngles();

    // Rebuilds hit, hold and countdown sounds against the new clock. The countdown hats come from the patched
    // GetCountdownTime and therefore follow the slowed ticks.
    conductor.PlayHitTimes();
    ScheduleSongSources(conductor, plan.AudioStart);
    conductor.song.volume = 0f;
    BeginSlowMotion(plan.Factor);
  }

  public void SlowStartedEffect(ffxPlusBase effect)
  {
    if (slowMotionActive && effect != null)
    {
      SlowTweens(AdofaiRuntimeApi.GetEffectTweens(effect));
    }
  }

  public void OverrideSongPosition(double songPosition, double deltaSongPosition)
  {
    scrConductor conductor = ADOBase.conductor;
    if (conductor == null)
    {
      return;
    }
    conductor.songposition_minusi = songPosition;
    conductor.deltaSongPos = deltaSongPosition;
  }

  public void UpdateSlowMotion(double factor)
  {
    // Video backgrounds start on their own once the song position reaches them; keep them at the slowed speed.
    VideoPlayer video = scrVfxPlus.instance != null ? scrVfxPlus.instance.videoBG : null;
    AudioSource song = ADOBase.conductor?.song;
    if (video == null || song == null || !video.isPlaying)
    {
      return;
    }
    slowedVideo = video;
    video.playbackSpeed = (float)(song.pitch * factor);
  }

  public void EndSlowMotion()
  {
    foreach (KeyValuePair<Tween, float> slowed in slowedTweens)
    {
      if (slowed.Key != null && slowed.Key.active)
      {
        slowed.Key.timeScale = slowed.Value;
      }
    }
    slowedTweens.Clear();
    slowMotionActive = false;
    slowMotionFactor = 1.0;
    if (slowedVideo != null)
    {
      AudioSource song = ADOBase.conductor?.song;
      slowedVideo.playbackSpeed = song != null ? song.pitch : 1f;
    }
    slowedVideo = null;
  }

  public void UpdateCheckpointHold(scrController controller, bool allowPlayerControl, double volumeFraction)
  {
    // Mirrors scrController.Checkpoint_Update with the song volume and the start of play owned by the lead-in.
    if (ADOBase.isLevelEditor && ADOBase.editor != null && ADOBase.editor.inStrictlyEditingMode)
    {
      return;
    }

    SetSongVolumeFraction(volumeFraction);
    if (allowPlayerControl)
    {
      scrFloor checkpoint = ADOBase.lm.listFloors[GCS.checkpointNum];
      if (ADOBase.conductor.songposition_minusi >= checkpoint.entryTimeAfterExtraBeats)
      {
        controller.ChangeState(States.PlayerControl);
        // Checkpoint_Exit restores the full volume; the fade continues until the first hit.
        SetSongVolumeFraction(volumeFraction);
      }
    }

    scrCamera camera = controller.camy;
    scrPlanet planet = controller.chosenPlanet;
    if (camera != null && camera.followMode && planet != null)
    {
      camera.topos = planet.transform.position;
    }
  }

  public bool IsHoldingCheckpoint(scrController controller)
  {
    return controller != null && controller.state == States.Checkpoint;
  }

  public void SetSongVolumeFraction(double fraction)
  {
    AudioSource song = ADOBase.conductor?.song;
    scrController controller = ADOBase.controller;
    if (song == null || controller == null)
    {
      return;
    }
    song.volume = controller.startVolume * Mathf.Clamp01((float)fraction);
  }

  public void RealignToNativeTimeline(double songPosition)
  {
    scrConductor conductor = RequireConductor();
    conductor.dspTimeSong = SlowLeadInPlan.AlignDspTimeSong(
      conductor.dspTime,
      songPosition,
      conductor.song.pitch,
      scrConductor.calibration_i,
      conductor.addoffset
    );
    conductor.songposition_minusi = songPosition;
    conductor.deltaSongPos = 0.0;
    ScheduleSongSources(
      conductor,
      SongClipStart.Calculate(
        AudioSettings.dspTime + RealignStartLeadSeconds,
        conductor.dspTimeSong,
        conductor.song.pitch,
        ClipOffset(conductor)
      )
    );
    conductor.PlayHitTimes();
  }

  private void BeginSlowMotion(double factor)
  {
    slowMotionActive = true;
    slowMotionFactor = factor;
    // Effects the native scrub started are seeked to the slowed start and keep playing from there.
    SlowTweens(scrVfxPlus.instance != null ? scrVfxPlus.instance.pausedTweens : null);
  }

  private void SlowTweens(IEnumerable tweens)
  {
    if (tweens == null)
    {
      return;
    }
    foreach (object item in tweens)
    {
      if (item is Tween tween && tween.active && !slowedTweens.ContainsKey(tween))
      {
        slowedTweens.Add(tween, tween.timeScale);
        tween.timeScale = (float)(tween.timeScale * slowMotionFactor);
      }
    }
  }

  private static void RefreshPlanetAngles()
  {
    if (ADOBase.playerManager == null)
    {
      return;
    }
    foreach (scrPlayer player in ADOBase.playerManager)
    {
      player?.planetarySystem?.chosenPlanet?.Update_RefreshAngles();
    }
  }

  private static void ScheduleSongSources(scrConductor conductor, SongClipStart start)
  {
    ScheduleSource(conductor.song, start);
    ScheduleSource(conductor.song2, start);
    ScheduleSource(conductor.song3, start);
  }

  private static void ScheduleSource(AudioSource source, SongClipStart start)
  {
    if (source == null || source.clip == null)
    {
      return;
    }
    source.PlayScheduled(start.DspTime);
    source.time = Mathf.Clamp((float)start.ClipTime, 0f, source.clip.length);
  }

  private static double ClipOffset(scrConductor conductor)
  {
    // Mirrors scrConductor.ScrubMusicToTime, which maps song positions to clip time this way.
    return conductor.separateCountdownTime ? conductor.crotchetAtStart * conductor.countdownTicks : 0.0;
  }

  private static scrConductor RequireConductor()
  {
    scrConductor conductor = ADOBase.conductor;
    if (conductor?.song == null || conductor.song.pitch == 0f)
    {
      throw new InvalidOperationException("The conductor or song is unavailable.");
    }
    return conductor;
  }

  private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
