using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace Captovix;

internal static class VideoSmartExport
{
    private sealed record StreamInfo(string Signature, bool VideoOnly, bool NoReordering, TimeSpan Duration, double Fps);

    internal static async Task<bool> TryStreamCopyAsync(VideoProject project, string destination, VideoRange[] clips,
        IProgress<double> progress, CancellationToken token)
    {
        var executable = VideoTrimExport.FindFfmpeg();
        if (executable == null || VideoProbe.Executable == null || !VideoExportIdentity.HasUnmodifiedPicture(project, clips))
            return false;
        token.ThrowIfCancellationRequested();
        bool remixAudio = VideoAudioPlan.NeedsMix(project);
        if (remixAudio && !VideoExportIdentity.CoversWholeSource(project, clips)) return false;
        var expected = TimeSpan.FromTicks(clips.Sum(clip => clip.Duration.Ticks));
        var sources = clips.Select(clip => project.Input(clip.SourceIndex)).ToArray();
        bool concat = clips.Length > 1 && !remixAudio;
        if (sources.Any(source => Path.GetExtension(source.Path).Equals(".mp4", StringComparison.OrdinalIgnoreCase) == false) ||
            concat && clips.Where((clip, index) => clip.Start != TimeSpan.Zero || clip.End != sources[index].Duration).Any())
            return false;

        string? work = null;
        try
        {
            using var probe = CancellationTokenSource.CreateLinkedTokenSource(token);
            probe.CancelAfter(TimeSpan.FromSeconds(18));
            var stream = await InspectAsync(sources[0].Path, probe.Token);
            if (stream == null) return false;
            for (int i = 1; i < sources.Length; i++)
            {
                var other = await InspectAsync(sources[i].Path, probe.Token);
                if (other?.Signature != stream.Signature || !SameDuration(other.Duration, clips[i].Duration, other.Fps))
                    return false;
            }
            if (concat)
            {
                if (!SameDuration(stream.Duration, clips[0].Duration, stream.Fps)) return false;
                foreach (var source in sources.Distinct())
                    if (!await StartsAtKeyframeAsync(source.Path, TimeSpan.Zero, probe.Token)) return false;
            }
            else if (!remixAudio)
            {
                var clip = clips[0];
                // Stream copy is conservative for partial cuts. Audio packets and reordered frames
                // can cross the boundary even when the video starts on a keyframe.
                if (!stream.VideoOnly || !stream.NoReordering ||
                    !await StartsAtKeyframeAsync(sources[0].Path, clip.Start, probe.Token) ||
                    clip.End != sources[0].Duration && !await StartsAtKeyframeAsync(sources[0].Path, clip.End, probe.Token))
                    return false;
            }

            work = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(destination))!, ".captovix-stream-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            string output = Path.Combine(work, "output.mp4");
            List<string> args = [];
            if (remixAudio)
            {
                if (!SameDuration(stream.Duration, expected, stream.Fps)) return false;
                var mix = await Task.Run(() => VideoAudioRender.RenderAsync(project, work, false, token), token);
                var offset = TimeSpan.Zero;
                foreach (var candidate in project.Clips)
                {
                    if (candidate == clips[0]) break;
                    offset += candidate.Duration;
                }
                args.AddRange(["-i", sources[0].Path, "-ss", Seconds(offset), "-i", mix.Path, "-t", Seconds(expected),
                    "-map", "0:v:0", "-map", "1:a:0", "-c:v", "copy", "-c:a", "aac", "-b:a", "256k"]);
            }
            else if (concat)
            {
                if (sources.Any(source => source.Path.Contains('\n') || source.Path.Contains('\r'))) return false;
                var manifest = Path.Combine(work, "concat.txt");
                await File.WriteAllLinesAsync(manifest, sources.Select(source => "file '" +
                    Path.GetFullPath(source.Path).Replace('\\', '/').Replace("'", "'\\''") + "'"), token);
                args.AddRange(["-f", "concat", "-safe", "0", "-i", manifest]);
            }
            else args.AddRange(["-ss", Seconds(clips[0].Start), "-i", sources[0].Path, "-t", Seconds(expected)]);
            if (!remixAudio) args.AddRange(["-map", "0:v:0", "-map", "0:a?", "-c", "copy"]);
            args.AddRange(["-movflags", "+faststart", output]);
            // Leave progress headroom until the fast path is validated and committed.
            await VideoFfmpegRunner.RunAsync(executable, args, expected, value => progress.Report(value * 18), token,
                "Không thể sao chép luồng.");
            RecordingContainer.Verify(output);
            var result = await VideoProbe.ReadAsync(output, token);
            if (!SameDuration(result.Duration, expected, stream.Fps)) return false;
            token.ThrowIfCancellationRequested();
            File.Move(output, destination, true);
            progress.Report(100);
            return true;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return false; }
        catch (Exception error) when (error is IOException or InvalidDataException or JsonException or KeyNotFoundException)
        {
            App.Log(error);
            return false;
        }
        finally
        {
            if (work != null)
                try { Directory.Delete(work, true); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { App.Log(error); }
        }
    }

