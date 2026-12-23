using System.Globalization;

namespace Captovix;
internal static class VideoExportCommands
{
    private static string Seconds(TimeSpan value)=>value.TotalSeconds.ToString("0.#######",CultureInfo.InvariantCulture);
    internal static List<string> Normalize(string input,string output,string filter,TimeSpan start,TimeSpan sourceDuration,
        TimeSpan duration,VideoMotion motion,int width,int height,double fps,bool keepAudio,long? frames,string? transfer=null){
        var moving=motion.Playback(sourceDuration);
        filter+=$",setpts=(PTS-STARTPTS)/{VideoMotion.Number(motion.Speed)},fps={VideoMotion.Number(fps)}:round=near:eof_action=pass";
        filter+=$",tpad=stop_mode=clone:stop_duration={VideoMotion.Number(motion.Hold.TotalSeconds+1)}";
        filter+=motion.Filter(width,height,fps,moving.TotalSeconds,duration.TotalSeconds);
        filter+=",setsar=1,format=yuv420p";
        var args=new List<string>{"-ss",Seconds(start),"-t",Seconds(sourceDuration),"-i",input,"-filter_threads","1",
            "-vf",filter,"-map","0:v:0","-map_metadata","-1","-c:v","libx264","-preset","fast","-crf","14","-video_track_timescale","90000"};
        // Keep source/frame color signaling; preview appearance must not retag exported pixels.
        if(frames is {} count)args.AddRange(["-frames:v",count.ToString(CultureInfo.InvariantCulture)]);
        else args.AddRange(["-t",Seconds(duration)]);
        if(keepAudio)args.AddRange(["-map","0:a:0?","-c:a","aac","-b:a","256k"]);
        else args.Add("-an");
        args.Add(output);return args;
    }
    internal static string[] Concat(string manifest,string output,TimeSpan duration)=>[
        "-f","concat","-safe","1","-i",manifest,"-map","0:v:0","-c:v","copy","-an",
        "-t",Seconds(duration),"-movflags","+faststart",output];
}

internal static class VideoStudioRenderCommands
{
    internal static string Transition(string kind,double elapsed,double fade,double fps)
    {
        if(kind is not ("cut" or "fade" or "slideleft" or "wipeleft")||!double.IsFinite(elapsed)||elapsed<=0||!double.IsFinite(fade)||fade<=0||!double.IsFinite(fps)||fps<=0)throw new ArgumentException("Chuyển cảnh không hợp lệ.");
        string rate=VideoMotion.Number(fps);
        if(kind=="cut")return $"[0:v]settb=AVTB,setpts=PTS-STARTPTS,fps={rate}[a];[1:v]settb=AVTB,setpts=PTS-STARTPTS,fps={rate}[b];[a][b]concat=n=2:v=1:a=0,format=yuv420p[out]";
        return $"[0:v]settb=AVTB,setpts=PTS-STARTPTS,fps={rate},tpad=stop_mode=clone:stop_duration={VideoMotion.Number(fade)}[a];[1:v]settb=AVTB,setpts=PTS-STARTPTS,fps={rate}[b];[a][b]xfade=transition={kind}:duration={VideoMotion.Number(fade)}:offset={VideoMotion.Number(elapsed)},format=yuv420p[out]";
    }
    internal const string GifGraph="[0:v]fps=15,scale=960:-2:flags=lanczos,split[a][b];[a]palettegen[p];[b][p]paletteuse=dither=sierra2_4a[out]";
    internal static string AlphaFilter(VideoMarkTrack track)
    {
        double fade=Math.Min(track.AnimationSeconds,(track.AnimationLength??track.Length).TotalSeconds/2);
        if(fade<=0||track.Entrance=="none"&&track.Exit=="none")return "format=rgba";
        double origin=(track.Start-track.AnimationOffset).TotalSeconds;string gain="1";
        if(track.Entrance=="fade")gain+=$"*clip((T-{VideoMotion.Number(origin)})/{VideoMotion.Number(fade)},0,1)";
        if(track.Exit=="fade")gain+=$"*clip(({VideoMotion.Number(origin+(track.AnimationLength??track.Length).TotalSeconds)}-T)/{VideoMotion.Number(fade)},0,1)";
        return $"format=rgba,geq=r='r(X,Y)':g='g(X,Y)':b='b(X,Y)':a='alpha(X,Y)*({gain})'";
    }
}
