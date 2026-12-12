using System.Reflection;
using HarmonyLib;
using EnhancedCountdown.Bootstrap;
using EnhancedCountdown.Domain.Countdown;
using EnhancedCountdown.Infrastructure.Settings;
using EnhancedCountdown.Presentation;
using UnityEngine;
using UnityModManagerNet;

namespace EnhancedCountdown;

public static class Main
{
  private static Harmony harmony;
  private static GameObject runtimeHostObject;
  private static UpdateSettings updateSettings;
  private static string updateSettingsPath;
  private static CountdownSettings countdownSettings;
  private static string countdownSettingsPath;
  private static bool countdownSettingsDirty;
  private static ModLocale guiLocale;
  private static GUIStyle localizedLabelStyle;
  private static GUIStyle localizedToggleStyle;
  private static GUIStyle localizedButtonStyle;
  private static string[] countdownModeLabels;

  public static bool Load(UnityModManager.ModEntry entry)
  {
    try
    {
      updateSettingsPath = System.IO.Path.Combine(entry.Path, "UpdateSettings.json");
      updateSettings = UpdateSettings.Load(updateSettingsPath);
      countdownSettingsPath = System.IO.Path.Combine(entry.Path, "CountdownSettings.json");
      countdownSettings = CountdownSettings.Load(countdownSettingsPath);
      ModCompositionRoot.Initialize(entry, countdownSettings);
      harmony = new Harmony(entry.Info.Id);
      harmony.PatchAll(Assembly.GetExecutingAssembly());
      CreateRuntimeHost();
      entry.OnToggle = OnToggle;
      entry.OnUnload = OnUnload;
      entry.OnGUI = OnGUI;
      entry.OnSaveGUI = OnSaveGUI;
      entry.OnHideGUI = OnSaveGUI;
      entry.Logger.Log("EnhancedCountdown loaded.");
      return true;
    }
    catch (System.Exception exception)
    {
      ModCompositionRoot.Shutdown();
      entry.Logger.Error(exception.ToString());
      return false;
    }
  }

  private static void CreateRuntimeHost()
  {
    if (runtimeHostObject != null)
    {
      return;
    }

    runtimeHostObject = new GameObject("EnhancedCountdown.RuntimeHost");
    runtimeHostObject.AddComponent<RuntimeHost>();
    Object.DontDestroyOnLoad(runtimeHostObject);
  }

  private static bool OnToggle(UnityModManager.ModEntry entry, bool enabled)
  {
    if (enabled)
    {
      if (ModCompositionRoot.Coordinator == null)
      {
        ModCompositionRoot.Initialize(entry, countdownSettings);
      }
      if (harmony == null)
      {
        harmony = new Harmony(entry.Info.Id);
        harmony.PatchAll(Assembly.GetExecutingAssembly());
      }
      CreateRuntimeHost();
      return true;
    }

    Disable(entry);
    return true;
  }

  private static bool OnUnload(UnityModManager.ModEntry entry)
  {
    SaveUpdateSettings(entry);
    SaveCountdownSettings(entry);
    Disable(entry);
    return true;
  }

  private static void OnGUI(UnityModManager.ModEntry entry)
  {
    ModLocale locale = ModLocalization.CurrentLocale;
    EnsureLocalizedGuiStyles(locale);
    DrawCountdownSettings(entry, locale);
    GUILayout.Space(12f);
    GUILayout.Label(ModLocalization.Get(ModText.Updates, locale), localizedLabelStyle);
    bool receiveBetaUpdates = GUILayout.Toggle(
      updateSettings.ReceiveBetaUpdates,
      ModLocalization.Get(ModText.ReceiveBetaUpdates, locale),
      localizedToggleStyle
    );
    GUILayout.Label(ModLocalization.Get(ModText.BetaWarning, locale), localizedLabelStyle);
    if (receiveBetaUpdates == updateSettings.ReceiveBetaUpdates)
      return;
    updateSettings.ReceiveBetaUpdates = receiveBetaUpdates;
    SaveUpdateSettings(entry);
  }

