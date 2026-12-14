using System.Collections.Generic;
using System.Reflection;
using EnhancedCountdown.Application.SlowCountdown;
using EnhancedCountdown.Bootstrap;
using EnhancedCountdown.Infrastructure.Compatibility;
using HarmonyLib;

namespace EnhancedCountdown.Presentation.Patches;

// Hooks that judge the first hit off a dilated start tile with the chart's timing. Each one is inert unless Slow
// mode chose chart timing for the run, and each is skipped on builds where its target looks different.

[HarmonyPatch]
internal static class SlowCountdownJudgingScopePatch
{
  private static bool Prepare()
  {
    return SlowCountdownHooks.SwitchChosenMethods.Length > 0;
  }

  private static IEnumerable<MethodBase> TargetMethods()
  {
    return SlowCountdownHooks.SwitchChosenMethods;
  }

  [HarmonyPrefix]
  private static void Prefix(scrPlanet __instance, out bool __state)
  {
    __state = ModCompositionRoot.SlowCountdown?.EnterHitJudgement(__instance) ?? false;
  }

  [HarmonyFinalizer]
  private static void Finalizer(bool __state)
  {
    if (__state)
    {
      ModCompositionRoot.SlowCountdown?.ExitHitJudgement();
    }
  }
}

[HarmonyPatch]
internal static class SlowCountdownAngleMarginPatch
{
  private static bool Prepare()
  {
    return SlowCountdownHooks.HitMarginInDegreesMethod != null;
  }

  private static MethodBase TargetMethod()
  {
    return SlowCountdownHooks.HitMarginInDegreesMethod;
  }

  [HarmonyPrefix]
  private static void Prefix(ref float hitAngle, float refAngle, ref float floorBpm)
  {
    ModCompositionRoot.SlowCountdown?.ToChartTiming(ref hitAngle, refAngle, ref floorBpm);
  }
}

[HarmonyPatch]
internal static class SlowCountdownTimeMarginPatch
{
  private static bool Prepare()
  {
    return SlowCountdownHooks.HitMarginInSecondsMethod != null;
  }

  private static MethodBase TargetMethod()
  {
    return SlowCountdownHooks.HitMarginInSecondsMethod;
  }

  [HarmonyPrefix]
  private static void Prefix(ref float floorBpm)
  {
    ModCompositionRoot.SlowCountdown?.ToChartTiming(ref floorBpm);
  }
}

[HarmonyPatch]
internal static class SlowCountdownErrorMeterPatch
{
  private static bool Prepare()
  {
    return SlowCountdownHooks.ErrorMeterAddHitMethod != null;
  }

  private static MethodBase TargetMethod()
  {
    return SlowCountdownHooks.ErrorMeterAddHitMethod;
  }

  [HarmonyPrefix]
  private static void Prefix(ref float angleDiff, scrFloor hitFloor, out SlowCountdownCoordinator __state)
  {
    SlowCountdownCoordinator coordinator = ModCompositionRoot.SlowCountdown;
    __state = coordinator != null && coordinator.PrepareErrorMeterHit(ref angleDiff, hitFloor) ? coordinator : null;
  }

  [HarmonyFinalizer]
  private static void Finalizer(SlowCountdownCoordinator __state)
  {
    __state?.FinishErrorMeterHit();
  }
}

[HarmonyPatch]
internal static class SlowCountdownOvershootPatch
{
  private static bool Prepare()
  {
    return SlowCountdownHooks.OvershootCheckMethod != null;
  }

  private static MethodBase TargetMethod()
  {
    return SlowCountdownHooks.OvershootCheckMethod;
  }

  [HarmonyPrefix]
  private static bool Prefix(scrPlayer __instance, object[] __args)
  {
    return ModCompositionRoot.SlowCountdown?.RunOvershootCheck(__instance, __args) ?? true;
  }
}
