using System;
using System.Collections.Generic;
using System.Linq;
using EnhancedCountdown.Application.Ports;
using EnhancedCountdown.Domain.Countdown;
using EnhancedCountdown.Infrastructure.Compatibility;
using UnityEngine;

namespace EnhancedCountdown.Infrastructure.Adofai;

internal sealed class AdofaiSlowCountdownRuntime : ISlowCountdownRuntime
{
  // scrController.Scrub rewinds this many beats before the end of the count unless a pause sets its own count.
  private const int NativeLeadInBeats = 4;

  // Lead the game's ScrubMusicToTime schedules the song with.
  private const double NativeScrubLeadSeconds = 0.10000000149011612;

  // Effect types whose SetStartTime only derives times from the floor, so calling it again after the floor timeline
  // changes is safe. Other overrides (official-level effects) also change state and keep their first start time.
  private static readonly HashSet<string> RetimableEffectDeclarers = new()
  {
    nameof(ffxPlusBase),
    nameof(ffxFloorAppearPlus),
    nameof(ffxFloorDisappearPlus),
    "ffxAddComponent",
  };

  private readonly Dictionary<Type, bool> retimableEffectTypes = new();
  private readonly List<DilatedFloor> dilatedFloors = new();
  private int firstDilatedIndex = -1;
  private scrFloor dilatedStartFloor;
  private float startFloorChartSpeed;
  private float startFloorDilatedSpeed;
  private scrVfxPlus shiftedVfx;
  private float chartVideoOffset;
  private float shiftedVideoOffset;

  public bool CanJudgeAtChartTiming => SlowCountdownHooks.ChartTimingAvailable;

  public double ClipTimeAtSongZero
  {
    get
    {
      // Mirrors scrConductor.ScrubMusicToTime: clip time = song position + addoffset - separate countdown time.
      scrConductor conductor = RequireConductor();
      double countdownClipTime = conductor.separateCountdownTime
        ? conductor.crotchetAtStart * conductor.countdownTicks
        : 0.0;
      return conductor.addoffset - countdownClipTime;
    }
  }

  public bool TryReadStartFloor(out StartFloorTiming timing, out string failureReason)
  {
    timing = default;
    scrConductor conductor = ADOBase.conductor;
    List<scrFloor> floors = ADOBase.lm?.listFloors;
    if (conductor?.song == null || floors == null)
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
    int startFloor = GCS.checkpointNum;
    if (startFloor <= 0 || startFloor >= floors.Count - 1)
    {
      failureReason = "there is no tile after the start tile";
      return false;
    }
    scrFloor start = floors[startFloor];
    if (start.holdLength > -1)
    {
      failureReason = "the start tile is a hold";
      return false;
    }
    if (start.midSpin || start.freeroam)
    {
      failureReason = "the start tile is a midspin or free-roam tile";
      return false;
    }
    if (conductor.song.pitch <= 0f || start.speed <= 0f)
    {
      failureReason = "the song pitch or start tile speed is not positive";
      return false;
    }

    // GetCountdownTime is the game's own tick schedule; its spacing is one tick in real seconds.
    double tickSeconds = conductor.GetCountdownTime(1) - conductor.GetCountdownTime(0);
    if (!IsFinite(tickSeconds) || tickSeconds <= 0.0)
    {
      failureReason = "the native countdown tempo is invalid";
      return false;
    }

    // Same lead-in as scrController.Scrub: a pause long enough for its own count uses that count instead.
    int leadInBeats =
      start.countdownTicks > 1 && start.extraBeats >= start.countdownTicks ? start.countdownTicks : NativeLeadInBeats;
    double countdownEnd = start.entryTimeAfterExtraBeats;
    timing = new StartFloorTiming(
      startFloor,
      60.0 / tickSeconds,
      countdownEnd - leadInBeats * conductor.crotchetAtStart / start.speed,
      countdownEnd,
      floors[startFloor + 1].entryTime,
      start.GetComponent<ffxCheckpoint>() != null
    );
    failureReason = null;
    return true;
  }