  private static void DrawCountdownSettings(UnityModManager.ModEntry entry, ModLocale locale)
  {
    GUILayout.Label(ModLocalization.Get(ModText.Countdown, locale), localizedLabelStyle);
    int currentMode = countdownSettings.CountdownMode == CountdownMode.Slow ? 1 : 0;
    int selectedMode = GUILayout.Toolbar(
      currentMode,
      countdownModeLabels,
      localizedButtonStyle,
      GUILayout.ExpandWidth(false)
    );
    if (selectedMode != currentMode)
    {
      countdownSettings.CountdownMode = selectedMode == 1 ? CountdownMode.Slow : CountdownMode.Enhanced;
      countdownSettingsDirty = true;
      SaveCountdownSettings(entry);
    }

    if (countdownSettings.CountdownMode == CountdownMode.Slow)
    {
      SlowCountdownRange range = countdownSettings.SlowRange;
      int minimum = DrawBpmControl(ModLocalization.Get(ModText.SlowCountdownMinimumBpm, locale), range.MinimumBpm);
      if (minimum != range.MinimumBpm)
      {
        range = range.WithMinimum(minimum);
      }
      int maximum = DrawBpmControl(ModLocalization.Get(ModText.SlowCountdownMaximumBpm, locale), range.MaximumBpm);
      if (maximum != range.MaximumBpm)
      {
        range = range.WithMaximum(maximum);
      }
      if (range != countdownSettings.SlowRange)
      {
        // Saved when the settings window is saved or hidden, not on every slider step.
        countdownSettings.SlowRange = range;
        countdownSettingsDirty = true;
      }
      GUILayout.Label(ModLocalization.Get(ModText.SlowCountdownRangeNote, locale), localizedLabelStyle);
    }
    GUILayout.Label(ModLocalization.Get(ModText.CountdownModeNote, locale), localizedLabelStyle);
  }

  private static int DrawBpmControl(string label, int value)
  {
    GUILayout.BeginHorizontal();
    GUILayout.Label(
      label + ": " + value.ToString(System.Globalization.CultureInfo.InvariantCulture),
      localizedLabelStyle,
      GUILayout.Width(240f)
    );
    int result = Mathf.RoundToInt(
      GUILayout.HorizontalSlider(
        value,
        SlowCountdownRange.LowestBpm,
        SlowCountdownRange.HighestBpm,
        GUILayout.Width(240f)
      )
    );
    if (GUILayout.Button("-", GUILayout.Width(28f)))
    {
      result = value - 1;
    }
    if (GUILayout.Button("+", GUILayout.Width(28f)))
    {
      result = value + 1;
    }
    GUILayout.EndHorizontal();
    return Mathf.Clamp(result, SlowCountdownRange.LowestBpm, SlowCountdownRange.HighestBpm);
  }

  private static void EnsureLocalizedGuiStyles(ModLocale locale)
  {
    if (
      localizedLabelStyle != null
      && localizedToggleStyle != null
      && localizedButtonStyle != null
      && guiLocale == locale
    )
    {
      return;
    }

    guiLocale = locale;
    localizedLabelStyle = new GUIStyle(GUI.skin.label);
    localizedToggleStyle = new GUIStyle(GUI.skin.toggle);
    localizedButtonStyle = new GUIStyle(GUI.skin.button);
    Font localizedFont = ModLocalization.GetLegacyFont(locale);
    if (localizedFont != null)
    {
      localizedLabelStyle.font = localizedFont;
      localizedToggleStyle.font = localizedFont;
      localizedButtonStyle.font = localizedFont;
    }
    countdownModeLabels = new[]
    {
      ModLocalization.Get(ModText.CountdownModeEnhanced, locale),
      ModLocalization.Get(ModText.CountdownModeSlow, locale),
    };
  }

  private static void OnSaveGUI(UnityModManager.ModEntry entry)
  {
    SaveUpdateSettings(entry);
    SaveCountdownSettings(entry);
  }

  private static void SaveCountdownSettings(UnityModManager.ModEntry entry)
  {
    if (!countdownSettingsDirty)
    {
      return;
    }
    try
    {
      countdownSettings?.Save(countdownSettingsPath);
      countdownSettingsDirty = false;
    }
    catch (System.Exception exception)
    {
      entry.Logger.Error("[CountdownSettings] " + exception);
    }
  }

  private static void SaveUpdateSettings(UnityModManager.ModEntry entry)
  {
    try
    {
      updateSettings?.Save(updateSettingsPath);
    }
    catch (System.Exception exception)
    {
      entry.Logger.Error("[UpdateSettings] " + exception);
    }
  }

  private static void Disable(UnityModManager.ModEntry entry)
  {
    ModCompositionRoot.Shutdown();
    if (runtimeHostObject != null)
    {
      Object.Destroy(runtimeHostObject);
      runtimeHostObject = null;
    }
    harmony?.UnpatchAll(entry.Info.Id);
    harmony = null;
    localizedLabelStyle = null;
    localizedToggleStyle = null;
    localizedButtonStyle = null;
    countdownModeLabels = null;
  }
}
