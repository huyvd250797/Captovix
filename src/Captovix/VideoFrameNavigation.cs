using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace Captovix;

internal static class VideoFrameNavigation
{
    internal static async Task<TimeSpan[]> ReadAsync(string path, TimeSpan from, TimeSpan to, CancellationToken token)
    {
        var start = new ProcessStartInfo(VideoProbe.Executable ?? throw new IOException("Thiếu FFprobe."))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        string interval = FormattableString.Invariant($"{Math.Max(0, from.TotalSeconds):0.######}%{to.TotalSeconds:0.######}");
        foreach (string argument in new[] { "-v", "error", "-select_streams", "v:0", "-read_intervals", interval,
            "-show_entries", "frame=best_effort_timestamp_time:stream=start_time", "-of", "json", path })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("Không mở được FFprobe.");
        using var kill = token.Register(() => { try { if (!process.HasExited) process.Kill(true); } catch (InvalidOperationException) { } catch(System.ComponentModel.Win32Exception){} });
        var output = process.StandardOutput.ReadToEndAsync(token);
        var error = process.StandardError.ReadToEndAsync(token);
        try{await process.WaitForExitAsync(token);}
        catch(OperationCanceledException){
            try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            using var drain=new CancellationTokenSource(TimeSpan.FromSeconds(2));
            try{await process.WaitForExitAsync(drain.Token);}catch(OperationCanceledException){}
            try{await Task.WhenAll(output,error);}catch(OperationCanceledException){}
            throw;
        }
        if (process.ExitCode != 0) throw new IOException(await error);
        await error;
        using var json = JsonDocument.Parse(await output);
        var root = json.RootElement;
        double origin = root.TryGetProperty("streams", out var streams) && streams.GetArrayLength() > 0
            ? ReadSeconds(streams[0], "start_time") ?? 0 : 0;
        if (!root.TryGetProperty("frames", out var frames)) return [];
        return frames.EnumerateArray().Select(frame => ReadSeconds(frame, "best_effort_timestamp_time"))
            .Where(value => value.HasValue && value.Value >= origin)
            .Select(value => TimeSpan.FromSeconds(value!.Value - origin)).Distinct().Order().ToArray();
    }

    private static double? ReadSeconds(JsonElement item, string key) =>
        item.TryGetProperty(key, out var value) && double.TryParse(value.GetString(), NumberStyles.Float,
            CultureInfo.InvariantCulture, out double seconds) && double.IsFinite(seconds) ? seconds : null;

    internal static TimeSpan? Neighbor(TimeSpan[] frames, TimeSpan at, TimeSpan start, TimeSpan end, int direction)
    {
        int index = Array.BinarySearch(frames, at);
        index = index >= 0 ? index + direction : ~index + (direction < 0 ? -1 : 0);
        if ((uint)index >= frames.Length || frames[index] < start || frames[index] >= end) return null;
        return frames[index];
    }
}