  public int DilateLeadIn(StartFloorTiming chart, double factor, out double countdownEnd, out double firstHit)
  {
    RestoreLeadIn();
    scrLevelMaker levelMaker = ADOBase.lm;
    List<scrFloor> floors = levelMaker.listFloors;

    // Dilating every floor from the one holding the lead-in start keeps the whole lead-in on dilated floors, so the
    // dilated lead-in is the native one played at factor times the speed. Floor 0 also carries the level countdown.
    int first = chart.StartFloor;
    while (first > 1 && floors[first].entryTime > chart.LeadInStart)
    {
      first--;
    }

    firstDilatedIndex = first;
    for (int index = first; index <= chart.StartFloor; index++)
    {
      scrFloor floor = floors[index];
      float chartSpeed = floor.speed;
      // Power-of-two factors keep the float exact, so restoring finds the speed it set.
      float dilatedSpeed = (float)(chartSpeed * factor);
      dilatedFloors.Add(new DilatedFloor(floor, chartSpeed, dilatedSpeed));
      floor.speed = dilatedSpeed;
    }
    dilatedStartFloor = floors[chart.StartFloor];
    startFloorChartSpeed = dilatedFloors[dilatedFloors.Count - 1].ChartSpeed;
    startFloorDilatedSpeed = dilatedFloors[dilatedFloors.Count - 1].DilatedSpeed;

    RebuildTimeline(levelMaker, first);
    SortPendingEffects();
    countdownEnd = dilatedStartFloor.entryTimeAfterExtraBeats;
    firstHit = floors[chart.StartFloor + 1].entryTime;
    return first;
  }

  public void ShiftVideo(double chartDelay)
  {
    // scrVfxPlus starts the video at song position (countdown offset - vidOffset) and seeks it to
    // (position - countdown offset + vidOffset); lowering vidOffset by the shift keeps it on the trailing song.
    scrVfxPlus vfx = scrVfxPlus.instance;
    if (vfx == null || chartDelay == 0.0)
    {
      return;
    }
    shiftedVfx = vfx;
    chartVideoOffset = vfx.vidOffset;
    shiftedVideoOffset = (float)(vfx.vidOffset - chartDelay);
    vfx.vidOffset = shiftedVideoOffset;
  }

  public bool RestoreLeadIn()
  {
    bool restored = false;
    if (shiftedVfx != null && shiftedVfx.vidOffset == shiftedVideoOffset)
    {
      shiftedVfx.vidOffset = chartVideoOffset;
      restored = true;
    }
    shiftedVfx = null;

    bool floorsRestored = false;
    foreach (DilatedFloor dilated in dilatedFloors)
    {
      // A floor the game rebuilt or recalculated since keeps the game's value.
      if (dilated.Floor != null && dilated.Floor.speed == dilated.DilatedSpeed)
      {
        dilated.Floor.speed = dilated.ChartSpeed;
        floorsRestored = true;
      }
    }
    int first = firstDilatedIndex;
    dilatedFloors.Clear();
    firstDilatedIndex = -1;
    dilatedStartFloor = null;

    scrLevelMaker levelMaker = ADOBase.lm;
    scrConductor conductor = ADOBase.conductor;
    if (
      floorsRestored
      && levelMaker != null
      && levelMaker.listFloors != null
      && conductor != null
      && conductor.song != null
    )
    {
      RebuildTimeline(levelMaker, first);
      // A run that has not started yet (a failed start) must also see its pending effects in chart order.
      if (!conductor.hasSongStarted)
      {
        SortPendingEffects();
      }
    }
    return restored || floorsRestored;
  }

  public bool IsDilatedStartFloor(scrFloor floor)
  {
    return floor != null && dilatedStartFloor != null && ReferenceEquals(floor, dilatedStartFloor);
  }

  public void UseChartSpeedOnStartFloor(bool chartSpeed)
  {
    if (dilatedStartFloor != null)
    {
      dilatedStartFloor.speed = chartSpeed ? startFloorChartSpeed : startFloorDilatedSpeed;
    }
  }

  public void CompleteShiftedScrub(ShiftedSongStart start)
  {
    scrConductor conductor = RequireConductor();
    double pitch = conductor.song.pitch;

    // ScrubMusicToTime set the clock and every player's last hit for the earlier position it was given.
    conductor.dspTimeSong -= start.ClockCorrection / pitch;
    if (ADOBase.playerManager != null)
    {
      foreach (scrPlayer player in ADOBase.playerManager)
      {
        if (player != null)
        {
          player.lastHit += start.ClockCorrection;
        }
      }
    }
    if (start.StartDelay > 0.0)
    {
      conductor.song.SetScheduledStartTime(conductor.dspTime + NativeScrubLeadSeconds + start.StartDelay / pitch);
    }
  }

