using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace Captovix;

internal static class VideoFfmpegRunner
{
    internal static async Task RunAsync(string executable,IReadOnlyList<string> arguments,TimeSpan duration,
        Action<double> progress,CancellationToken cancellation,string errorMessage,string? workingDirectory=null,Action<double>? encoderSpeed=null)
    {
        cancellation.ThrowIfCancellationRequested();
        var settings=new ProcessStartInfo(executable){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        if(workingDirectory!=null)settings.WorkingDirectory=workingDirectory;
        foreach(var argument in new[]{"-nostdin","-hide_banner","-loglevel","error","-progress","pipe:1"}.Concat(arguments))
            settings.ArgumentList.Add(argument);
        using var process=Process.Start(settings)??throw new IOException("Không khởi động được FFmpeg.");
        using var registration=cancellation.Register(()=>{
            try{if(!process.HasExited)process.Kill(entireProcessTree:true);}
            catch(Exception error) when(error is InvalidOperationException or System.ComponentModel.Win32Exception){App.Log(error);}
        });
        var errors=process.StandardError.ReadToEndAsync();
        while(await process.StandardOutput.ReadLineAsync() is {} line){
            if(encoderSpeed!=null&&line.StartsWith("speed=",StringComparison.Ordinal)&&line.EndsWith('x')&&
                double.TryParse(line.AsSpan(6,line.Length-7),NumberStyles.Float,CultureInfo.InvariantCulture,out double rate)&&
                double.IsFinite(rate)&&rate>0)encoderSpeed(rate);
            if(line.StartsWith("out_time_us=",StringComparison.Ordinal)
                &&long.TryParse(line.AsSpan(12),NumberStyles.Integer,CultureInfo.InvariantCulture,out long time))
                progress(Math.Clamp(time/(duration.TotalSeconds*1_000_000),0,1));
        }
        await process.WaitForExitAsync();
        cancellation.ThrowIfCancellationRequested();
        if(process.ExitCode!=0){
            string details=(await errors).Trim();App.Log(new IOException(details));
            throw new IOException(errorMessage+" "+(details.Length>1500?details[^1500..]:details));
        }
        await errors;
    }
}
