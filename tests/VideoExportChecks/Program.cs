using Captovix;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

int checks=0;
void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);checks++;}
string ffmpeg=VideoTrimExport.FindFfmpeg()!;
string root=Path.Combine(Path.GetTempPath(),"cvx-export-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
TimeSpan S(double seconds)=>TimeSpan.FromSeconds(seconds);
byte[] Run(IEnumerable<string> args){
    var info=new ProcessStartInfo(ffmpeg){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true,WorkingDirectory=root};
    foreach(var arg in new[]{"-nostdin","-hide_banner","-loglevel","error"}.Concat(args))info.ArgumentList.Add(arg);
    using var process=Process.Start(info)!;var error=process.StandardError.ReadToEndAsync();
    using var output=new MemoryStream();process.StandardOutput.BaseStream.CopyTo(output);process.WaitForExit();
    if(process.ExitCode!=0)throw new Exception(error.GetAwaiter().GetResult());return output.ToArray();
}
try{
    // Real frame/audio data; edit order blue -> red -> green, with a speed change and hold.
    string input=Path.Combine(root,"nguon co khoang trang.mp4");
    Run(["-f","lavfi","-i","color=red:s=160x90:r=30:d=1","-f","lavfi","-i","sine=frequency=440:sample_rate=48000:duration=1",
        "-f","lavfi","-i","color=green:s=160x90:r=30:d=1","-f","lavfi","-i","sine=frequency=880:sample_rate=48000:duration=1",
        "-f","lavfi","-i","color=blue:s=160x90:r=30:d=1","-f","lavfi","-i","sine=frequency=1320:sample_rate=48000:duration=1",
        "-filter_complex_threads","1","-filter_complex","[0:v][1:a][2:v][3:a][4:v][5:a]concat=n=3:v=1:a=1[v][a]",
        "-map","[v]","-map","[a]","-threads","1","-c:v","libx264","-c:a","aac",input]);
    var clips=new[]{new VideoRange(S(2),S(3)){Number=3},new VideoRange(S(.2),S(.8)){Number=1},new VideoRange(S(1),S(1.7)){Number=2,Motion=new(){Speed=2,Hold=S(.2)}}};
    var project=new VideoProject(VideoProject.CurrentVersion,input,VideoSourceIdentity.Read(input),S(3),clips,S(0),0);
    var quickTimeline=new VideoTimeline(project with{Clips=[new(S(0),S(3)){Number=1}],Position=S(0),SelectedClip=0,NextClipNumber=2});
    Check(quickTimeline.TrimRange(S(.25),S(2.5),S(.03))&&quickTimeline.Project.Duration==S(2.25),"Quick trim applies both endpoints in one transaction");
    Check(quickTimeline.Undo()&&quickTimeline.Project.Duration==S(3)&&quickTimeline.Redo()&&quickTimeline.Project.Duration==S(2.25),"Quick trim shares Studio undo/redo");
    Check(!quickTimeline.TrimRange(S(0),S(2.5),S(.03)),"Quick trim rejects range outside selected source");
    TimeSpan offset=S(0);
    for(int i=0;i<clips.Length;i++){
        var clip=clips[i];long frames=VideoExportTiming.Frames(offset,clip.Duration,30);
        Run(VideoExportCommands.Normalize(input,$"part-{i}.mp4",VideoCanvasGeometry.Create(VideoCanvasLayout.Default,VideoClipLayout.Default,160,90,160,90).Filter(160,90,"#000000"),clip.Start,clip.SourceDuration,clip.Duration,clip.Timing,160,90,30,false,frames));offset+=clip.Duration;
    }
    string manifest=Path.Combine(root,"concat.txt");File.WriteAllLines(manifest,Enumerable.Range(0,3).Select(i=>$"file 'part-{i}.mp4'"));
    string picture=Path.Combine(root,"picture.mp4");Run(VideoExportCommands.Concat(manifest,picture,offset));
    Check(VideoCanvasGeometry.Create(VideoCanvasLayout.Default,VideoClipLayout.Default,1920,1080,1920,1080).Filter(1920,1080,"#000000")=="null","1080p identity canvas skips scale and chroma resampling");
    var splitIdentity=project with{Clips=[new(S(0),S(1)),new(S(1),S(2)),new(S(2),S(3))]};
    Check(VideoExportIdentity.CanCopy(splitIdentity,splitIdentity.Clips),"Contiguous Split without content changes uses original bytes");
    Check(!VideoExportIdentity.CanCopy(project,clips),"Reordered trimmed motion timeline must render");
    Check(!VideoExportIdentity.CanCopy(splitIdentity,[new(S(.1),S(3))]),"Trim cannot use whole-file copy");
    string identical=Path.Combine(root,"identical.mp4");await VideoExportIdentity.CopyAsync(input,identical,CancellationToken.None);
    Check(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(input)).SequenceEqual(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(identical))),"Production passthrough is byte-exact, preserving video and sound");
    Check(VideoCanvasGeometry.Create(new(VideoAspect.Landscape),new(Right:.5),3840,1080,1920,1080).Filter(1920,1080,"#000000")!="null","A cropped half-width source must still crop");
    var fine=new byte[1920*1080*3];for(int y=0;y<1080;y++)for(int x=0;x<1920;x++){byte shade=(byte)((x%17<2||y%29<2||((x/7+y/13)%11==0&&x%7<3))?25:235);int pos=(y*1920+x)*3;fine[pos]=fine[pos+1]=fine[pos+2]=shade;}
    string detail=Path.Combine(root,"detail.rgb");File.WriteAllBytes(detail,fine);
    Run(["-f","rawvideo","-pixel_format","rgb24","-video_size","1920x1080","-framerate","1","-i",detail,"-frames:v","1","-pix_fmt","yuv420p","-c:v","libx264","-crf","0","detail.mp4"]);
    Run(VideoExportCommands.Normalize("detail.mp4","detail-export.mp4",VideoCanvasGeometry.Create(VideoCanvasLayout.Default,VideoClipLayout.Default,1920,1080,1920,1080).Filter(1920,1080,"#000000"),S(0),S(1),S(1),VideoMotion.Default,1920,1080,1,false,1));
    var before=Run(["-i","detail.mp4","-frames:v","1","-pix_fmt","yuv420p","-f","rawvideo","pipe:1"]);var after=Run(["-i","detail-export.mp4","-frames:v","1","-pix_fmt","yuv420p","-f","rawvideo","pipe:1"]);
    double lumaError=0;for(int i=0;i<1920*1080;i++)lumaError+=Math.Abs(before[i]-after[i]);lumaError/=1920*1080;
    Check(lumaError<1.5,"1080p fine UI-line fixture luma MAE below1.5: "+lumaError.ToString("0.000"));
    var preview=await VideoPreviewFrames.ReadAsync(Path.Combine(root,"detail.mp4"),S(0),3840,2160,CancellationToken.None);
    Check(System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(preview.AsSpan(16,4))==1920&&System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(preview.AsSpan(20,4))==1080,"Paused preview keeps true1080p PNG dimensions");
    var mix=await VideoAudioRender.RenderAsync(project,root,false,CancellationToken.None);
    string final=Path.Combine(root,"result.mp4");
    Run(["-i",picture,"-i",mix.Path,"-t",offset.TotalSeconds.ToString(CultureInfo.InvariantCulture),"-map","0:v:0","-map","1:a:0","-c:v","copy","-c:a","aac",final]);
    var probe=await VideoProbe.ReadAsync(final,CancellationToken.None);Check(probe.Width==160&&probe.Height==90&&Math.Abs(probe.Duration.TotalSeconds-offset.TotalSeconds)<.07,"Export verified without Windows player or MediaClip");
    RecordingContainer.Verify(final);Check(File.Exists(final),"Produces a complete MP4 after split/reorder/speed/hold");
    foreach(var sample in new[]{(At:.4,Color:2),(At:1.3,Color:0),(At:1.8,Color:1),(At:2.05,Color:1)}){
        var rgb=Run(["-ss",sample.At.ToString(CultureInfo.InvariantCulture),"-i",final,"-frames:v","1","-vf","scale=1:1","-pix_fmt","rgb24","-f","rawvideo","pipe:1"]);
        Check(rgb.Length==3&&rgb[sample.Color]>70&&rgb[sample.Color]>rgb[(sample.Color+1)%3]*2,"Correct edited color at "+sample.At);
    }
    var pcm=Run(["-i",final,"-vn","-ac","1","-ar","48000","-f","s16le","pipe:1"]);
    double Frequency(double start,double end){var values=MemoryMarshal.Cast<byte,short>(pcm);int crossings=0;for(int i=(int)(start*48000)+1;i<(int)(end*48000);i++)if(values[i-1]<0&&values[i]>=0)crossings++;return crossings/(end-start);}
    Check(Math.Abs(Frequency(.3,.5)-1320)<30,"Audio follows blue clip after reorder");
    Check(Math.Abs(Frequency(1.2,1.4)-440)<30,"Audio follows trimmed red clip");
    Check(Math.Abs(Frequency(1.68,1.85)-880)<40,"Speed change retains audio pitch");
    var holdSamples=MemoryMarshal.Cast<byte,short>(pcm).Slice((int)(2.06*48000),(int)(.05*48000)).ToArray();
    Check(holdSamples.Max(sample=>Math.Abs((int)sample))<100,"Frozen tail does not repeat source audio");
    Check(pcm.Length/2/48000d>=offset.TotalSeconds-.04&&pcm.Length/2/48000d<offset.TotalSeconds+.06,"Output audio duration matches edited timeline");
    long accumulated=0;TimeSpan time=S(0);for(int i=0;i<1000;i++){var length=S(.043);accumulated+=VideoExportTiming.Frames(time,length,29.97);time+=length;}
    Check(accumulated==VideoExportTiming.FrameAt(time,29.97),"1000 cuts accumulate no frame rounding drift");
    var classic = new VideoCanvasLayout(VideoAspect.Classic);
    Check(classic.OutputSize(1920,1080)==(1440,1080), "4:3 canvas uses even output dimensions");
    var flip = VideoCanvasGeometry.Create(VideoCanvasLayout.Default,new(FlipHorizontal:true),160,90,160,90);
    Check(flip.Filter(160,90,"#000000").Contains("hflip"),"Horizontal flip survives identity-canvas optimization");
    string gop = Path.Combine(root,"gop.mp4"), second = Path.Combine(root,"source 'two'.mp4");
    foreach (string target in new[] {gop,second})
        Run(["-f","lavfi","-i","testsrc2=size=160x90:rate=10:duration=3","-c:v","libx264",
            "-g","10","-bf","0","-sc_threshold","0","-pix_fmt","yuv420p","-threads","1",target]);
    string copied = Path.Combine(root,"smart.mp4");
    var cut = new VideoRange(S(1), S(2));
    var streamProject = new VideoProject(VideoProject.CurrentVersion,gop,VideoSourceIdentity.Read(gop),S(3),[cut],S(0),0);
    var progress = new Progress<double>();
    Check(await VideoSmartExport.TryStreamCopyAsync(streamProject,copied,[cut],progress,CancellationToken.None),
        "Keyframe-aligned closed GOP trim streams without re-encoding");
    byte[] copyHash = System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(copied));
    Check(!await VideoSmartExport.TryStreamCopyAsync(streamProject,copied,[cut with{Start=S(1.1)}],progress,CancellationToken.None)
        && copyHash.SequenceEqual(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(copied))),
        "Non-keyframe trim falls back without touching the previous export");
    Check(!await VideoSmartExport.TryStreamCopyAsync(streamProject,copied,[cut with{Layout=new(FlipHorizontal:true)}],
        progress,CancellationToken.None), "Video transforms bypass stream copy");
    var concatClips = new[] { new VideoRange(S(0),S(3)), new VideoRange(S(0),S(3)){SourceIndex=1} };
    var concatProject = streamProject with { Clips=concatClips, AdditionalSources=[new(second,VideoSourceIdentity.Read(second),S(3))] };
    Check(await VideoSmartExport.TryStreamCopyAsync(concatProject,copied,concatClips,progress,CancellationToken.None),
        "Compatible whole-clip concatenation handles spaces and apostrophes");
    var audioClip = new VideoRange(S(0),S(3));
    var audioProject = project with { Clips=[audioClip],AudioTracks=[new(VideoAudioLane.Original){Volume=0}] };
    Check(await VideoSmartExport.TryStreamCopyAsync(audioProject,copied,[audioClip],progress,CancellationToken.None),
        "Audio-only edit renders audio and copies the untouched video");
    var muted = Run(["-i",copied,"-vn","-ac","1","-f","s16le","pipe:1"]);
    Check(muted.Length>0 && muted.All(sample=>sample==0),"Audio-only export applies the requested mute");
    using (var canceled = new CancellationTokenSource())
    {
        canceled.Cancel();
        try
        {
            await VideoSmartExport.TryStreamCopyAsync(concatProject,copied,concatClips,progress,canceled.Token);
            throw new Exception("Cancel must interrupt stream-copy preflight.");
        }
        catch (OperationCanceledException) { Check(true,"Canceled stream-copy preflight does not publish"); }
    }
    string vfr = Path.Combine(root,"vfr.mp4");
    Run(["-f","lavfi","-i","testsrc2=size=160x90:rate=30:duration=1","-vf","select='not(mod(n,5))+not(mod(n,7))'",
        "-fps_mode","vfr","-c:v","libx264","-threads","1",vfr]);
    var timestamps = await VideoFrameNavigation.ReadAsync(vfr,S(0),S(1),CancellationToken.None);
    Check(timestamps.Length>5 && timestamps.Zip(timestamps.Skip(1),(a,b)=>Math.Round((b-a).TotalMilliseconds)).Distinct().Count()>1,
        "FFprobe reads genuinely variable frame intervals");
    Check(VideoFrameNavigation.Neighbor(timestamps,timestamps[3],S(0),S(1),1)==timestamps[4] &&
        VideoFrameNavigation.Neighbor(timestamps,timestamps[3],S(0),S(1),-1)==timestamps[2],
        "Frame navigation selects adjacent VFR timestamps in both directions");
    Console.WriteLine($"{checks} real export checks passed");
}finally{Directory.Delete(root,true);}

namespace Captovix{
    internal static class App{ internal static void Log(Exception error)=>Console.Error.WriteLine(error.Message); }
    internal static class VideoTrimExport{
        internal static string? FindFfmpeg()=>Environment.GetEnvironmentVariable("FFMPEG_EXE")??(OperatingSystem.IsWindows()?Path.GetFullPath("media-engine/ffmpeg.exe"):"/usr/bin/ffmpeg");
    }
}
