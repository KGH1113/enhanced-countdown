using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace EnhancedCountdown.Presentation;

internal enum ModLocale
{
  English,
  Korean,
  ChineseSimplified,
  ChineseTraditional,
}

internal enum ModText
{
  Updates,
  ReceiveBetaUpdates,
  BetaWarning,
  ClickBpm,
  Volume,
  TimeSignature,
  Countdown,
  CountdownModeEnhanced,
  CountdownModeSlow,
  CountdownModeNote,
  SlowCountdownMinimumBpm,
  SlowCountdownMaximumBpm,
  SlowCountdownRangeNote,
}

internal static class ModLocalization
{
  internal static ModLocale CurrentLocale
  {
    get
    {
      try
      {
        RDString.Setup();
        return FromSystemLanguage(RDString.language);
      }
      catch
      {
        return ModLocale.English;
      }
    }
  }

  internal static string Get(ModText text, ModLocale locale)
  {
    return locale switch
    {
      ModLocale.Korean => GetKorean(text),
      ModLocale.ChineseSimplified => GetChineseSimplified(text),
      ModLocale.ChineseTraditional => GetChineseTraditional(text),
      _ => GetEnglish(text),
    };
  }

  internal static Font GetLegacyFont(ModLocale locale)
  {
    SystemLanguage? language = GetCjkSystemLanguage(locale);
    return language.HasValue ? RDString.GetFontDataForLanguage(language.Value).font : null;
  }

  internal static void ApplyTmpFontFallback(TMP_Text text, ModLocale locale)
  {
    SystemLanguage? language = GetCjkSystemLanguage(locale);
    if (text == null || !language.HasValue)
    {
      return;
    }

    FontData fontData = RDString.GetFontDataForLanguage(language.Value);
    TMP_FontAsset baseFont = text.font;
    TMP_FontAsset localizedFont = fontData.fontTMP;
    if (baseFont == null || localizedFont == null || baseFont == localizedFont)
    {
      return;
    }

    List<TMP_FontAsset> fallbackFonts = baseFont.fallbackFontAssetTable;
    if (fallbackFonts == null)
    {
      fallbackFonts = new List<TMP_FontAsset>();
      baseFont.fallbackFontAssetTable = fallbackFonts;
    }
    if (!fallbackFonts.Contains(localizedFont))
    {
      fallbackFonts.Add(localizedFont);
    }
  }

  private static ModLocale FromSystemLanguage(SystemLanguage language)
  {
    return language switch
    {
      SystemLanguage.Korean => ModLocale.Korean,
      SystemLanguage.Chinese => ModLocale.ChineseSimplified,
      SystemLanguage.ChineseSimplified => ModLocale.ChineseSimplified,
      SystemLanguage.ChineseTraditional => ModLocale.ChineseTraditional,
      _ => ModLocale.English,
    };
  }

  private static SystemLanguage? GetCjkSystemLanguage(ModLocale locale)
  {
    return locale switch
    {
      ModLocale.Korean => SystemLanguage.Korean,
      ModLocale.ChineseSimplified => SystemLanguage.ChineseSimplified,
      ModLocale.ChineseTraditional => SystemLanguage.ChineseTraditional,
      _ => null,
    };
  }

  private static string GetEnglish(ModText text)
  {
    return text switch
    {
      ModText.Updates => "Updates",
      ModText.ReceiveBetaUpdates => "Receive beta updates",
      ModText.BetaWarning => "Beta builds may be unstable. Changes apply on the next game launch.",
      ModText.ClickBpm => "CLICK BPM",
      ModText.Volume => "VOLUME",
      ModText.TimeSignature => "TIME SIGNATURE",
      ModText.Countdown => "Countdown for playtests started from a middle tile",
      ModText.CountdownModeEnhanced => "Enhanced (freeze and metronome)",
      ModText.CountdownModeSlow => "Slow (slowed native countdown)",
      ModText.CountdownModeNote => "Changes apply from the next playtest start.",
      ModText.SlowCountdownMinimumBpm => "Minimum count-in BPM",
      ModText.SlowCountdownMaximumBpm => "Maximum count-in BPM",
      ModText.SlowCountdownRangeNote =>
        "The native count-in tempo is halved or doubled until it falls within this range. "
          + "Charts already within it use the native countdown.",
      _ => string.Empty,
    };
  }

