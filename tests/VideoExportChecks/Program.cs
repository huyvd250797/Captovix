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
    var studio=new VideoTimeline(project with{Clips=[new(S(0),S(3)){Number=1}],Position=S(0),SelectedClip=0,NextClipNumber=2});
    var subtitles=VideoStudioSubtitles.Parse("1\r\n00:00:00,200 --> 00:00:01,500\r\nHướng dẫn",S(3));
    Check(subtitles.Length==1&&subtitles[0].IsSubtitle&&subtitles[0].Mark.IsValid(),"Advanced Studio imports editable SRT track");
    Check(studio.AppendTracks(subtitles)&&studio.Duplicate()&&studio.Project.Duration==S(6),"Duplicate append with annotations");
    studio.Project.Validate();
    Check(studio.Project.Tracks.Length==2&&studio.Project.Tracks[1].Start==S(3.2)&&studio.Project.Tracks[1].Id!=subtitles[0].Id,"Duplicated annotation offsets and IDs independent");
    Check(studio.Undo()&&studio.Project.Clips.Length==1&&studio.Redo()&&studio.Project.Clips.Length==2,"Duplicate participates in undo and redo");
    Check(VideoStudioSubtitles.Parse(VideoStudioSubtitles.Format(studio.Project.Tracks),S(6)).Length==2,"SRT format roundtrip");
    try{VideoStudioSubtitles.Parse("1\n00:00:00,000 --> 00:00:09,000\nBad",S(3));throw new Exception("Invalid subtitle accepted");}catch(InvalidDataException){Check(true,"Reject subtitle beyond timeline");}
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
    var stateProject=project with{Clips=[new(S(0),S(3)){Number=1}],Position=S(0),SelectedClip=0,NextClipNumber=2,Tracks=[]};
    var state=new VideoTimeline(stateProject);
    var layer=VideoStudioSubtitles.Create(S(.2),S(2.5),"Nội dung lớp");
    Check(state.AppendTracks([layer])&&state.SetTrackState(layer.Id,true,true),"Lock an editable subtitle layer");
    Check(!state.SetTrack(layer with{Mark=layer.Mark with{Text="Changed"}})&&!state.RemoveTrack(layer.Id)&&!state.MoveTrack(layer.Id,1),"Locked layer rejects content, deletion and ordering mutations");
    Check(state.SetTrackState(layer.Id,false,true)&&state.Project.Tracks[0].Locked&&!state.Project.Tracks[0].Visible,"Visibility and locking are independent");
    Check(state.Undo()&&state.Project.Tracks[0].Visible&&state.Redo()&&!state.Project.Tracks[0].Visible,"Layer state participates in Undo/Redo");
    var statePath=Path.Combine(root,"states.cvxvideo");state.Project.Save(statePath);var reopened=VideoProject.Open(statePath);
    Check(reopened.Tracks[0].Locked&&!reopened.Tracks[0].Visible&&reopened.Tracks[0].IsSubtitle,"Project roundtrip preserves lock/visibility/subtitle state");
    var animated=layer with{Entrance="fade",Exit="fade",AnimationSeconds=.4};
    Check(animated.Alpha(S(.2))==0&&animated.Alpha(S(.4)) is >.49 and <.51&&animated.Alpha(S(2.5))==0,"Animation alpha at in/mid/out boundaries");
    var sliced=animated.Slice(S(.4),S(2))!;
    Check(Math.Abs(sliced.Alpha(S(0))-.5)<.01,"Slicing preserves animation phase instead of restarting fade");
    Check(VideoStudioRules.Range("00:00:00.200","00:00:02.000",S(3))==(S(.2),S(2)),"Range validation accepts exact timecodes");
    try{VideoStudioRules.Range("00:00:02","00:00:01",S(3));throw new Exception("Reversed range accepted");}catch(InvalidDataException){Check(true,"Range rejects reversed intervals");}
    var narration=stateProject with{AudioTracks=[new(VideoAudioLane.Narration){File=input,Offset=S(.2),OutPoint=S(1),MusicDuration=S(3)}]};
    narration.Validate();Check(VideoAudioPlan.Create(narration,File.Exists).Any(x=>x.Lane==VideoAudioLane.Narration&&x.At==S(.2)),"Independent narration track retains placement");
    var narrationMix=await VideoAudioRender.RenderAsync(narration,Path.Combine(root,"narration"),true,CancellationToken.None);
    Check(narrationMix.Peaks.Length==5&&new FileInfo(narrationMix.Path).Length>44,"Five-lane narration is mixed into a real WAV");
    string first=Path.Combine(root,"transition-a.mp4"),next=Path.Combine(root,"transition-b.mp4");
    Run(["-f","lavfi","-i","color=red:s=160x90:r=30:d=1","-c:v","libx264","-pix_fmt","yuv420p","-threads","1",first]);
    Run(["-f","lavfi","-i","color=blue:s=160x90:r=30:d=1","-c:v","libx264","-pix_fmt","yuv420p","-threads","1",next]);
    foreach(var kind in new[]{"cut","fade","slideleft","wipeleft"}){
        string destination=Path.Combine(root,"transition-"+kind+".mp4");
        Run(["-i",first,"-i",next,"-filter_complex_threads","1","-filter_complex",VideoStudioRenderCommands.Transition(kind,1,.4,30),"-map","[out]","-an","-t","2","-c:v","libx264","-threads","1",destination]);
        var info=await VideoProbe.ReadAsync(destination,CancellationToken.None);
        Check(Math.Abs(info.Duration.TotalSeconds-2)<.08,"Transition preserves authored timeline duration: "+kind);
        var beforeColor=Run(["-ss","0.5","-i",destination,"-frames:v","1","-vf","scale=1:1","-pix_fmt","rgb24","-f","rawvideo","pipe:1"]);
        var afterColor=Run(["-ss","1.8","-i",destination,"-frames:v","1","-vf","scale=1:1","-pix_fmt","rgb24","-f","rawvideo","pipe:1"]);
        Check(beforeColor[0]>150&&afterColor[2]>150,"Transition keeps leading and following clip content: "+kind);
        if(kind=="fade"){
            var middle=Run(["-ss","1.2","-i",destination,"-frames:v","1","-vf","scale=1:1","-pix_fmt","rgb24","-f","rawvideo","pipe:1"]);
            Check(middle[0]>50&&middle[2]>50,"Cross dissolve blends real outgoing/incoming pixels");
        }
    }
    string gif=Path.Combine(root,"range.gif");
    Run(["-ss","0.2","-i",first,"-t","0.5","-filter_complex_threads","1","-filter_complex",VideoStudioRenderCommands.GifGraph,"-map","[out]","-an","-loop","0",gif]);
    Check(System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(gif),0,3)=="GIF","Range GIF contains valid palette encoded animation");
    string ink=Path.Combine(root,"alpha.png"),animatedFile=Path.Combine(root,"alpha.mp4");
    Run(["-f","lavfi","-i","color=green:s=160x90","-frames:v","1","-threads","1",ink]);
    var imageMark=new VideoMark(VideoMarkKind.Image,.1,.1,.4,.4,"",0){ImagePng=Convert.ToBase64String(File.ReadAllBytes(ink))};
    Check(imageMark.IsValid()&&!((imageMark with{ImagePng="broken"}).IsValid()),"Embedded image accepts valid PNG and rejects corrupt payload");
    var pictureProject=stateProject with{Tracks=[new(Guid.NewGuid(),S(0),S(1),imageMark)]};
    var imageProjectPath=Path.Combine(root,"image-layer.cvxvideo");pictureProject.Save(imageProjectPath);
    Check(VideoProject.Open(imageProjectPath).Tracks[0].Mark.ImagePng==imageMark.ImagePng,"Embedded PNG image survives project roundtrip without external paths");
    var fadeTrack=VideoStudioSubtitles.Create(S(0),S(1),"test") with{Entrance="fade",Exit="fade",AnimationSeconds=.4};
    Run(["-i",first,"-loop","1","-framerate","30","-i",ink,"-filter_complex_threads","1","-filter_complex",$"[1:v]{VideoStudioRenderCommands.AlphaFilter(fadeTrack)}[ink];[0:v][ink]overlay=shortest=1[out]","-map","[out]","-t","1","-c:v","libx264","-threads","1",animatedFile]);
    Check((await VideoProbe.ReadAsync(animatedFile,CancellationToken.None)).Duration>S(.9),"Production annotation alpha filter renders real video");
    Console.WriteLine($"{checks} real export checks passed");
}finally{Directory.Delete(root,true);}

namespace Captovix{
    internal static class App{ internal static void Log(Exception error)=>Console.Error.WriteLine(error.Message); }
    internal static class VideoTrimExport{
        internal static string? FindFfmpeg()=>Environment.GetEnvironmentVariable("FFMPEG_EXE")??(OperatingSystem.IsWindows()?Path.GetFullPath("media-engine/ffmpeg.exe"):"/usr/bin/ffmpeg");
    }
}
