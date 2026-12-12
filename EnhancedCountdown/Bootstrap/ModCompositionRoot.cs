using EnhancedCountdown.Application.MidRun;
using EnhancedCountdown.Application.Ports;
using EnhancedCountdown.Application.SlowCountdown;
using EnhancedCountdown.Infrastructure.Adofai;
using EnhancedCountdown.Infrastructure.Unity;
using UnityModManagerNet;

namespace EnhancedCountdown.Bootstrap;

internal static class ModCompositionRoot
{
  internal static MidRunCoordinator Coordinator { get; private set; }
  internal static SlowCountdownCoordinator SlowCountdown { get; private set; }

  internal static void Initialize(UnityModManager.ModEntry entry, ICountdownPreferences preferences)
  {
    Shutdown();
    var logger = new ModLogger(entry);
    var gameWorld = new AdofaiGameWorld();
    var audioTimeline = new AdofaiAudioTimeline(logger);
    var hitSounds = new AdofaiHitSoundScheduler(logger);
    var metronome = new UnityFrozenMetronome(logger, entry.Path);
    var visuals = new UnityFrozenVisuals();
    var startPreparer = new FrozenStartPreparer(gameWorld, audioTimeline, hitSounds, visuals);
    var runtimeRestorer = new FrozenRuntimeRestorer(audioTimeline, hitSounds, visuals, logger);
    Coordinator = new MidRunCoordinator(
      gameWorld,
      preferences,
      audioTimeline,
      hitSounds,
      metronome,
      visuals,
      logger,
      startPreparer,
      runtimeRestorer
    );
    SlowCountdown = new SlowCountdownCoordinator(gameWorld, preferences, new AdofaiSlowCountdownRuntime(), logger);
  }

  internal static void Shutdown()
  {
    Coordinator?.Shutdown();
    Coordinator = null;
    SlowCountdown?.Shutdown();
    SlowCountdown = null;
    UnityMetronomeControlPanel.ReleaseCachedAssets();
    UnityMetronomeDisplay.ReleaseCachedAssets();
  }
}
