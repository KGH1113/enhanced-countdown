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
  private scrFloor dilatedStartFloor;
  private float startFloorChartSpeed;
  private float startFloorDilatedSpeed;

  public bool CanJudgeAtChartTiming => SlowCountdownHooks.ChartTimingAvailable;

  public double EarliestScrubPosition
  {
    get
    {
      // Mirrors scrController.Scrub, which never rewinds before the song's separate countdown time (or zero).
      scrConductor conductor = RequireConductor();
      return conductor.separateCountdownTime ? conductor.crotchetAtStart * conductor.adjustedCountdownTicks : 0.0;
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

  public int DilateLeadIn(StartFloorTiming chart, double factor, out double countdownEnd, out double leadInAdvance)
  {
    RestoreLeadIn();
    scrLevelMaker levelMaker = ADOBase.lm;
    List<scrFloor> floors = levelMaker.listFloors;
    int startFloor = chart.StartFloor;

    // Dilating every floor from the one holding the lead-in start keeps the whole lead-in on dilated floors, so the
    // dilated lead-in is the native one played at factor times the speed. Floor 0 also carries the level countdown.
    int first = startFloor;
    while (first > 1 && floors[first].entryTime > chart.LeadInStart)
    {
      first--;
    }

    // The game derives entry times by adding floor durations from floor 0, so dilating pushes every later floor back.
    // Floors after the start floor get their chart times back exactly; the rest move earlier by the same amount.
    int laterFloors = floors.Count - startFloor - 1;
    var chartEntryTimes = new double[laterFloors];
    var chartPitchAdjustedEntryTimes = new double[laterFloors];
    for (int index = 0; index < laterFloors; index++)
    {
      scrFloor floor = floors[startFloor + 1 + index];
      chartEntryTimes[index] = floor.entryTime;
      chartPitchAdjustedEntryTimes[index] = floor.entryTimePitchAdj;
    }

    for (int index = first; index <= startFloor; index++)
    {
      scrFloor floor = floors[index];
      float chartSpeed = floor.speed;
      // Power-of-two factors keep the float exact, so restoring finds the speed it set.
      float dilatedSpeed = (float)(chartSpeed * factor);
      dilatedFloors.Add(new DilatedFloor(floor, chartSpeed, dilatedSpeed));
      floor.speed = dilatedSpeed;
    }
    dilatedStartFloor = floors[startFloor];
    startFloorChartSpeed = dilatedFloors[dilatedFloors.Count - 1].ChartSpeed;
    startFloorDilatedSpeed = dilatedFloors[dilatedFloors.Count - 1].DilatedSpeed;

    levelMaker.CalculateFloorEntryTimes();
    double advance = floors[startFloor + 1].entryTime - chart.FirstHit;
    double pitch = RequireConductor().song.pitch;
    for (int index = 0; index <= startFloor; index++)
    {
      scrFloor floor = floors[index];
      floor.entryTime -= advance;
      floor.entryTimePitchAdj = floor.entryTime / pitch;
    }
    for (int index = 0; index < laterFloors; index++)
    {
      scrFloor floor = floors[startFloor + 1 + index];
      floor.entryTime = chartEntryTimes[index];
      floor.entryTimePitchAdj = chartPitchAdjustedEntryTimes[index];
    }

    RetimeEffects(floors);
    SortPendingEffects();
    countdownEnd = dilatedStartFloor.entryTimeAfterExtraBeats;
    leadInAdvance = advance;
    return first;
  }

  public bool RestoreLeadIn()
  {
    bool restored = false;
    foreach (DilatedFloor dilated in dilatedFloors)
    {
      // A floor the game rebuilt or recalculated since keeps the game's value.
      if (dilated.Floor != null && dilated.Floor.speed == dilated.DilatedSpeed)
      {
        dilated.Floor.speed = dilated.ChartSpeed;
        restored = true;
      }
    }
    dilatedFloors.Clear();
    dilatedStartFloor = null;

    scrLevelMaker levelMaker = ADOBase.lm;
    scrConductor conductor = ADOBase.conductor;
    if (restored && levelMaker != null && levelMaker.listFloors != null && conductor != null && conductor.song != null)
    {
      // Recalculating from the chart speeds also drops the earlier song positions of the lead-in floors.
      levelMaker.CalculateFloorEntryTimes();
      RetimeEffects(levelMaker.listFloors);
      // A run that has not started yet (a failed start) must also see its pending effects in chart order.
      if (!conductor.hasSongStarted)
      {
        SortPendingEffects();
      }
    }
    return restored;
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

  // Every floor's song position may have changed, so every effect start time derived from it is recomputed.
  private void RetimeEffects(List<scrFloor> floors)
  {
    float bpm = RequireConductor().bpm;
    foreach (scrFloor floor in floors)
    {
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
