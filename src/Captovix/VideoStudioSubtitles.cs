using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace Captovix;

internal static class VideoStudioSubtitles
{
    internal static VideoMarkTrack Create(TimeSpan start,TimeSpan end,string content)
        =>new(Guid.NewGuid(),start,end,new(VideoMarkKind.Text,.08,.79,.92,.96,content,0){
            FontSize=23,TextFrame=true,Style=new(){FillEnabled=true,Fill="#000000",FillOpacity=72,
                StrokeEnabled=false,TextColor="#FFFFFF",Alignment=1,Vertical=1,Padding=6}
        }){IsSubtitle=true};

    internal static VideoMarkTrack[] Parse(string content,TimeSpan duration)
    {
        var normalized=content.TrimStart('\uFEFF').Replace("\r\n","\n").Replace('\r','\n').Trim();
        var items=new List<VideoMarkTrack>();
        foreach(var block in Regex.Split(normalized,@"\n[ \t]*\n+")){
            var lines=block.Split('\n');
            int row=lines.Length>0&&int.TryParse(lines[0].Trim(),out _)?1:0;
            if(lines.Length<=row+1)throw new InvalidDataException("Khối SRT thiếu thời gian hoặc nội dung.");
            var times=lines[row].Split("-->",StringSplitOptions.TrimEntries);
            if(times.Length!=2||!TryStamp(times[0],out var start)||
                !TryStamp(times[1],out var end)||
                start<TimeSpan.Zero||end<=start||end>duration)
                throw new InvalidDataException("Mốc SRT không hợp lệ hoặc vượt thời lượng Timeline.");
            var text=string.Join("\n",lines.Skip(row+1)).Trim();
            if(text.Length is <1 or >500||items.Count>=VideoProject.MaximumTracks)throw new InvalidDataException("SRT vượt giới hạn 256 đoạn hoặc 500 ký tự mỗi đoạn.");
            items.Add(Create(start,end,text));
        }
        return items.ToArray();
    }

    private static bool TryStamp(string value,out TimeSpan time)
    {
        time=TimeSpan.Zero;
        var match=Regex.Match(value,@"^([0-9]{2,3}):([0-5][0-9]):([0-5][0-9]),([0-9]{3})$");
        if(!match.Success)return false;
        int Get(int i)=>int.Parse(match.Groups[i].Value,CultureInfo.InvariantCulture);
        time=TimeSpan.FromHours(Get(1))+TimeSpan.FromMinutes(Get(2))+TimeSpan.FromSeconds(Get(3))+TimeSpan.FromMilliseconds(Get(4));
        return time<=TimeSpan.FromDays(30);
    }

    internal static string Format(IEnumerable<VideoMarkTrack> tracks)
    {
        string Stamp(TimeSpan time)=>$"{(long)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00},{time.Milliseconds:000}";
        return string.Join("\r\n\r\n",tracks.Where(t=>t.IsSubtitle).OrderBy(t=>t.Start).Select((t,i)=>
            $"{i+1}\r\n{Stamp(t.Start)} --> {Stamp(t.End)}\r\n{t.Mark.Text.Replace("\r","").Replace("\n","\r\n")}"))+"\r\n";
    }
}
