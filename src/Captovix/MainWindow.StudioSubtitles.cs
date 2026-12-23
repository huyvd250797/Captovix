using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace Captovix;
public partial class MainWindow
{
    private void StudioImportSrt_Click(object sender,RoutedEventArgs e)
    {
        if(!_videoStudio||!RequireLicense()||!VideoCanEdit||_timeline is not {} timeline)return;
        var dialog=new OpenFileDialog{Filter="SubRip (*.srt)|*.srt"};
        if(dialog.ShowDialog(this)!=true)return;
        try{
            if(new FileInfo(dialog.FileName).Length>512*1024)throw new InvalidDataException("Tệp SRT vượt 512 KB.");
            var tracks=VideoStudioSubtitles.Parse(File.ReadAllText(dialog.FileName),timeline.Project.Duration);
            PauseVideoForEditing();
            if(!timeline.AppendTracks(tracks))throw new InvalidDataException("Vượt giới hạn track của dự án.");
            CommitVideoEdit();SelectVideoTrack(tracks[0].Id);
            SetStatus($"Đã thêm {tracks.Length} phụ đề có thể chỉnh sửa.");
        }catch(Exception error){App.Log(error);SetStatus("Chưa nhập SRT: "+error.Message);}
    }

    private void StudioExportSrt_Click(object sender,RoutedEventArgs e)
    {
        if(!_videoStudio||!RequireLicense()||!VideoCanEdit||_timeline is not {} timeline)return;
        if(!timeline.Project.Tracks.Any(t=>t.IsSubtitle)){SetStatus("Timeline chưa có phụ đề.");return;}
        var dialog=new SaveFileDialog{Filter="SubRip (*.srt)|*.srt",FileName="Captovix-subtitles.srt"};
        if(dialog.ShowDialog(this)!=true)return;
        try{
            if(!string.Equals(Path.GetExtension(dialog.FileName),".srt",StringComparison.OrdinalIgnoreCase))throw new IOException("Chọn phần mở rộng .srt.");
            MediaStore.AtomicWrite(dialog.FileName,VideoStudioSubtitles.Format(timeline.Project.Tracks));SetStatus("Đã xuất phụ đề SRT.");
        }catch(Exception error){App.Log(error);SetStatus("Chưa xuất SRT: "+error.Message);}
    }

    private void StudioAddSubtitle_Click(object sender,RoutedEventArgs e)
    {
        if(!_videoStudio||!RequireLicense()||!VideoCanEdit||_timeline is not {} timeline)return;
        PauseVideoForEditing();
        var p=timeline.Project;
        var start=p.Position;var end=TimeSpan.FromTicks(Math.Min(p.Duration.Ticks,start.Ticks+TimeSpan.FromSeconds(3).Ticks));
        if(end<=start){SetStatus("Di chuyển đầu phát vào trong Timeline.");return;}
        var track=VideoStudioSubtitles.Create(start,end,"Nhập phụ đề");
        if(!timeline.AppendTracks([track])){SetStatus("Đã đạt giới hạn track.");return;}
        CommitVideoEdit();SelectVideoTrack(track.Id);
    }

    private async void StudioSnapshot_Click(object sender,RoutedEventArgs e)
    {
        if(_videoStudio&&RequireLicense()&&VideoCanEdit&&sender is System.Windows.Controls.Button{Tag:string action})
            await TakeQuickSnapshotAsync(action);
    }
}
