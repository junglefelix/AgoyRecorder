using AgoyRecorder.Core.Settings;

namespace AgoyRecorder.Core.Recording;

public enum QualityPreset { SmallFile, Balanced, HighQuality }

/// <summary>The ready-made choices. Each sets several values, which can then be changed one by one.</summary>
public static class QualityPresets
{
    public sealed record Values(int Fps, int AudioBitrateKbps, EncodingSpeed Speed, int MaxHeight);

    public static Values For(QualityPreset preset) => preset switch
    {
        QualityPreset.SmallFile => new(5, 96, EncodingSpeed.Normal, 0),
        QualityPreset.HighQuality => new(30, 192, EncodingSpeed.Normal, 0),
        _ => new(10, 160, EncodingSpeed.Normal, 0)
    };

    /// <summary>The quality level a preset means for an encoder; their scales differ.</summary>
    public static int Quality(VideoEncoder encoder, QualityPreset preset)
    {
        // Steps of about the same visible size on each scale.
        double step = encoder.HighestQuality / 51.0;
        int offset = preset switch { QualityPreset.SmallFile => 5, QualityPreset.HighQuality => -4, _ => 0 };
        return Math.Clamp(encoder.UsualQuality + (int)Math.Round(offset * step),
            encoder.LowestQuality, encoder.HighestQuality);
    }

    public static void Apply(AppSettings settings, QualityPreset preset)
    {
        var values = For(preset);
        settings.Preset = preset;
        settings.Fps = values.Fps;
        settings.AudioBitrateKbps = values.AudioBitrateKbps;
        settings.Speed = values.Speed;
        settings.MaxHeight = values.MaxHeight;
        settings.Quality = null;
    }

    /// <summary>Whether everything the preset sets is still as it set it.</summary>
    public static bool IsAsPreset(AppSettings settings) =>
        settings.Quality == null &&
        For(settings.Preset) == new Values(settings.Fps, settings.AudioBitrateKbps, settings.Speed, settings.MaxHeight);
}