  private static string GetKorean(ModText text)
  {
    return text switch
    {
      ModText.Updates => "업데이트",
      ModText.ReceiveBetaUpdates => "베타 업데이트 받기",
      ModText.BetaWarning => "베타 빌드는 불안정할 수 있습니다. 변경 사항은 다음 게임 실행 시 적용됩니다.",
      ModText.ClickBpm => "클릭 BPM",
      ModText.Volume => "음량",
      ModText.TimeSignature => "박자표",
      ModText.Countdown => "중간 타일에서 시작하는 테스트 플레이의 카운트다운",
      ModText.CountdownModeEnhanced => "향상 (정지 및 메트로놈)",
      ModText.CountdownModeSlow => "느리게 (느려진 기본 카운트다운)",
      ModText.CountdownModeNote => "변경 사항은 다음 테스트 플레이 시작부터 적용됩니다.",
      ModText.SlowCountdownMinimumBpm => "최소 카운트인 BPM",
      ModText.SlowCountdownMaximumBpm => "최대 카운트인 BPM",
      ModText.SlowCountdownRangeNote => "기본 카운트인 템포가 이 범위에 들어올 때까지 절반 또는 두 배로 조정됩니다. "
        + "이미 범위 안에 있는 차트는 기본 카운트다운을 사용합니다.",
      _ => string.Empty,
    };
  }

  private static string GetChineseSimplified(ModText text)
  {
    return text switch
    {
      ModText.Updates => "更新",
      ModText.ReceiveBetaUpdates => "接收测试版更新",
      ModText.BetaWarning => "测试版可能不稳定。更改将在下次启动游戏时生效。",
      ModText.ClickBpm => "节拍 BPM",
      ModText.Volume => "音量",
      ModText.TimeSignature => "拍号",
      ModText.Countdown => "从中间方块开始试玩时的倒计时",
      ModText.CountdownModeEnhanced => "增强（冻结与节拍器）",
      ModText.CountdownModeSlow => "慢速（放慢原版倒计时）",
      ModText.CountdownModeNote => "更改将从下次开始试玩时生效。",
      ModText.SlowCountdownMinimumBpm => "预备拍最低 BPM",
      ModText.SlowCountdownMaximumBpm => "预备拍最高 BPM",
      ModText.SlowCountdownRangeNote =>
        "原版预备拍速度会减半或加倍，直到落在此范围内。已在范围内的谱面使用原版倒计时。",
      _ => string.Empty,
    };
  }

  private static string GetChineseTraditional(ModText text)
  {
    return text switch
    {
      ModText.Updates => "更新",
      ModText.ReceiveBetaUpdates => "接收測試版更新",
      ModText.BetaWarning => "測試版可能不穩定。變更將在下次啟動遊戲時生效。",
      ModText.ClickBpm => "節拍 BPM",
      ModText.Volume => "音量",
      ModText.TimeSignature => "拍號",
      ModText.Countdown => "從中間方塊開始試玩時的倒數",
      ModText.CountdownModeEnhanced => "增強（凍結與節拍器）",
      ModText.CountdownModeSlow => "慢速（放慢原版倒數）",
      ModText.CountdownModeNote => "變更將從下次開始試玩時生效。",
      ModText.SlowCountdownMinimumBpm => "預備拍最低 BPM",
      ModText.SlowCountdownMaximumBpm => "預備拍最高 BPM",
      ModText.SlowCountdownRangeNote => "原版預備拍速度會減半或加倍，直到落在此範圍內。已在範圍內的譜面使用原版倒數。",
      _ => string.Empty,
    };
  }
}
