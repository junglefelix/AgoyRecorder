namespace AgoyRecorder.Core.Recording;

/// <summary>Where the compressing should be done.</summary>
public enum EncoderPreference
{
    /// <summary>On a graphics chip if one can, otherwise on the processor.</summary>
    Automatic,
    Graphics,
    Processor
}

/// <param name="Encoder">The one to use, or null if there is none.</param>
/// <param name="Note">Something worth knowing about the choice.</param>
/// <param name="Error">Why there is no encoder.</param>
public sealed record EncoderSelection(VideoEncoder? Encoder, string? Note, string? Error)
{
    /// <param name="works">Whether an encoder works on this computer.</param>
    public static EncoderSelection Choose(VideoCodec codec, EncoderPreference preference, Func<VideoEncoder, bool> works)
    {
        var known = VideoEncoders.All.Where(e => e.Codec == codec).ToList();
        string name = VideoEncoders.CodecName(codec);

        if (preference != EncoderPreference.Processor && known.Where(e => e.IsGraphics).FirstOrDefault(works) is { } chip)
            return new(chip, null, null);

        if (known.Where(e => !e.IsGraphics).FirstOrDefault(works) is { } processor)
        {
            // Plain H.264 is cheap enough on the processor that nothing needs saying.
            bool worthSaying = preference == EncoderPreference.Graphics ||
                               preference == EncoderPreference.Automatic && codec != VideoCodec.H264;
            return new(processor,
                worthSaying ? $"No graphics chip here can encode {name}, so the processor does, which keeps it much busier." : null,
                null);
        }

        return new(null, null, $"This computer cannot encode {name} with this FFmpeg. Choose another codec in the settings.");
    }
}
