using System;
using System.Globalization;
using EnhancedCountdown.Application.Ports;
using EnhancedCountdown.Domain.Countdown;

namespace EnhancedCountdown.Application.SlowCountdown;

// Slow mode: the floors of the native lead-in run at a power-of-two fraction (or multiple) of their speed, so the
// native countdown and the planet keep the count-in tempo until the first hit lands on the next tile. The song plays
// at its normal speed, started early enough to meet the chart at the first hit.
internal sealed class SlowCountdownCoordinator
{
  private readonly IGameWorld gameWorld;
  private readonly ICountdownPreferences preferences;
  private readonly ISlowCountdownRuntime runtime;
  private readonly IModLogger logger;
  private SlowCountdownSession session;
  private int hitJudgementNesting;
  private bool reportedMissingChartTiming;

  internal SlowCountdownCoordinator(
    IGameWorld gameWorld,
    ICountdownPreferences preferences,
    ISlowCountdownRuntime runtime,
    IModLogger logger
  )
  {
    this.gameWorld = gameWorld;
    this.preferences = preferences;
    this.runtime = runtime;
    this.logger = logger;
  }

  private bool IsDilated => session?.Phase == SlowCountdownPhase.Dilated;

  private bool JudgesAtChartTiming => IsDilated && session.LeadIn.JudgesAtChartTiming && session.ChartTimingUsable;

  internal void OnStartRewind(scrController controller, int requestedFloor)
  {
    EndSession();
    // The mode is read once per playtest start; changing it mid-run only affects the next start.
    if (preferences.Mode != CountdownMode.Slow || gameWorld.GetNativeCountdownFallbackReason() != null)
    {
      return;
    }
    int startFloor = gameWorld.ResolveStartFloor(requestedFloor);
    if (gameWorld.CanArm(controller, startFloor))
    {
      session = new SlowCountdownSession(controller, preferences.SlowCountdownRange);
    }
  }

  // Runs once Start_Rewind has laid out the run's floor timeline and before the initial scrub reads it.
  internal void OnStartRewound(scrController controller)
  {
    if (session?.Phase != SlowCountdownPhase.Armed || controller != session.Controller)
    {
      return;
    }

    try
    {
      DilateLeadIn();
    }
    catch (Exception exception)
    {
      logger.LogError("Failed to slow the countdown, using the native countdown", exception);
      EndSession();
    }
  }

  private void DilateLeadIn()
  {
    if (!runtime.TryReadStartFloor(out StartFloorTiming chart, out string failureReason))
    {
      logger.Log("Slow countdown skipped, using the native countdown: " + failureReason);
      session = null;
      return;
    }

    int exponent = SlowCountdownTempo.ChooseExponent(chart.TickBpm, session.Range);
    if (exponent == 0)
    {
      logger.Log(
        string.Format(
          CultureInfo.InvariantCulture,
          "Slow countdown: native count-in {0:0.#} BPM is already within {1}-{2} BPM.",
          chart.TickBpm,
          session.Range.MinimumBpm,
          session.Range.MaximumBpm
        )
      );
      session = null;
      return;
    }

    double factor = SlowCountdownTempo.FactorFor(exponent);
    // A slowed practice start is judged as the player sees it. An authored checkpoint, or a count sped up past the
    // chart, keeps the chart's own timing windows for the first hit.
    bool chartTiming = factor > 1.0 || chart.IsCheckpoint;
    if (chartTiming && !runtime.CanJudgeAtChartTiming)
    {
      if (!reportedMissingChartTiming)
      {
        reportedMissingChartTiming = true;
        logger.Log("Slow countdown: this game build cannot judge the first hit with chart timing; judging as shown.");
      }
      chartTiming = false;
    }

    // A failure part way is restored by EndSession, which undoes whatever the runtime changed.
    int firstFloor = runtime.DilateLeadIn(chart, factor, out double countdownEnd, out double firstHit);
    session.LeadIn = DilatedLeadIn.Create(chart, firstFloor, factor, countdownEnd, firstHit, chartTiming);
    runtime.ShiftVideo(session.LeadIn.ChartDelay);
    session.Phase = SlowCountdownPhase.Dilated;
    LogStart(chart, session.LeadIn);
  }

  internal void OnInitialScrub(int floorNumber)
  {
    if (
      IsDilated
      && floorNumber == session.LeadIn.StartFloor
      && gameWorld.CanPrepareInitialScrub(session.Controller, floorNumber)
    )
    {
      session.InitialScrubRunning = true;
    }
  }

  internal void OnInitialScrubFinished()
  {
    if (session != null)
    {
      session.InitialScrubRunning = false;
    }
  }

  // Called before scrConductor.ScrubMusicToTime. Moves the initial scrub's music seek earlier by the chart delay.
  internal bool TryShiftMusicScrub(ref double songPosition, out ShiftedSongStart start)
  {
    start = default;
    if (!IsDilated || !session.InitialScrubRunning)
    {
      return false;
    }
    // One seek per run: later scrubs (if any) are the game's own.
    session.InitialScrubRunning = false;

    try
    {
      start = ShiftedSongStart.Calculate(songPosition, session.LeadIn.ChartDelay, runtime.ClipTimeAtSongZero);
    }
    catch (Exception exception)
    {
      logger.LogError("Failed to shift the song for the slow countdown", exception);
      return false;
    }
    if (!start.ChangesScrub)
    {
      return false;
    }
    songPosition = start.ScrubPosition;
    return true;
  }

