using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace EnhancedCountdown.Infrastructure.Compatibility;

// Game members Slow mode needs to judge the first hit of a dilated lead-in with chart timing. Each is looked up with
// the parameters its hook reads, so a missing or changed one leaves the hook unpatched and turns chart timing off
// instead of failing the mod load.
internal static class SlowCountdownHooks
{
  internal static readonly MethodInfo[] SwitchChosenMethods = Declared(typeof(scrPlanet), "SwitchChosen");

  internal static readonly MethodInfo HitMarginInDegreesMethod = FindWithParameters(
    typeof(scrMisc),
    "GetHitMarginInDeg",
    ("hitAngle", typeof(float)),
    ("refAngle", typeof(float)),
    ("floorBpm", typeof(float))
  );

  // Builds without input ticks judge in degrees only and have no seconds variant.
  private static readonly bool HasHitMarginInSeconds = Declared(typeof(scrMisc), "GetHitMarginInSec").Length > 0;

  internal static readonly MethodInfo HitMarginInSecondsMethod = FindWithParameters(
    typeof(scrMisc),
    "GetHitMarginInSec",
    ("floorBpm", typeof(float))
  );

  // Cosmetic; chart timing works without it.
  internal static readonly MethodInfo ErrorMeterAddHitMethod = FindWithParameters(
    typeof(scrHitErrorMeter),
    "AddHit",
    ("angleDiff", typeof(float)),
    ("hitFloor", typeof(scrFloor))
  );

  internal static readonly MethodInfo OvershootCheckMethod = OnlyOne(Declared(typeof(scrPlayer), "CheckPostHoldFail"));

  private static readonly FieldInfo CheckpointStartTimeField = FindField(typeof(scrController), "startTime");
  private static readonly MethodInfo AdjustAngleMethod = FindAdjustAngle(OvershootCheckMethod);

  internal static bool ChartTimingAvailable =>
    SwitchChosenMethods.Length > 0
    && HitMarginInDegreesMethod != null
    && (HitMarginInSecondsMethod != null || !HasHitMarginInSeconds)
    && OvershootCheckMethod != null
    && (OvershootCheckMethod.GetParameters().Length == 0 || AdjustAngleMethod != null)
    && AdofaiRuntimeApi.CheckpointUpdateMethod != null
    && CheckpointStartTimeField != null;

  // Song position at which the controller entered the Checkpoint state.
  internal static double GetCheckpointStartTime(scrController controller)
  {
    return (double)CheckpointStartTimeField.GetValue(controller);
  }

  // Same planet-angle update the game makes for an input tick before its late check; no tick means no update.
  internal static void AdjustAngleToTick(scrPlayer player, object targetTick)
  {
    if (targetTick != null && AdjustAngleMethod != null)
    {
      AdjustAngleMethod.Invoke(null, new[] { player, targetTick });
    }
  }

  private static MethodInfo[] Declared(Type type, string name)
  {
    try
    {
      return AccessTools.GetDeclaredMethods(type).Where(method => method.Name == name).ToArray();
    }
    catch (Exception)
    {
      return new MethodInfo[0];
    }
  }

  private static MethodInfo OnlyOne(MethodInfo[] methods)
  {
    return methods.Length == 1 ? methods[0] : null;
  }

  private static MethodInfo FindWithParameters(Type type, string name, params (string Name, Type Type)[] required)
  {
    return OnlyOne(
      Declared(type, name)
        .Where(method =>
          required.All(expected =>
            method
              .GetParameters()
              .Any(parameter => parameter.Name == expected.Name && parameter.ParameterType == expected.Type)
          )
        )
        .ToArray()
    );
  }

  private static FieldInfo FindField(Type type, string name)
  {
    try
    {
      FieldInfo field = AccessTools.Field(type, name);
      return field != null && field.FieldType == typeof(double) && !field.IsStatic ? field : null;
    }
    catch (Exception)
    {
      return null;
    }
  }

  // AsyncInputUtils.AdjustAngle(scrPlayer, tick) for the tick type the late check receives.
  private static MethodInfo FindAdjustAngle(MethodInfo overshootCheck)
  {
    ParameterInfo[] parameters = overshootCheck?.GetParameters();
    if (parameters == null || parameters.Length != 1)
    {
      return null;
    }
    Type tickType = Nullable.GetUnderlyingType(parameters[0].ParameterType);
    if (tickType == null)
    {
      return null;
    }

    try
    {
      Type utilities = AccessTools.TypeByName("AsyncInputUtils");
      return utilities == null
        ? null
        : OnlyOne(
          Declared(utilities, "AdjustAngle")
            .Where(method =>
            {
              ParameterInfo[] adjustParameters = method.GetParameters();
              return method.IsStatic
                && adjustParameters.Length == 2
                && adjustParameters[0].ParameterType == typeof(scrPlayer)
                && adjustParameters[1].ParameterType == tickType;
            })
            .ToArray()
        );
    }
    catch (Exception)
    {
      return null;
    }
  }
}
