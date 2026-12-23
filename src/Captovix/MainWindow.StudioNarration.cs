using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
namespace Captovix;
public partial class MainWindow
{
    private bool _studioNarrationBusy;
    private async void StudioNarrationImport_Click(object sender,RoutedEventArgs e)
    {
        if(!_videoStudio||!RequireLicense()||!VideoCanEdit||_timeline is not {} timeline)return;
        var open=new OpenFileDialog{Title="Thêm thuyết minh",Filter="Âm thanh|*.wav;*.mp3;*.m4a;*.aac;*.flac"};
        if(open.ShowDialog(this)!=true)return;
        PauseVideoForEditing();
        try{
            var duration=await VideoAudioRender.MusicDurationAsync(open.FileName,CancellationToken.None);
            if(!_videoStudio||!ReferenceEquals(timeline,_timeline)||!VideoCanEdit)return;
            var at=timeline.Project.Position<timeline.Project.Duration?timeline.Project.Position:TimeSpan.Zero;
            ApplyAudioTrack(new(VideoAudioLane.Narration){File=open.FileName,Offset=at,OutPoint=duration,MusicDuration=duration});
            SelectVideoAudio(VideoAudioLane.Narration);
        }catch(Exception error){App.Log(error);SetStatus("Chưa nhập được thuyết minh: "+error.Message);}
    }
    private async void StudioNarration_Click(object sender,RoutedEventArgs e)
    {
        if(!_videoStudio||!RequireLicense()||!VideoCanEdit||_studioNarrationBusy||_timeline is not {} timeline)return;
        PauseVideoForEditing();var at=timeline.Project.Position;var remaining=timeline.Project.Duration-at;
        if(remaining<=TimeSpan.Zero){SetStatus("Di chuyển đầu phát vào trong Timeline.");return;}
        _studioNarrationBusy=true;
        string path="";AudioInput? input=null;Task<AudioInput>? starting=null;
        bool accepted=false,closed=false,recording=false;long begun=0,finished=0;
        var clock=new RecordingAudioClock();var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
        try{
            var directory=Path.Combine(App.DataRoot,"VideoNarrations");Directory.CreateDirectory(directory);path=Path.Combine(directory,Guid.NewGuid().ToString("N")+".wav");
            var dialog=new Window{Owner=this,Title="Thu thuyết minh",Width=440,Height=280,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};
            var panel=new StackPanel{Margin=new Thickness(20)};dialog.Content=panel;
            panel.Children.Add(new TextBlock{Text="Thu tại "+VideoTimecode.Format(at),FontSize=18,Margin=new Thickness(0,0,0,12)});
            var devices=new ComboBox{MinHeight=34,DisplayMemberPath="Name"};panel.Children.Add(devices);
            var status=new TextBlock{Text="Chọn micro rồi bấm Bắt đầu thu.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,8)};panel.Children.Add(status);
            var meter=new ProgressBar{Height=6,Maximum=1};panel.Children.Add(meter);
            var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,16,0,0)};panel.Children.Add(footer);
            var cancel=new Button{Content="Hủy",MinWidth=75,IsCancel=true};var start=new Button{Content="Bắt đầu thu",MinWidth=100};var save=new Button{Content="Dừng & Lưu",MinWidth=110,IsEnabled=false};
            footer.Children.Add(cancel);footer.Children.Add(start);footer.Children.Add(save);
            cancel.Click+=(_,_)=>dialog.Close();save.Click+=(_,_)=>{accepted=true;dialog.Close();};
            start.Click+=async(_,_)=>{
                if(devices.SelectedItem is not AudioEndpoint endpoint)return;
                start.IsEnabled=devices.IsEnabled=false;status.Text="Đang mở micro…";
                try{
                    string file=path;starting=Task.Run(()=>new AudioInput(endpoint,false,clock,file));input=await starting;
                    if(closed)return;
                    begun=RecordingAudioClock.Now;clock.Resume(begun);recording=true;save.IsEnabled=true;timer.Start();
                }catch(Exception error){App.Log(error);status.Text=error.Message;start.IsEnabled=devices.IsEnabled=true;}
            };
            timer.Tick+=(_,_)=>{
                if(!recording||input==null)return;
                var elapsed=TimeSpan.FromTicks(RecordingAudioClock.Now-begun);meter.Value=input.Level;
                status.Text=input.Warning??("Đang thu · "+VideoTimecode.Format(elapsed,false));
                if(input.Warning!=null){accepted=false;dialog.Close();}else if(elapsed>=remaining){accepted=true;dialog.Close();}
            };
            dialog.Closed+=(_,_)=>{closed=true;finished=RecordingAudioClock.Now;timer.Stop();clock.Pause(finished,true);};
            var endpoints=RecordingAudio.FindEndpoints(false);devices.ItemsSource=endpoints.Devices;
            devices.SelectedItem=endpoints.Devices.FirstOrDefault(d=>d.Id==endpoints.DefaultId)??endpoints.Devices.FirstOrDefault();
            start.IsEnabled=endpoints.Devices.Length>0;if(!start.IsEnabled)status.Text="Không tìm thấy micro đang hoạt động.";
            dialog.ShowDialog();
            if(starting!=null){try{input=await starting;}catch{}}
            var length=recording?TimeSpan.FromTicks(Math.Min(remaining.Ticks,Math.Max(0,finished-begun))):TimeSpan.Zero;
            if(input!=null){var recorder=input;input=null;await Task.Run(()=>recorder.Complete(length));}
            if(accepted&&length>TimeSpan.FromMilliseconds(100)&&_videoStudio&&ReferenceEquals(_timeline,timeline)&&VideoCanEdit){
                var duration=await VideoAudioRender.MusicDurationAsync(path,CancellationToken.None);
                ApplyAudioTrack(new(VideoAudioLane.Narration){File=path,Offset=at,OutPoint=duration,MusicDuration=duration});SelectVideoAudio(VideoAudioLane.Narration);path="";SetStatus("Đã thêm thuyết minh vào dự án.");
            }
        }catch(Exception error){App.Log(error);SetStatus("Chưa thu được thuyết minh: "+error.Message);}
        finally{
            timer.Stop();if(input!=null){var recorder=input;await Task.Run(recorder.Dispose);}
            if(path!="")try{File.Delete(path);}catch(Exception error){App.Log(error);}
            _studioNarrationBusy=false;
        }
    }
}
