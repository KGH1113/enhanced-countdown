using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EnhancedCountdown.Bootstrap;
using EnhancedCountdown.Domain.Countdown;
using EnhancedCountdown.Infrastructure.Compatibility;
using HarmonyLib;

namespace EnhancedCountdown.Presentation.Patches;

// Any (re)play of the level rebuilds the floor layout; dilated floors are restored before the game reads them.
[HarmonyPatch]
internal static class SlowCountdownLevelPlayPatch
{
  private static IEnumerable<MethodBase> TargetMethods()
  {
    return AccessTools
      .GetDeclaredMethods(typeof(scnGame))
      .Where(method => !method.IsStatic && method.Name == nameof(scnGame.Play))
      .Cast<MethodBase>();
  }

  [HarmonyPrefix]
  private static void Prefix()
  {
    ModCompositionRoot.SlowCountdown?.OnLevelReloading();
  }
}

[HarmonyPatch]
internal static class SlowCountdownApplyEventsPatch
{
  private static IEnumerable<MethodBase> TargetMethods()
  {
    return AccessTools
      .GetDeclaredMethods(typeof(scnGame))
      .Where(method => method.Name == nameof(scnGame.ApplyEventsToFloors))
      .Cast<MethodBase>();
  }

  [HarmonyPrefix]
  private static void Prefix()
  {
    ModCompositionRoot.SlowCountdown?.OnLevelReloading();
  }
}

[HarmonyPatch(typeof(scrConductor), nameof(scrConductor.ScrubMusicToTime))]
internal static class SlowCountdownMusicScrubPatch
{
  [HarmonyPrefix]
  private static void Prefix(ref double __0, out ShiftedSongStart __state)
  {
    __state = default;
    ModCompositionRoot.SlowCountdown?.TryShiftMusicScrub(ref __0, out __state);
  }

  [HarmonyPostfix]
  private static void Postfix(ShiftedSongStart __state)
  {
    if (__state.ChangesScrub)
    {
      ModCompositionRoot.SlowCountdown?.OnShiftedMusicScrubbed(__state);
    }
  }
}

[HarmonyPatch]
internal static class SlowCountdownCheckpointHoldPatch
{
  private static bool Prepare()
  {
    return AdofaiRuntimeApi.CheckpointUpdateMethod != null;
  }

  private static MethodBase TargetMethod()
  {
    return AdofaiRuntimeApi.CheckpointUpdateMethod;
  }

  [HarmonyPrefix]
  private static bool Prefix(scrController __instance)
  {
    return ModCompositionRoot.SlowCountdown?.RunCheckpointUpdate(__instance) ?? true;
  }
}