  // Called after a music scrub that TryShiftMusicScrub moved.
  internal void OnShiftedMusicScrubbed(ShiftedSongStart start)
  {
    try
    {
      runtime.CompleteShiftedScrub(start);
      if (start.StartDelay > 0.0)
      {
        logger.Log(
          string.Format(
            CultureInfo.InvariantCulture,
            "Slow countdown: the song starts {0:0.000} s after the scrub because the lead-in reaches before it.",
            start.StartDelay
          )
        );
      }
    }
    catch (Exception exception)
    {
      logger.LogError("Failed to realign the song clock for the slow countdown", exception);
    }
  }

  // Returns whether the native Checkpoint_Update should run.
  internal bool RunCheckpointUpdate(scrController controller)
  {
    if (!JudgesAtChartTiming || controller != session.Controller)
    {
      return true;
    }

    try
    {
      runtime.HoldCheckpointUntil(controller, session.LeadIn.ControlStart);
      return false;
    }
    catch (Exception exception)
    {
      DisableChartTiming("hold player control", exception);
      return true;
    }
  }

  // Called around scrPlanet.SwitchChosen; returns whether ExitHitJudgement must be called.
  internal bool EnterHitJudgement(scrPlanet planet)
  {
    if (!JudgesAtChartTiming || planet == null || !runtime.IsDilatedStartFloor(planet.currfloor))
    {
      return false;
    }
    hitJudgementNesting++;
    return true;
  }

  internal void ExitHitJudgement()
  {
    if (hitJudgementNesting > 0)
    {
      hitJudgementNesting--;
    }
  }

  // Hit-margin inputs while the first hit leaves the dilated start floor, converted to chart speed.
  internal void ToChartTiming(ref float floorBpm)
  {
    if (hitJudgementNesting > 0 && JudgesAtChartTiming)
    {
      floorBpm = (float)session.LeadIn.ToChartBpm(floorBpm);
    }
  }

  internal void ToChartTiming(ref float hitAngle, float referenceAngle, ref float floorBpm)
  {
    if (hitJudgementNesting > 0 && JudgesAtChartTiming)
    {
      hitAngle = (float)session.LeadIn.ToChartAngle(hitAngle, referenceAngle);
      floorBpm = (float)session.LeadIn.ToChartBpm(floorBpm);
    }
  }

  // Called before scrHitErrorMeter.AddHit; returns whether FinishErrorMeterHit must be called.
  internal bool PrepareErrorMeterHit(ref float angleDifference, scrFloor hitFloor)
  {
    if (!JudgesAtChartTiming || !runtime.IsDilatedStartFloor(hitFloor))
    {
      return false;
    }
    // The meter scales the angle by the floor's own tempo, so it reads the chart speed while it does.
    angleDifference = (float)(angleDifference / session.LeadIn.Factor);
    runtime.UseChartSpeedOnStartFloor(true);
    return true;
  }

  internal void FinishErrorMeterHit()
  {
    runtime.UseChartSpeedOnStartFloor(false);
  }

  // Returns whether the native scrPlayer.CheckPostHoldFail should run.
  internal bool RunOvershootCheck(scrPlayer player, object[] arguments)
  {
    if (!JudgesAtChartTiming || player?.planetarySystem?.chosenPlanet == null)
    {
      return true;
    }
    if (!runtime.IsDilatedStartFloor(player.planetarySystem.chosenPlanet.currfloor))
    {
      return true;
    }

    try
    {
      object targetTick = arguments != null && arguments.Length > 0 ? arguments[0] : null;
      runtime.CheckOvershootAtChartTiming(player, targetTick, session.LeadIn.Factor);
      return false;
    }
    catch (Exception exception)
    {
      DisableChartTiming("check the first hit's late limit", exception);
      return true;
    }
  }

  // The level is being rebuilt or played again; dilated floors must not leak into the new layout.
  internal void OnLevelReloading()
  {
    EndSession();
  }

  internal void OnEditorPlayModeExited()
  {
    EndSession();
  }

  internal void Shutdown()
  {
    EndSession();
  }

  private void DisableChartTiming(string action, Exception exception)
  {
    session.ChartTimingUsable = false;
    hitJudgementNesting = 0;
    logger.LogError("Slow countdown could not " + action + " with chart timing; judging as shown", exception);
  }

  private void EndSession()
  {
    session = null;
    hitJudgementNesting = 0;
    try
    {
      if (runtime.RestoreLeadIn())
      {
        logger.Log("Slow countdown: restored the chart speed of the lead-in floors.");
      }
    }
    catch (Exception exception)
    {
      logger.LogError("Failed to restore the chart speed of the lead-in floors", exception);
    }
  }

  private void LogStart(StartFloorTiming chart, DilatedLeadIn leadIn)
  {
    logger.Log(
      string.Format(
        CultureInfo.InvariantCulture,
        "Slow countdown: native count-in {0:0.#} BPM -> {1:0.#} BPM (x{2}) on floors {3}-{4}; the chart resumes "
          + "{5:0.000} s later on the song clock; first hit judged {6}.",
        chart.TickBpm,
        chart.TickBpm * leadIn.Factor,
        leadIn.Factor.ToString("0.######", CultureInfo.InvariantCulture),
        leadIn.FirstFloor,
        leadIn.StartFloor,
        leadIn.ChartDelay,
        leadIn.JudgesAtChartTiming ? "with chart timing" : "as shown"
      )
    );
  }
}
