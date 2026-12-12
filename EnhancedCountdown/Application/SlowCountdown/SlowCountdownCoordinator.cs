using System;
using System.Globalization;
using EnhancedCountdown.Application.Ports;
using EnhancedCountdown.Domain.Countdown;

namespace EnhancedCountdown.Application.SlowCountdown;

// Slow mode: the native middle-start countdown and lead-in play at a power-of-two fraction (or multiple) of their
// speed, then join the chart's real timeline one slowed tick before the first hit.
internal sealed class SlowCountdownCoordinator
{
  // Same scheduling lead the native ScrubMusicToTime uses before the song clock starts moving.
  private const double StartLeadSeconds = 0.1;

  private readonly IGameWorld gameWorld;
  private readonly ICountdownPreferences preferences;
  private readonly ISlowCountdownRuntime runtime;
  private readonly IModLogger logger;
  private SlowCountdownSession session;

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

  private bool IsActive => session?.Phase == SlowCountdownPhase.Active;

  internal void OnStartRewind(scrController controller, int requestedFloor)
  {
    Abandon();
    // The mode is read once per playtest start; changing it mid-run only affects the next start.
    if (preferences.Mode != CountdownMode.Slow || gameWorld.GetNativeCountdownFallbackReason() != null)
    {
      return;
    }
    string failureReason = runtime.GetCompatibilityFailureReason();
    if (failureReason != null)
    {
      logger.Log("Slow countdown unavailable, using the native countdown: " + failureReason);
      return;
    }
    int startFloor = gameWorld.ResolveStartFloor(requestedFloor);
    if (gameWorld.CanArm(controller, startFloor))
    {
      session = new SlowCountdownSession(controller, preferences.SlowCountdownRange);
    }
  }

  internal void OnInitialScrub(int floorNumber)
  {
    if (
      session?.Phase != SlowCountdownPhase.Armed
      || !gameWorld.CanPrepareInitialScrub(session.Controller, floorNumber)
    )
    {
      return;
    }

    try
    {
      if (!runtime.TryReadNativeCountdown(out NativeCountdownSnapshot native, out string failureReason))
      {
        logger.Log("Slow countdown skipped, using the native countdown: " + failureReason);
        session = null;
        return;
      }

      int exponent = SlowCountdownTempo.ChooseExponent(native.TickBpm, session.Range);
      if (exponent == 0)
      {
        logger.Log(
          string.Format(
            CultureInfo.InvariantCulture,
            "Slow countdown: native count-in {0:0.#} BPM is already within {1}-{2} BPM.",
            native.TickBpm,
            session.Range.MinimumBpm,
            session.Range.MaximumBpm
          )
        );
        session = null;
        return;
      }

      session.Native = native;
      session.Shape = SlowLeadInShape.Create(
        native.TargetSongPosition,
        native.TickSongInterval,
        native.CountdownTicks,
        exponent
      );
      // The native scrub applies effects up to its own lead-in start; effects after the slowed start must
      // instead play live, at the slowed speed, as the lead-in reaches them.
      session.PendingVfxScrubTime = session.Shape.StartSongPosition;
      session.Phase = SlowCountdownPhase.WaitingForSchedule;
    }
    catch (Exception exception)
    {
      logger.LogError("Failed to plan the slow countdown", exception);
      session = null;
    }
  }

  internal bool TryTakeVfxScrubTime(double nativeScrubTime, out double scrubTime)
  {
    scrubTime = nativeScrubTime;
    if (session?.Phase != SlowCountdownPhase.WaitingForSchedule || !session.PendingVfxScrubTime.HasValue)
    {
      return false;
    }

    double planned = session.PendingVfxScrubTime.Value;
    session.PendingVfxScrubTime = null;
    if (planned >= nativeScrubTime)
    {
      return false;
    }
    scrubTime = planned;
    return true;
  }

  internal void OnMusicScheduled(scrController controller)
  {
    if (session == null || controller != session.Controller)
    {
      return;
    }
    if (session.Phase != SlowCountdownPhase.WaitingForSchedule || !gameWorld.CanHandleMusicScheduled(controller))
    {
      session = null;
      return;
    }

    try
    {
      NativeCountdownSnapshot native = session.Native;
      double startTime = runtime.VisualTime + StartLeadSeconds + Math.Max(0.0, native.Calibration);
      SlowLeadInPlan plan = SlowLeadInPlan.Create(
        session.Shape,
        native.Pitch,
        native.Calibration,
        native.AddOffset,
        native.ClipOffset,
        startTime
      );
      session.Plan = plan;
      // Active before applying: rescheduling the countdown hats reads the slowed countdown times.
      session.Phase = SlowCountdownPhase.Active;
      session.SlowMotionActive = true;
      runtime.Apply(plan);
      session.LastSongPosition = plan.SongPositionAt(runtime.VisualTime);
      LogStart(native, plan);
    }
    catch (Exception exception)
    {
      logger.LogError("Failed to start the slow countdown", exception);
      Collapse();
    }
  }

