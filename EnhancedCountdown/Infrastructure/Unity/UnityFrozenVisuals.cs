using System;
using System.Collections.Generic;
using DG.Tweening;
using DG.Tweening.Core;
using DG.Tweening.Plugins.Options;
using EnhancedCountdown.Application.Ports;
using EnhancedCountdown.Domain.MidRun;
using UnityEngine;
using UnityEngine.Video;

namespace EnhancedCountdown.Infrastructure.Unity;

internal sealed class UnityFrozenVisuals : IFrozenVisuals
{
  private const float FrozenVisualLeadRadians = 0.017453292f;
  private static readonly System.Reflection.FieldInfo HitTextDeadField = typeof(scrHitTextMesh).GetField("dead");
  private static readonly System.Reflection.FieldInfo HitTextTextField = typeof(scrHitTextMesh).GetField("text");
  private readonly Dictionary<scrPlayer, FrozenOrbitState> frozenOrbits = new();
  private scrVfxPlus frozenVfx;
  private double orbitStartedRealtime;
  private bool preparedEffectsResumed;
  private bool backgroundVideoHeld;

  public void ClearHitTexts()
  {
    GameObject hitTextContainer = ADOBase.playerManager?.hitTextManager?.hitTextContainer;
    if (hitTextContainer == null)
    {
      return;
    }

    foreach (Component hitText in hitTextContainer.GetComponentsInChildren(typeof(scrHitTextMesh), includeInactive: true))
    {
      if (hitText == null)
      {
        continue;
      }

      DOTween.Kill(hitText.transform);
      object hitTextText = HitTextTextField?.GetValue(hitText);
      if (hitTextText != null)
      {
        DOTween.Kill(hitTextText);
      }
      HitTextDeadField?.SetValue(hitText, true);
      hitText.gameObject.SetActive(false);
    }
  }

  // scrController.OnMusicScheduled tweens each chosen planet's radius out to the start floor's over at most half a
  // second, which the native count normally covers. A frozen start skips that count and timeScale 0 holds the tween,
  // so it would run right after the first hit and pull the radius back to the start floor's, undoing a radius change
  // on the landed floor. Finish it now, before automatic tiles move the planet.
  public void FinishPlanetPopIn()
  {
    foreach (Tween tween in DOTween.PlayingTweens() ?? new List<Tween>())
    {
      if (tween is TweenerCore<float, float, FloatOptions> tweener && IsPlanetPopIn(tweener))
      {
        tweener.Complete();
      }
    }
  }

  private static bool IsPlanetPopIn(TweenerCore<float, float, FloatOptions> tweener)
  {
    Type closure = tweener.setter?.Target?.GetType();
    if (closure == null || closure.DeclaringType != typeof(scrController))
    {
      return false;
    }

    foreach (
      System.Reflection.FieldInfo field in closure.GetFields(
        System.Reflection.BindingFlags.Instance
          | System.Reflection.BindingFlags.Public
          | System.Reflection.BindingFlags.NonPublic
      )
    )
    {
      if (field.FieldType == typeof(scrPlanet))
      {
        return true;
      }
    }
    return false;
  }

  public void HideStartUi(scrController controller)
  {
    controller.goShown = true;
    scrCountdown countdown = UnityEngine.Object.FindAnyObjectByType<scrCountdown>();
    countdown?.CancelGo();
    scrPressToStart prompt = UnityEngine.Object.FindAnyObjectByType<scrPressToStart>();
    prompt?.HideText();
  }

  public void ScrubToTime(double logicalSongPosition)
  {
    if (scrVfxPlus.instance == null)
    {
      return;
    }

    frozenVfx = scrVfxPlus.instance;
    preparedEffectsResumed = false;
    backgroundVideoHeld = false;
    frozenVfx.pausedTweens.Clear();
    frozenVfx.ScrubToTime((float)logicalSongPosition);
    foreach (Tween tween in frozenVfx.pausedTweens)
    {
      if (tween != null && tween.active)
      {
        tween.Pause();
      }
    }
  }

  public FrozenVisualWarmupSample CaptureWarmupSample()
  {
    return new FrozenVisualWarmupSample(frozenVfx?.pausedTweens?.Count ?? 0, Math.Max(0.0, Time.unscaledDeltaTime));
  }