    private static bool SameDuration(TimeSpan actual, TimeSpan expected, double fps) =>
        (actual - expected).Duration().TotalSeconds <= Math.Max(.025, 1 / fps);

    private static string Seconds(TimeSpan time) => time.TotalSeconds.ToString("0.######", CultureInfo.InvariantCulture);

    private static async Task<StreamInfo?> InspectAsync(string path, CancellationToken token)
    {
        using var json = await ProbeAsync(path, ["-show_streams", "-show_data_hash", "sha256"], token);
        var streams = json.RootElement.GetProperty("streams").EnumerateArray().ToArray();
        if (streams.Length is < 1 or > 2 || Field(streams[0], "codec_name") != "h264" ||
            Field(streams[0], "codec_type") != "video" || streams.Length == 2 &&
            (Field(streams[1], "codec_type") != "audio" || Field(streams[1], "codec_name") != "aac"))
            return null;
        if (streams.Any(item => Field(item, "extradata_hash") == "" || !TryNumber(item, "start_time", out var start) || Math.Abs(start) > .001))
            return null;
        if (!TryNumber(streams[0], "duration", out var duration) || duration <= 0) return null;
        if (streams.Length == 2 && (!TryNumber(streams[1], "duration", out var audio) || Math.Abs(audio - duration) > .025)) return null;
        string[] fields = ["codec_name", "profile", "extradata_hash", "time_base", "avg_frame_rate", "width", "height",
            "pix_fmt", "sample_aspect_ratio", "sample_rate", "channels", "channel_layout", "color_range",
            "color_space", "color_transfer", "color_primaries", "side_data_list"];
        string signature = string.Join("|", streams.SelectMany(item => fields.Select(field => Field(item, field))));
        var frameRate = Field(streams[0], "avg_frame_rate").Split('/');
        double fps = frameRate.Length == 2 && double.TryParse(frameRate[0], CultureInfo.InvariantCulture, out var numerator)
            && double.TryParse(frameRate[1], CultureInfo.InvariantCulture, out var denominator) && denominator > 0 && numerator > 0
            ? numerator / denominator : 30;
        return new(signature, streams.Length == 1, Field(streams[0], "has_b_frames") == "0", TimeSpan.FromSeconds(duration), fps);
    }

    private static async Task<bool> StartsAtKeyframeAsync(string path, TimeSpan at, CancellationToken token)
    {
        using var json = await ProbeAsync(path, ["-select_streams", "v:0", "-read_intervals", Seconds(at) + "%+#1",
            "-show_entries", "packet=pts_time,dts_time,flags"], token);
        if (!json.RootElement.TryGetProperty("packets", out var packets) || packets.GetArrayLength() != 1) return false;
        var packet = packets[0];
        return Field(packet, "flags").StartsWith("K", StringComparison.Ordinal) &&
            TryNumber(packet, "pts_time", out var pts) && Math.Abs(pts - at.TotalSeconds) <= .000002;
    }

    private static string Field(JsonElement item, string name) => item.TryGetProperty(name, out var value) ? value.ToString() : "";
    private static bool TryNumber(JsonElement item, string name, out double value) =>
        double.TryParse(Field(item, name), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    private static async Task<JsonDocument> ProbeAsync(string path, string[] args, CancellationToken token)
    {
        var settings = new ProcessStartInfo(VideoProbe.Executable!) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[] { "-v", "error" }.Concat(args).Concat(["-of", "json", path]))
            settings.ArgumentList.Add(argument);
        using var process = Process.Start(settings) ?? throw new IOException("Không mở được FFprobe.");
        using var kill = token.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(true); }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { App.Log(error); }
        });
        var output = process.StandardOutput.ReadToEndAsync(token);
        var errorOutput = process.StandardError.ReadToEndAsync(token);
        await process.WaitForExitAsync(token);
        var errorText = await errorOutput;
        if (process.ExitCode != 0) throw new IOException(errorText);
        return JsonDocument.Parse(await output);
    }
}