  public void HoldCheckpointUntil(scrController controller, double controlStart)
  {
    // Mirrors scrController.Checkpoint_Update except for when player control starts.
    if (ADOBase.isLevelEditor && ADOBase.editor != null && ADOBase.editor.inStrictlyEditingMode)
    {
      return;
    }

    scrConductor conductor = RequireConductor();
    double position = conductor.songposition_minusi;
    double countStart = SlowCountdownHooks.GetCheckpointStartTime(controller);
    double countEnd = ADOBase.lm.listFloors[GCS.checkpointNum].entryTimeAfterExtraBeats;
    float volumeFraction = countEnd > countStart ? (float)((position - countStart) / (countEnd - countStart)) : 1f;
    conductor.song.volume = Mathf.Lerp(0f, controller.startVolume, volumeFraction);
    if (position >= controlStart)
    {
      controller.ChangeState(States.PlayerControl);
    }

    scrCamera camera = controller.camy;
    scrPlanet planet = controller.chosenPlanet;
    if (camera != null && camera.followMode && planet != null)
    {
      Vector3 target = planet.transform.position;
      target.z = camera.transform.position.z;
      camera.topos = target;
    }
  }

  public void CheckOvershootAtChartTiming(scrPlayer player, object targetTick, double factor)
  {
    SlowCountdownHooks.AdjustAngleToTick(player, targetTick);
    PlanetarySystem system = player.planetarySystem;
    scrPlanet planet = system?.chosenPlanet;
    scrConductor conductor = RequireConductor();
    scrController controller = ADOBase.controller;
    List<scrFloor> floors = ADOBase.lm?.listFloors;
    if (planet?.currfloor == null || controller == null || floors == null)
    {
      return;
    }

    // Same limits as scrPlayer.CheckPostHoldFail, taken at the start tile's chart tempo and compared with how far
    // the planet would be past the hit at chart speed.
    double countedMargin =
      scrMisc
        .GetAdjustedAngleBoundaryInDeg(
          GCS.difficulty,
          conductor.bpm * (double)startFloorChartSpeed,
          conductor.song.pitch
        )
        .Counted * (Math.PI / 180.0);
    double limit =
      controller.noFail || planet.currfloor.isSafe ? countedMargin * 1.01 : Math.Max(Math.PI, countedMargin * 2.0);
    double overshoot = (planet.angle - planet.targetExitAngle) / factor;
    if (!system.isCW)
    {
      overshoot = -overshoot;
    }
    if (controller.gameworld && floors.Count > planet.currfloor.seqID + 1 && overshoot > limit)
    {
      player.Die();
    }
  }

  private void RebuildTimeline(scrLevelMaker levelMaker, int firstChangedFloor)
  {
    levelMaker.CalculateFloorEntryTimes();
    float bpm = RequireConductor().bpm;
    List<scrFloor> floors = levelMaker.listFloors;
    // Effects on earlier floors keep their times; the floor timeline only changed from the first dilated floor on.
    for (int index = Math.Max(0, firstChangedFloor); index < floors.Count; index++)
    {
      scrFloor floor = floors[index];
      if (floor == null)
      {
        continue;
      }
      foreach (ffxPlusBase effect in floor.GetComponents<ffxPlusBase>())
      {
        if (effect != null && IsRetimable(effect))
        {
          effect.SetStartTime(bpm, effect.degreeOffset);
        }
      }
    }
  }

  // scrVfxPlus starts pending effects in list order and stops at the first one not yet due, so the list must follow
  // the new start times. Same ordering as scnGame.PrepVfx; called before the run starts consuming the list.
  private static void SortPendingEffects()
  {
    scrVfxPlus vfx = scrVfxPlus.instance;
    if (vfx == null || vfx.effects == null)
    {
      return;
    }
    vfx.effects = vfx
      .effects.OrderBy(effect => effect != null ? effect.startTime - effect.startEffectOffset : double.MaxValue)
      .ThenBy(effect => effect != null && effect.floor != null ? effect.floor.seqID : int.MaxValue)
      .ToList();
  }

  private bool IsRetimable(ffxPlusBase effect)
  {
    Type type = effect.GetType();
    if (!retimableEffectTypes.TryGetValue(type, out bool retimable))
    {
      Type declarer = type.GetMethod(
        nameof(ffxPlusBase.SetStartTime),
        new[] { typeof(float), typeof(float) }
      )?.DeclaringType;
      retimable = declarer != null && RetimableEffectDeclarers.Contains(declarer.Name);
      retimableEffectTypes.Add(type, retimable);
    }
    return retimable;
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

  private readonly struct DilatedFloor
  {
    internal DilatedFloor(scrFloor floor, float chartSpeed, float dilatedSpeed)
    {
      Floor = floor;
      ChartSpeed = chartSpeed;
      DilatedSpeed = dilatedSpeed;
    }

    internal scrFloor Floor { get; }
    internal float ChartSpeed { get; }
    internal float DilatedSpeed { get; }
  }
}