  public void StartPreLandingMotion(MetronomePlayback? playback)
  {
    RestoreOrbitAngles();
    orbitStartedRealtime = playback?.StartedRealtime ?? Time.realtimeSinceStartupAsDouble;
    foreach (scrPlayer player in ADOBase.playerManager)
    {
      scrPlanet chosenPlanet = player?.planetarySystem?.chosenPlanet;
      if (chosenPlanet == null)
      {
        continue;
      }

      PreparePlanetLayout(player, chosenPlanet);
      NormalizeOrbitRadius(player);
      SetRingOwnership(player, chosenPlanet);

      float direction = chosenPlanet.planetarySystem.isCW ? -1f : 1f;
      double travelRadians = playback == null ? FrozenVisualLeadRadians : CalculateTravelRadians(chosenPlanet);
      double duration = CalculateDuration(playback, travelRadians);
      if (duration <= 0.0)
      {
        travelRadians = FrozenVisualLeadRadians;
      }

      ParticleTimingState[] particleTimings = EnableUnscaledParticleTime(player);
      var orbit = new FrozenOrbitState(
        chosenPlanet,
        chosenPlanet.cosmeticAngle,
        direction,
        travelRadians,
        duration,
        particleTimings
      );
      frozenOrbits[player] = orbit;
      ApplyOrbitAngle(orbit, phase: 0.0);
    }
  }

  private static ParticleTimingState[] EnableUnscaledParticleTime(scrPlayer player)
  {
    List<scrPlanet> planets = player?.planetarySystem?.planetList;
    if (planets == null)
    {
      return Array.Empty<ParticleTimingState>();
    }

    var seen = new HashSet<ParticleSystem>();
    var timings = new List<ParticleTimingState>(planets.Count * 3);
    foreach (scrPlanet planet in planets)
    {
      PlanetRenderer renderer = planet?.planetRenderer;
      if (renderer == null)
      {
        continue;
      }

      EnableUnscaledParticleTime(renderer.tailParticles, seen, timings);
      EnableUnscaledParticleTime(renderer.coreParticles, seen, timings);
      EnableUnscaledParticleTime(renderer.sparks, seen, timings);
    }
    return timings.ToArray();
  }

  private static void EnableUnscaledParticleTime(
    ParticleSystem particleSystem,
    HashSet<ParticleSystem> seen,
    List<ParticleTimingState> timings
  )
  {
    if (particleSystem == null || !seen.Add(particleSystem))
    {
      return;
    }

    ParticleSystem.MainModule main = particleSystem.main;
    timings.Add(new ParticleTimingState(particleSystem, main.useUnscaledTime));
    main.useUnscaledTime = true;
  }

  private static void NormalizeOrbitRadius(scrPlayer player)
  {
    scrFloor floor = player?.currFloor;
    if (floor == null || player.planetarySystem?.planetList == null || scrController.instance == null)
    {
      return;
    }

    float radius = scrController.instance.tileSize * floor.radiusScale;
    foreach (scrPlanet planet in player.planetarySystem.planetList)
    {
      if (planet != null)
      {
        planet.cosmeticRadius = radius;
      }
    }
  }

  private static void PreparePlanetLayout(scrPlayer player, scrPlanet chosenPlanet)
  {
    if (ADOBase.customLevel != null || RDC.debug || player?.currFloor == null)
    {
      return;
    }

    scrFloor floor = player.currFloor;
    chosenPlanet.transform.position = floor.stickToFloor ? floor.transform.position : floor.startPos;
    chosenPlanet.Update_RefreshAngles();
  }

  private static void SetRingOwnership(scrPlayer player, scrPlanet chosenPlanet)
  {
    if (player?.planetarySystem?.planetList == null)
    {
      return;
    }

    foreach (scrPlanet planet in player.planetarySystem.planetList)
    {
      if (planet?.planetRenderer?.ringComp != null)
      {
        planet.planetRenderer.ringComp.Switch(planet == chosenPlanet, instant: true);
      }
    }
  }

  public void UpdatePreLandingMotion()
  {
    if (frozenOrbits.Count == 0)
    {
      return;
    }

    double elapsed = Math.Max(0.0, Time.realtimeSinceStartupAsDouble - orbitStartedRealtime);
    foreach (KeyValuePair<scrPlayer, FrozenOrbitState> pair in frozenOrbits)
    {
      FrozenOrbitState orbit = pair.Value;
      if (pair.Key == null || orbit.ChosenPlanet == null || orbit.Duration <= 0.0)
      {
        continue;
      }

      double phase = elapsed / orbit.Duration;
      phase -= Math.Floor(phase);
      ApplyOrbitAngle(orbit, phase);
    }
  }

  // scrVfxPlus.Update starts the background video once the song counts as started (a middle start sets that
  // before the freeze), seeking it to the frozen song position. The VideoPlayer then runs on its own clock, which
  // neither Time.timeScale nor the paused listener stops. Run after that Update, so the video stays on the
  // frame the game seeked to.
  public void HoldBackgroundVideo()
  {
    VideoPlayer video = frozenVfx != null ? frozenVfx.videoBG : null;
    if (video == null || !video.isPlaying)
    {
      return;
    }

    video.Pause();
    backgroundVideoHeld = true;
  }

  private void ReleaseBackgroundVideo()
  {
    if (!backgroundVideoHeld)
    {
      return;
    }

    backgroundVideoHeld = false;
    VideoPlayer video = frozenVfx.videoBG;
    if (video != null && !video.isPlaying)
    {
      // scrVfxPlus starts the video only once per run. Clearing that flag lets its next Update seek the video to
      // the live song position and play it, the same way it starts the video without a frozen start.
      frozenVfx.hasPlayed = false;
    }
  }

