using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Captovix;
public partial class MainWindow
{
    private sealed record StudioLayerItem(Guid Id,string Label);
    private bool _studioSyncLayers;
    private void SyncStudioLayers(VideoProject project)
    {
        if(!ReferenceEquals(_studioShownLayers,project.Tracks)){
            _studioShownLayers=project.Tracks;_studioSyncLayers=true;
            try{
                StudioLayerList.ItemsSource=project.Tracks.Reverse().Select(t=>new StudioLayerItem(t.Id,
                    $"{(t.Visible?"●":"○")} {(t.Locked?"🔒 ":"")}{(t.IsSubtitle?"Phụ đề":t.Mark.Label)} · {VideoTimecode.Format(t.Start,false)}")).ToArray();
            }finally{_studioSyncLayers=false;}
        }
        _studioSyncLayers=true;
        try{StudioLayerList.SelectedItem=StudioLayerList.Items.OfType<StudioLayerItem>().FirstOrDefault(i=>i.Id==_selectedVideoTrack);}
        finally{_studioSyncLayers=false;}
        var track=SelectedVideoTrack;
        if(track!=_studioAnimationTrack){
            _studioAnimationTrack=track;
            StudioEntrance.SelectedIndex=track?.Entrance=="fade"?1:0;
            StudioExitAnimation.SelectedIndex=track?.Exit=="fade"?1:0;
            StudioAnimationSeconds.Text=Number(track?.AnimationSeconds??.25);
            StudioLayerX.Text=Number((track?.Mark.X1??0)*100);StudioLayerY.Text=Number((track?.Mark.Y1??0)*100);
            StudioLayerWidth.Text=Number(((track?.Mark.X2??1)-(track?.Mark.X1??0))*100);
            StudioLayerHeight.Text=Number(((track?.Mark.Y2??1)-(track?.Mark.Y1??0))*100);
        }
    }
    private void StudioLayer_Changed(object sender,SelectionChangedEventArgs e)
    {
        if(!_studioSyncLayers&&_videoStudio&&StudioLayerList.SelectedItem is StudioLayerItem layer)SelectVideoTrack(layer.Id);
    }
    private void StudioLayerAction_Click(object sender,RoutedEventArgs e)
    {
        if(!_videoStudio||!RequireLicense()||!VideoCanEdit||_timeline is not {} timeline||SelectedVideoTrack is not {} track||sender is not Button{Tag:string action})return;
        PauseVideoForEditing();bool changed=action switch{
            "visible"=>timeline.SetTrackState(track.Id,!track.Visible,track.Locked),
            "lock"=>timeline.SetTrackState(track.Id,track.Visible,!track.Locked),
            "up"=>timeline.MoveTrack(track.Id,1),"down"=>timeline.MoveTrack(track.Id,-1),_=>false};
        if(changed)CommitVideoEdit();
        else if(track.Locked)SetStatus("Mở khóa lớp trước khi sắp xếp hoặc chỉnh sửa.");
    }
    private void StudioLayerGeometry_Click(object sender,RoutedEventArgs e)
    {
        if(!_videoStudio||!RequireLicense()||!VideoCanEdit||_timeline is not {} timeline||SelectedVideoTrack is not {} track)return;
        if(track.Locked){SetStatus("Lớp đang khóa.");return;}
        if(!QuickNumber(StudioLayerX.Text,out var x)||!QuickNumber(StudioLayerY.Text,out var y)||!QuickNumber(StudioLayerWidth.Text,out var w)||!QuickNumber(StudioLayerHeight.Text,out var h)||x<0||y<0||w<=0||h<=0||x+w>100||y+h>100){SetStatus("Nhập vị trí, rộng/cao theo % và giữ trong khung hình.");return;}
        PauseVideoForEditing();if(timeline.SetTrack(track with{Mark=track.Mark with{X1=x/100,Y1=y/100,X2=(x+w)/100,Y2=(y+h)/100}}))CommitVideoEdit();
    }
    private void StudioAnimation_Click(object sender,RoutedEventArgs e)
    {
        if(!_videoStudio||!RequireLicense()||!VideoCanEdit||_timeline is not {} timeline||SelectedVideoTrack is not {} track)return;
        if(track.Locked){SetStatus("Lớp đang khóa.");return;}
        if(!QuickNumber(StudioAnimationSeconds.Text,out var seconds)||seconds<0||seconds>5){SetStatus("Thời lượng hiệu ứng từ 0 đến 5 giây.");return;}
        PauseVideoForEditing();
        if(timeline.SetTrack(track with{Entrance=StudioEntrance.SelectedIndex==1?"fade":"none",Exit=StudioExitAnimation.SelectedIndex==1?"fade":"none",AnimationSeconds=seconds,AnimationOffset=TimeSpan.Zero,AnimationLength=null}))CommitVideoEdit();
    }
    private void StudioTransition_Click(object sender,RoutedEventArgs e)
    {
        if(!_videoStudio||!RequireLicense()||!VideoCanEdit||_timeline is not {} timeline)return;
        if(!QuickNumber(StudioTransitionSeconds.Text,out var seconds)||seconds<.05||seconds>3||StudioTransition.SelectedIndex<0){SetStatus("Chuyển cảnh cần thời lượng 0.05–3 giây.");return;}
        PauseVideoForEditing();
        if(timeline.SetTransition(new[]{"cut","fade","slideleft","wipeleft"}[StudioTransition.SelectedIndex],seconds))CommitVideoEdit();
        SetStatus(timeline.Project.SelectedClip==0?"Đoạn đầu không có đoạn trước để chuyển cảnh.":"Đã lưu chuyển cảnh; dùng Xem bản dựng để kiểm tra.");
    }
    private void StudioImage_Click(object sender,RoutedEventArgs e)
    {
        if(!_videoStudio||!RequireLicense()||!VideoCanEdit||_timeline is not {} timeline)return;
        var dialog=new OpenFileDialog{Title="Thêm lớp ảnh / logo",Filter="Ảnh|*.png;*.jpg;*.jpeg;*.webp;*.bmp"};
        if(dialog.ShowDialog(this)!=true)return;
        try{
            if(new FileInfo(dialog.FileName).Length>16*1024*1024)throw new IOException("Ảnh đầu vào tối đa 16 MB.");
            int naturalWidth,naturalHeight;
            using(var header=File.OpenRead(dialog.FileName)){
                var decoder=BitmapDecoder.Create(header,BitmapCreateOptions.DelayCreation,BitmapCacheOption.OnDemand);
                naturalWidth=decoder.Frames[0].PixelWidth;naturalHeight=decoder.Frames[0].PixelHeight;
            }
            if(naturalWidth<1||naturalHeight<1||naturalWidth>32768||naturalHeight>32768)throw new IOException("Kích thước ảnh không hợp lệ.");
            var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;
            if(naturalWidth>=naturalHeight)bitmap.DecodePixelWidth=Math.Min(2048,naturalWidth);
            else bitmap.DecodePixelHeight=Math.Min(2048,naturalHeight);
            bitmap.UriSource=new Uri(dialog.FileName);bitmap.EndInit();bitmap.Freeze();
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var bytes=new MemoryStream();encoder.Save(bytes);
            if(bytes.Length>8*1024*1024)throw new IOException("Ảnh sau giải mã vượt 8 MB. Chọn ảnh nhỏ hơn.");
            var p=timeline.Project;double ratio=(double)bitmap.PixelWidth/bitmap.PixelHeight;
            var size=p.Canvas.OutputSize(Math.Max(1,_videoDecodedSize.Width),Math.Max(1,_videoDecodedSize.Height));
            double w=.3,h=Math.Min(.7,w*size.Width/size.Height/ratio);
            if(h==.7)w=Math.Min(.8,h*size.Height/size.Width*ratio);
            var start=p.Position;var end=TimeSpan.FromTicks(Math.Min(p.Duration.Ticks,start.Ticks+TimeSpan.FromSeconds(5).Ticks));
            if(end<=start)throw new IOException("Di chuyển đầu phát vào trong Timeline.");
            var track=new VideoMarkTrack(Guid.NewGuid(),start,end,new(VideoMarkKind.Image,(1-w)/2,(1-h)/2,(1+w)/2,(1+h)/2,"",0){ImagePng=Convert.ToBase64String(bytes.ToArray())});
            PauseVideoForEditing();
            if(!timeline.AppendTracks([track]))throw new IOException("Đã đạt giới hạn lớp.");
            CommitVideoEdit();SelectVideoTrack(track.Id);StudioSourcesTabs.SelectedIndex=1;
        }catch(Exception error){App.Log(error);SetStatus("Chưa thêm được ảnh: "+error.Message);}
    }
}
