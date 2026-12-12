using System;
using System.Reflection;
using EnhancedCountdown.Application.SlowCountdown;
using EnhancedCountdown.Bootstrap;
using EnhancedCountdown.Infrastructure.Compatibility;
using HarmonyLib;

namespace EnhancedCountdown.Presentation.Patches;

[HarmonyPatch]
internal static class SlowCountdownConductorUpdatePatch
{
  private static bool Prepare()
  {
    return AdofaiRuntimeApi.ConductorUpdateMethod != null;
  }

  private static MethodBase TargetMethod()
  {
    return AdofaiRuntimeApi.ConductorUpdateMethod;
  }

  [HarmonyPostfix]
  private static void Postfix(scrConductor __instance)
  {
    ModCompositionRoot.SlowCountdown?.OnConductorUpdated(__instance);
  }
}

[HarmonyPatch(typeof(scrConductor), nameof(scrConductor.GetCountdownTime))]
internal static class SlowCountdownTimePatch
{
  [HarmonyPostfix]
  private static void Postfix(scrConductor __instance, int __0, ref double __result)
  {
    SlowCountdownCoordinator coordinator = ModCompositionRoot.SlowCountdown;
    if (coordinator != null && coordinator.TryGetCountdownTime(__instance, __0, out double audioTime))
    {
      __result = audioTime;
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

[HarmonyPatch(typeof(scrVfxPlus), nameof(scrVfxPlus.ScrubToTime))]
internal static class SlowCountdownVfxScrubPatch
{
  [HarmonyPrefix]
  private static void Prefix(ref float __0)
  {
    SlowCountdownCoordinator coordinator = ModCompositionRoot.SlowCountdown;
    if (coordinator != null && coordinator.TryTakeVfxScrubTime(__0, out double scrubTime))
    {
      __0 = (float)scrubTime;
    }
  }
}

[HarmonyPatch(typeof(ffxPlusBase), nameof(ffxPlusBase.StartEffect), new Type[0])]
internal static class SlowCountdownEffectStartPatch
{
  [HarmonyPostfix]
  private static void Postfix(ffxPlusBase __instance)
  {
    ModCompositionRoot.SlowCountdown?.OnEffectStarted(__instance);
  }
}