  internal void OnConductorUpdated(scrConductor conductor)
  {
    if (!IsActive || !runtime.IsActiveConductor(conductor))
    {
      return;
    }

    double now = runtime.VisualTime;
    if (!session.Plan.IsSlowed(now))
    {
      // The conductor's own formula already follows the plan from the switch onward.
      return;
    }
    double position = session.Plan.SongPositionAt(now);
    runtime.OverrideSongPosition(position, Math.Max(0.0, position - session.LastSongPosition));
    session.LastSongPosition = position;
  }

  internal void OnEffectStarted(ffxPlusBase effect)
  {
    if (IsActive && session.SlowMotionActive && session.Plan.IsSlowed(runtime.VisualTime))
    {
      runtime.SlowStartedEffect(effect);
    }
  }

  internal bool TryGetCountdownTime(scrConductor conductor, int index, out double audioTime)
  {
    audioTime = 0.0;
    if (!IsActive || !runtime.IsActiveConductor(conductor))
    {
      return false;
    }
    audioTime = session.Plan.CountdownTickAudioTime(index);
    return true;
  }

  // Returns whether the native Checkpoint_Update should run.
  internal bool RunCheckpointUpdate(scrController controller)
  {
    if (!IsActive || controller != session.Controller)
    {
      return true;
    }

    SlowLeadInPlan plan = session.Plan;
    // Play must not start while the timeline is slowed, so the first hit is always judged on the real timeline.
    bool allowPlayerControl = !plan.IsSlowed(runtime.VisualTime);
    runtime.UpdateCheckpointHold(controller, allowPlayerControl, plan.VolumeFractionAt(runtime.AudioTime));
    return false;
  }

  internal void Pump()
  {
    if (!IsActive)
    {
      return;
    }
    if (!gameWorld.IsRuntimeValid(session.Controller))
    {
      Abandon();
      return;
    }

    SlowLeadInPlan plan = session.Plan;
    bool slowed = plan.IsSlowed(runtime.VisualTime);
    if (slowed)
    {
      runtime.UpdateSlowMotion(plan.Factor);
    }
    else if (session.SlowMotionActive)
    {
      runtime.EndSlowMotion();
      session.SlowMotionActive = false;
    }

    if (runtime.IsHoldingCheckpoint(session.Controller))
    {
      return;
    }
    double volumeFraction = plan.VolumeFractionAt(runtime.AudioTime);
    runtime.SetSongVolumeFraction(volumeFraction);
    if (!slowed && volumeFraction >= 1.0)
    {
      session = null;
    }
  }

  internal void OnPauseRequested(scrController controller)
  {
    if (IsActive && controller == session.Controller && gameWorld.IsPauseRequest(controller))
    {
      Collapse();
    }
  }

  internal void OnEditorPlayModeExited()
  {
    Abandon();
  }

  internal void Shutdown()
  {
    Collapse();
  }

  // Ends the session and returns a run that is still playing to the native timeline at its current position.
  private void Collapse()
  {
    SlowCountdownSession current = session;
    // Cleared first so the native countdown times and checkpoint update apply while realigning.
    session = null;
    if (current?.Phase != SlowCountdownPhase.Active)
    {
      return;
    }

    try
    {
      double now = runtime.VisualTime;
      if (current.Plan.IsSlowed(now))
      {
        runtime.RealignToNativeTimeline(current.Plan.SongPositionAt(now));
      }
      else if (!runtime.IsHoldingCheckpoint(current.Controller))
      {
        runtime.SetSongVolumeFraction(1.0);
      }
    }
    catch (Exception exception)
    {
      logger.LogError("Failed to return the slowed lead-in to the native timeline", exception);
    }
    finally
    {
      runtime.EndSlowMotion();
    }
  }

  // Ends the session when the run itself is being reset or left.
  private void Abandon()
  {
    SlowCountdownSession current = session;
    session = null;
    if (current?.Phase == SlowCountdownPhase.Active)
    {
      runtime.EndSlowMotion();
    }
  }

  private void LogStart(NativeCountdownSnapshot native, SlowLeadInPlan plan)
  {
    logger.Log(
      string.Format(
        CultureInfo.InvariantCulture,
        "Slow countdown: native count-in {0:0.#} BPM -> {1:0.#} BPM (x{2}); real-time play resumes {3:0.000} s "
          + "before the first hit, lead-in {4:0.000} s.",
        native.TickBpm,
        native.TickBpm * plan.Factor,
        plan.Factor.ToString("0.######", CultureInfo.InvariantCulture),
        plan.TargetTime - plan.SwitchTime,
        plan.TargetTime - plan.StartTime
      )
    );
  }
}