  private static double CalculateTravelRadians(scrPlanet planet)
  {
    double timingDirection = planet.planetarySystem.isCW ? 1.0 : -1.0;
    double travel = (planet.targetExitAngle - planet.snappedLastAngle) * timingDirection;
    return IsFinite(travel) && travel > FrozenVisualLeadRadians ? travel : FrozenVisualLeadRadians;
  }

  private static double CalculateDuration(MetronomePlayback? playback, double travelRadians)
  {
    if (playback == null)
    {
      return 0.0;
    }

    double movingRadians = travelRadians - FrozenVisualLeadRadians;
    if (movingRadians <= 0.0)
    {
      return 0.0;
    }

    double duration = movingRadians / Math.PI * playback.Value.OriginalBeatInterval;
    return IsFinite(duration) && duration > 0.0 ? duration : 0.0;
  }

  private static void ApplyOrbitAngle(FrozenOrbitState orbit, double phase)
  {
    double remainingRadians = FrozenVisualLeadRadians + (orbit.TravelRadians - FrozenVisualLeadRadians) * (1.0 - phase);
    orbit.ChosenPlanet.cosmeticAngle = orbit.OriginalAngle + (float)(remainingRadians * orbit.Direction);
    orbit.ChosenPlanet.Update_RefreshAngles();
  }

  private static bool IsFinite(double value)
  {
    return !double.IsNaN(value) && !double.IsInfinity(value);
  }

  private void RestoreOrbitAngles()
  {
    foreach (KeyValuePair<scrPlayer, FrozenOrbitState> pair in frozenOrbits)
    {
      RestoreOrbit(pair.Value);
    }
    frozenOrbits.Clear();
  }

  public void RestorePlayer(scrPlayer player)
  {
    if (player == null || !frozenOrbits.TryGetValue(player, out FrozenOrbitState orbit))
    {
      return;
    }

    RestoreOrbit(orbit);
    frozenOrbits.Remove(player);
  }

  public void ResumePreparedEffects()
  {
    if (preparedEffectsResumed || frozenVfx == null)
    {
      return;
    }

    foreach (Tween tween in frozenVfx.pausedTweens)
    {
      if (tween != null && tween.active)
      {
        tween.Play();
      }
    }
    preparedEffectsResumed = true;
  }

  public void RefreezePreparedEffects()
  {
    if (!preparedEffectsResumed || frozenVfx == null)
    {
      return;
    }

    foreach (Tween tween in frozenVfx.pausedTweens)
    {
      if (tween != null && tween.active)
      {
        tween.Pause();
      }
    }
    preparedEffectsResumed = false;
  }

  private static void RestoreOrbit(FrozenOrbitState orbit)
  {
    foreach (ParticleTimingState timing in orbit.ParticleTimings)
    {
      timing.Restore();
    }

    if (orbit.ChosenPlanet == null)
    {
      return;
    }

    orbit.ChosenPlanet.cosmeticAngle = orbit.OriginalAngle;
    orbit.ChosenPlanet.Update_RefreshAngles();
  }

  public void RestoreAll()
  {
    RestoreOrbitAngles();

    if (frozenVfx == null)
    {
      return;
    }

    ReleaseBackgroundVideo();
    ResumePreparedEffects();
    frozenVfx.pausedTweens.Clear();
    frozenVfx = null;
    preparedEffectsResumed = false;
  }

  private readonly struct FrozenOrbitState
  {
    internal FrozenOrbitState(
      scrPlanet chosenPlanet,
      float originalAngle,
      float direction,
      double travelRadians,
      double duration,
      ParticleTimingState[] particleTimings
    )
    {
      ChosenPlanet = chosenPlanet;
      OriginalAngle = originalAngle;
      Direction = direction;
      TravelRadians = travelRadians;
      Duration = duration;
      ParticleTimings = particleTimings;
    }

    internal scrPlanet ChosenPlanet { get; }
    internal float OriginalAngle { get; }
    internal float Direction { get; }
    internal double TravelRadians { get; }
    internal double Duration { get; }
    internal ParticleTimingState[] ParticleTimings { get; }
  }

  private readonly struct ParticleTimingState
  {
    internal ParticleTimingState(ParticleSystem particleSystem, bool useUnscaledTime)
    {
      ParticleSystem = particleSystem;
      UseUnscaledTime = useUnscaledTime;
    }

    private ParticleSystem ParticleSystem { get; }
    private bool UseUnscaledTime { get; }

    internal void Restore()
    {
      if (ParticleSystem == null)
      {
        return;
      }

      ParticleSystem.MainModule main = ParticleSystem.main;
      main.useUnscaledTime = UseUnscaledTime;
    }
  }
}
