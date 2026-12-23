using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace Captovix;

internal sealed record VideoSourceIdentity(long Length,string SampleHash)
{
    internal static VideoSourceIdentity Read(string path)
    {
        using var stream=File.OpenRead(path);
        const int sample=65536;
        var bytes=new byte[(int)Math.Min(stream.Length,2L*sample)];
        if(stream.Length<=bytes.Length)stream.ReadExactly(bytes);
        else{
            stream.ReadExactly(bytes.AsSpan(0,sample));
            stream.Position=stream.Length-sample;
            stream.ReadExactly(bytes.AsSpan(sample));
        }
        return new(stream.Length,Convert.ToHexString(SHA256.HashData(bytes)));
    }
}

internal sealed record VideoInput(string Path,VideoSourceIdentity? Identity,TimeSpan Duration)
{
    internal void Validate()
    {
        if(string.IsNullOrWhiteSpace(Path)||Path.Length>32767||!System.IO.Path.IsPathFullyQualified(Path)
            ||!string.Equals(System.IO.Path.GetExtension(Path),".mp4",StringComparison.OrdinalIgnoreCase)
            ||Duration<=TimeSpan.Zero||Duration>TimeSpan.FromDays(30)
            ||Identity is {} identity&&(identity.Length<=0||identity.SampleHash is not {Length:64}||!identity.SampleHash.All(Uri.IsHexDigit)))
            throw new InvalidDataException("Nguồn video của dự án không hợp lệ.");
    }
}

internal sealed record VideoProject(int Version,string SourcePath,VideoSourceIdentity? Source,
    TimeSpan SourceDuration,VideoRange[] Clips,TimeSpan Position,int SelectedClip)
{
    internal const int CurrentVersion=9,MaximumClips=1000,MaximumMarks=64,MaximumTracks=256;
    public Dictionary<int,VideoCamera> Cameras {get;init;}=[];
    public VideoCue[] Cues {get;init;}=[];
    public bool ShowCues {get;init;}=true;
    public VideoAudioTrack[] AudioTracks {get;init;}=[];
    public VideoCanvasLayout Canvas {get;init;}=VideoCanvasLayout.Default;
    public VideoMarkTrack[] Tracks {get;init;}=[];
    public int NextClipNumber {get;init;}=1;
    internal VideoProject Upgrade()
    {
        if(Version>=3)return this with{Version=CurrentVersion};
        var tracks=new List<VideoMarkTrack>();
        var offset=TimeSpan.Zero;
        var clips=new VideoRange[Clips.Length];
        for(int i=0;i<Clips.Length;i++){
            var clip=Clips[i];
            var end=offset+clip.Duration;
            foreach(var mark in clip.Marks??[])tracks.Add(new(Guid.NewGuid(),offset,end,mark));
            clips[i]=clip with{Number=i+1,Marks=null};
            offset=end;
        }
        return this with{Version=CurrentVersion,Clips=clips,Tracks=[..tracks],NextClipNumber=Clips.Length+1};
    }

    public VideoInput[] AdditionalSources {get;init;}=[];
    internal VideoInput Input(int index)=>index==0?new(SourcePath,Source,SourceDuration):AdditionalSources[index-1];
    internal IEnumerable<VideoInput> Inputs=>Enumerable.Range(0,AdditionalSources.Length+1).Select(Input);
    internal TimeSpan Duration=>TimeSpan.FromTicks(Clips.Sum(clip=>clip.Duration.Ticks));

    internal void Validate()
    {
        if(Version is <1 or >CurrentVersion)
            throw new NotSupportedException("Phiên bản dự án video chưa được hỗ trợ.");
        if(AdditionalSources is null||AdditionalSources.Length>=MaximumClips
            ||Version==1&&AdditionalSources.Length>0||Clips is null||Clips.Length is <1 or >MaximumClips
            ||SelectedClip<0||SelectedClip>=Clips.Length)
            throw new InvalidDataException("Dữ liệu dự án video không hợp lệ.");
        foreach(var input in Inputs){
            if(input==null)throw new InvalidDataException("Thiếu thông tin video nguồn.");
            input.Validate();
        }
        TimeSpan previousEnd=TimeSpan.Zero;
        foreach(var clip in Clips){
            if(clip.SourceIndex<0||clip.SourceIndex>AdditionalSources.Length||clip.Start<TimeSpan.Zero
                ||clip.End<=clip.Start||clip.End>Input(clip.SourceIndex).Duration||clip.Motion?.IsValid()==false
                ||!VideoStudioRules.ValidTransition(clip)||clip.MovingDuration<=TimeSpan.Zero
                ||Version==1&&(clip.Start<previousEnd||clip.Marks is not null)
                ||clip.Marks is {} marks&&(marks.Length>MaximumMarks||marks.Any(mark=>mark==null||!mark.IsValid())))
                throw new InvalidDataException("Mốc cắt hoặc chú thích trong dự án không hợp lệ.");
            previousEnd=clip.End;
        }
        if(Cameras==null||Cameras.Count>MaximumClips||Cameras.Any(c=>c.Key<0||c.Key>AdditionalSources.Length||c.Value==null||!c.Value.IsValid()))
            throw new InvalidDataException("Nguồn camera hoặc bố cục không hợp lệ.");
        if(Cues is not {Length:<=22000}||Cues.Any(cue=>cue==null||!cue.IsValid(AdditionalSources.Length+1)
            ||cue.At>=Input(cue.SourceIndex).Duration))throw new InvalidDataException("Dữ liệu chỉ dẫn video không hợp lệ.");
        var duration=Duration;
        if(duration>TimeSpan.FromDays(30))throw new InvalidDataException("Timeline vượt giới hạn thời lượng.");
        if(Version>=3){
            if(Canvas==null||!Canvas.IsValid()||Tracks==null||Tracks.Length>MaximumClips*MaximumMarks
                ||Clips.Any(clip=>clip.Number<=0||clip.Number>=NextClipNumber||clip.Marks!=null||clip.Layout?.IsValid()==false)
                ||Clips.Select(clip=>clip.Number).Distinct().Count()!=Clips.Length
                ||Tracks.Any(track=>track==null||track.Id==Guid.Empty||track.Start<TimeSpan.Zero
                    ||track.End<=track.Start||track.End>duration||track.Mark==null||!track.Mark.IsValid()||!track.ValidState())
                ||Tracks.Select(track=>track.Id).Distinct().Count()!=Tracks.Length||!VideoStudioRules.WithinImageBudget(Tracks))
                throw new InvalidDataException("Bố cục, tên đoạn hoặc track chú thích không hợp lệ.");
        }
        if(AudioTracks is null||AudioTracks.Length>5||AudioTracks.Any(track=>track==null||!track.IsValid())
            ||AudioTracks.Select(track=>track.Lane).Distinct().Count()!=AudioTracks.Length)
            throw new InvalidDataException("Dữ liệu track âm thanh không hợp lệ.");
        var selectionStart=TimeSpan.FromTicks(Clips.Take(SelectedClip).Sum(clip=>clip.Duration.Ticks));
        if(Position<selectionStart||Position>selectionStart+Clips[SelectedClip].Duration)
            throw new InvalidDataException("Vị trí phát trong dự án không hợp lệ.");
    }

    internal static VideoProject Open(string path)
    {
        using var file=File.OpenRead(path);
        if(file.Length>32L*1024*1024)throw new InvalidDataException("Tệp dự án video vượt quá 32 MB.");
        var project=JsonSerializer.Deserialize<VideoProject>(file)??throw new InvalidDataException("Tệp dự án video trống.");
        project.Validate();
        return project;
    }

    internal static VideoProject? Recover(string path,out bool restored)
    {
        restored=false;
        try{return Open(path);}
        catch(FileNotFoundException) when(!File.Exists(path+".bak")){return null;}
        catch(DirectoryNotFoundException){return null;}
        catch(Exception error) when(error is JsonException or InvalidDataException or FileNotFoundException){
            if(!File.Exists(path+".bak"))throw;
            var backup=Open(path+".bak");
            // Restore the valid revision before the next save rotates the backup.
            backup.Save(path,keepBackup:false);
            restored=true;
            return backup;
        }
    }

    internal void Save(string path,bool keepBackup=true)
    {
        if(!string.Equals(Path.GetExtension(path),".cvxvideo",StringComparison.OrdinalIgnoreCase))
            throw new IOException("Chọn tệp dự án có đuôi .cvxvideo.");
        Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                JsonSerializer.Serialize(file,this);
                if(file.Length>32L*1024*1024)throw new InvalidDataException("Tệp dự án video vượt quá 32 MB.");
                file.Flush(flushToDisk:true);
            }
            if(keepBackup&&File.Exists(path))File.Replace(temporary,path,path+".bak",ignoreMetadataErrors:true);
            else File.Move(temporary,path,true);
        }finally{File.Delete(temporary);}
    }
}

