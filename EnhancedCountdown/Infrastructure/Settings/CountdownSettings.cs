using System;
using System.IO;
using EnhancedCountdown.Application.Ports;
using EnhancedCountdown.Domain.Countdown;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace EnhancedCountdown.Infrastructure.Settings;

internal sealed class CountdownSettings : ICountdownPreferences
{
  [JsonConverter(typeof(StringEnumConverter))]
  public CountdownMode CountdownMode { get; set; } = CountdownMode.Enhanced;

  public int SlowCountdownMinimumBpm { get; set; } = SlowCountdownRange.DefaultMinimumBpm;

  public int SlowCountdownMaximumBpm { get; set; } = SlowCountdownRange.DefaultMaximumBpm;

  CountdownMode ICountdownPreferences.Mode => CountdownMode;

  SlowCountdownRange ICountdownPreferences.SlowCountdownRange => SlowRange;

  internal SlowCountdownRange SlowRange
  {
    get => new(SlowCountdownMinimumBpm, SlowCountdownMaximumBpm);
    set
    {
      SlowCountdownMinimumBpm = value.MinimumBpm;
      SlowCountdownMaximumBpm = value.MaximumBpm;
    }
  }

  internal static CountdownSettings Load(string path)
  {
    try
    {
      if (!File.Exists(path))
      {
        return new CountdownSettings();
      }

      CountdownSettings settings =
        JsonConvert.DeserializeObject<CountdownSettings>(File.ReadAllText(path)) ?? new CountdownSettings();
      settings.Normalize();
      return settings;
    }
    catch
    {
      return new CountdownSettings();
    }
  }

  internal void Save(string path)
  {
    Normalize();
    string directory = Path.GetDirectoryName(path);
    if (!string.IsNullOrWhiteSpace(directory))
    {
      Directory.CreateDirectory(directory);
    }
    File.WriteAllText(path, JsonConvert.SerializeObject(this, Formatting.Indented) + Environment.NewLine);
  }

  private void Normalize()
  {
    if (!Enum.IsDefined(typeof(CountdownMode), CountdownMode))
    {
      CountdownMode = CountdownMode.Enhanced;
    }
    SlowRange = SlowRange;
  }
}
