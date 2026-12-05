using System.Globalization;
using AgoyRecorder.Core.Recording;

namespace AgoyRecorder.Core.FFmpeg;

static class FFmpegArguments
{
    /// <param name="audioPipe">Pipe that delivers the mixed sound as 48 kHz stereo 32 bit float.</param>
    /// <param name="startMicroseconds">Wall clock time, since 1970, at which the sound starts.</param>
    public static IReadOnlyList<string> Build(RecordingRequest request, string audioPipe, long startMicroseconds)
    {
        int fps = request.Fps;
        // Video starts at the same zero as the sound (the first picture is held until the next one
        // arrives), and H.264 needs even dimensions.
        string tail = $"fps={fps}:start_time=0,crop=trunc(iw/2)*2:trunc(ih/2)*2:0:0,format=nv12[v]";

        // Do not add "-stats_period": FFmpeg looks for the quit request only once per period.
        // Nor "-shortest": it holds back up to 10 s of video while recording.
        var arguments = new List<string> { "-hide_banner", "-n" };
        if (request.Video is WebcamVideo) arguments.Add("-copyts");
        arguments.AddRange(["-probesize", "32", "-analyzeduration", "0",
            "-f", "f32le", "-ar", "48000", "-ac", "2", "-i", audioPipe]);

        string filter;
        switch (request.Video)
        {
            case MonitorVideo screen:
                // Screen frames are stamped relative to the first one; move that one to its real
                // time on the sound's timeline.
                string align = string.Create(CultureInfo.InvariantCulture,
                    $"setpts='PTS-STARTPTS+if(eq(N,0),st(0,(RTCTIME-{startMicroseconds})/(TB*1000000)),ld(0))'");
                // dup_frames keeps frames coming while the screen is still.
                filter = $"gfxcapture=hmonitor={(ulong)screen.Monitor.Handle}:max_framerate={fps}:dup_frames=1," +
                         $"{align},hwdownload,format=bgra,{tail}";
                break;

            case WebcamVideo camera:
                // Camera frames are stamped with the wall clock as they arrive, which is a little
                // after the moment they show.
                arguments.AddRange(["-use_wallclock_as_timestamps", "1", "-f", "dshow", "-rtbufsize", "256M",
                    "-i", "video=" + camera.Name]);
                double zero = startMicroseconds / 1e6 + request.WebcamDelayMs / 1000.0;
                string shift = string.Create(CultureInfo.InvariantCulture, $"setpts='(PTS*TB-{zero:F6})/TB'");
                filter = $"[1:v]{shift},{tail}";
                break;

            default:
                throw new NotSupportedException("unknown video source");
        }

        arguments.AddRange(["-filter_complex", filter, "-map", "[v]", "-map", "0:a"]);

        string quality = request.Quality.ToString(CultureInfo.InvariantCulture);
        arguments.AddRange(request.Encoder switch
        {
            VideoEncoder.H264Qsv => ["-c:v", "h264_qsv", "-global_quality", quality],
            // Without these the encoder holds back several seconds of video at low frame rates.
            VideoEncoder.X264 => ["-c:v", "libx264", "-preset", "veryfast", "-crf", quality,
                "-x264-params", "sliced-threads=1:rc-lookahead=0:sync-lookahead=0"],
            _ => throw new NotSupportedException("unknown encoder")
        });

        arguments.AddRange(["-c:a", "aac", "-b:a", request.AudioBitrateKbps.ToString(CultureInfo.InvariantCulture) + "k",
            // Without this a quiet screen recording stays in memory for minutes, and is lost
            // entirely if FFmpeg or the computer dies.
            "-flush_packets", "1",
            request.OutputPath]);
        return arguments;
    }
}