internal static class VideoStudioRules
{
    private sealed record ImageCheck(bool Valid);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<string,ImageCheck> ImageChecks=new();
    internal static bool WithinImageBudget(IEnumerable<VideoMarkTrack> tracks)=>tracks.Sum(t=>(long)(t.Mark?.ImagePng?.Length??0))<=24_000_000;
    internal static bool ValidImage(string? data)
    {
        if(data is not {Length:>0 and <=12000000})return false;
        return ImageChecks.GetValue(data,value=>{
            try{
                var bytes=Convert.FromBase64String(value);
                bool png=bytes.Length is >24 and <=8388608&&bytes.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10});
                if(!png||bytes.Length<45||!bytes.AsSpan(bytes.Length-8,4).SequenceEqual("IEND"u8))return new(false);
                int width=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16,4));
                int height=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20,4));
                return new(width is >0 and <=4096&&height is >0 and <=4096);
            }catch(FormatException){return new(false);}
        }).Valid;
    }

    internal static bool ValidTransition(VideoRange clip)=>clip.Transition is "cut" or "fade" or "slideleft" or "wipeleft"
        &&clip.TransitionSeconds is >=.05 and <=3;
    internal static bool HasTransitions(VideoProject project)=>project.Clips.Skip(1).Any(c=>c.Transition!="cut");
    internal static bool HasAdvancedTracks(VideoProject project)=>HasTransitions(project)||project.Tracks.Any(t=>t.Mark.Kind==VideoMarkKind.Image||t.Entrance!="none"||t.Exit!="none");
    internal static (TimeSpan Start,TimeSpan End) Range(string from,string to,TimeSpan duration)
    {
        bool Parse(string text,out TimeSpan value)=>TimeSpan.TryParse(text,System.Globalization.CultureInfo.InvariantCulture,out value);
        if(!Parse(from,out var a)||!Parse(to,out var b)||a<TimeSpan.Zero||b<=a||b>duration)
            throw new InvalidDataException("Nhập khoảng HH:mm:ss.fff nằm trong thời lượng dự án; thời điểm cuối phải lớn hơn đầu.");
        return(a,b);
    }
}
