using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
namespace Captovix;
public partial class MainWindow
{
    private async void StudioRangeExport_Click(object sender,RoutedEventArgs e)
    {
        if(!_videoStudio||!RequireLicense()||!VideoCanEdit||_exportInProgress||_timeline is not {} timeline||sender is not Button{Tag:string format})return;
        PauseVideoForEditing();var p=timeline.Project;
        var dialog=new Window{Owner=this,Title=format=="gif"?"Xuất GIF":"Xuất vùng Timeline",Width=430,Height=270,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};
        var root=new StackPanel{Margin=new Thickness(20)};dialog.Content=root;
        root.Children.Add(new TextBlock{Text="Khoảng thời gian · HH:mm:ss.fff",Margin=new Thickness(0,0,0,8)});
        var from=new TextBox{Text=VideoTimecode.Format(TimeSpan.Zero),MinHeight=32};var to=new TextBox{Text=VideoTimecode.Format(p.Duration),MinHeight=32};root.Children.Add(from);root.Children.Add(to);
        var message=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,8)};root.Children.Add(message);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};root.Children.Add(footer);
        var cancel=new Button{Content="Hủy",IsCancel=true,MinWidth=80};var ok=new Button{Content="Tiếp tục",MinWidth=100};footer.Children.Add(cancel);footer.Children.Add(ok);
        (TimeSpan Start,TimeSpan End) range=default;
        ok.Click+=(_,_)=>{try{range=VideoStudioRules.Range(from.Text,to.Text,p.Duration);dialog.DialogResult=true;}catch(Exception error){message.Text=error.Message;}};
        if(dialog.ShowDialog()!=true)return;
        var save=new SaveFileDialog{Filter=format=="gif"?"GIF|*.gif":"MP4|*.mp4",DefaultExt="."+format,FileName="Captovix-range."+format};if(save.ShowDialog(this)!=true)return;
        if(!string.Equals(Path.GetExtension(save.FileName),"."+format,StringComparison.OrdinalIgnoreCase)||StudioOutputIsSource(p,save.FileName)){SetStatus("Chọn tên mới đúng định dạng để giữ nguyên tệp nguồn.");return;}
        QuickExportOptions? options=format=="mp4"?ChooseQuickExport(p,p.Clips):new();if(options==null)return;
        var work=Path.Combine(Path.GetDirectoryName(save.FileName)!,".captovix-range-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(work);
        try{
            string output=Path.Combine(work,"result."+format);
            if(!await RenderStudioOutputAsync(p,work,output,range,format,options))return;
            File.Move(output,save.FileName,true);SetStatus("Đã xuất "+format.ToUpperInvariant()+": "+save.FileName);
        }catch(Exception error){App.Log(error);SetStatus("Chưa xuất được: "+error.Message);}
        finally{await Task.Run(()=>DeleteVideoAudioDirectory(work));}
    }
    private bool StudioOutputIsSource(VideoProject p,string path)=>p.Inputs.Any(i=>SamePath(i.Path,path))||p.Cameras.Values.Any(c=>SamePath(c.Path,path))||p.AudioTracks.Any(a=>a.File!=null&&SamePath(a.File,path))||_store.Items.Any(i=>SamePath(i.FilePath,path));
    private async Task<bool> RenderStudioOutputAsync(VideoProject p,string work,string output,(TimeSpan Start,TimeSpan End) range,string format,QuickExportOptions options)
    {
        using var cancel=new CancellationTokenSource();_exportInProgress=true;_videoExportCancellation=cancel;
        VideoExportStatus.Visibility=Visibility.Visible;VideoExportProgress.Value=0;RefreshVideoControls();
        void Progress(double value){if(_videoExportCancellation!=cancel)return;VideoExportProgress.Value=Math.Max(VideoExportProgress.Value,Math.Clamp(value,0,100));VideoExportLabel.Text=$"Đang dựng / xuất · {VideoExportProgress.Value:0}%";}
        try{
            var ffmpeg=VideoTrimExport.FindFfmpeg()??throw new IOException("Cần FFmpeg để dựng bản xem trước / xuất vùng.");
            string rendered=Path.Combine(work,"render.mp4");await VideoTrimExport.ExportAsync(p,rendered,p.Clips,TimeSpan.Zero,new Progress<double>(v=>Progress(v*.8)),cancel.Token);
            if(format=="review"){File.Move(rendered,output,true);Progress(100);return true;}
            string trimmed=Path.Combine(work,"trimmed.mp4");var length=range.End-range.Start;
            if(format=="gif"){
                await VideoTrimExport.RunFfmpegAsync(ffmpeg,["-ss",VideoMotion.Number(range.Start.TotalSeconds),"-i",rendered,"-t",VideoMotion.Number(length.TotalSeconds),
                    "-filter_complex_threads","1","-filter_complex",VideoStudioRenderCommands.GifGraph,"-map","[out]","-an","-loop","0",output],length,v=>Progress(80+19*v),cancel.Token,"Không tạo được GIF.");
                if(new FileInfo(output).Length<16)throw new IOException("GIF đầu ra không hợp lệ.");
            }else{
                var args=options.Arguments(rendered,trimmed).ToList();args.InsertRange(0,["-ss",VideoMotion.Number(range.Start.TotalSeconds)]);args.InsertRange(args.Count-1,["-t",VideoMotion.Number(length.TotalSeconds)]);
                await VideoTrimExport.RunFfmpegAsync(ffmpeg,args,length,v=>Progress(80+19*v),cancel.Token,"Không xuất được vùng Timeline.");
                RecordingContainer.Verify(trimmed);var metadata=await VideoProbe.ReadAsync(trimmed,cancel.Token);
                if((metadata.Duration-length).Duration()>TimeSpan.FromSeconds(.3))throw new IOException("Thời lượng đầu ra không khớp vùng đã chọn.");File.Move(trimmed,output,true);
            }
            cancel.Token.ThrowIfCancellationRequested();Progress(100);return true;
        }catch(OperationCanceledException){SetStatus("Đã hủy dựng / xuất.");return false;}
        finally{
            _exportInProgress=false;_videoExportCancellation=null;VideoExportStatus.Visibility=Visibility.Collapsed;RefreshVideoControls();if(_closeAfterExport){_closeAfterExport=false;_=Dispatcher.BeginInvoke(Close);}
        }
    }
    private async void StudioReview_Click(object sender,RoutedEventArgs e)
    {
        if(!_videoStudio||!RequireLicense()||!VideoCanEdit||_exportInProgress||_timeline is not {} timeline)return;
        PauseVideoForEditing();var p=timeline.Project;string work=Path.Combine(Path.GetTempPath(),"Captovix-review-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(work);
        try{
            string output=Path.Combine(work,"review.mp4");if(!await RenderStudioOutputAsync(p,work,output,(TimeSpan.Zero,p.Duration),"review",new())||!_videoStudio)return;
            var window=new Window{Owner=this,Title="Bản dựng · chuyển cảnh, lớp và âm thanh",Width=960,Height=620,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};var dock=new DockPanel();window.Content=dock;
            var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};DockPanel.SetDock(footer,Dock.Bottom);dock.Children.Add(footer);
            var close=new Button{Content="Đóng",MinWidth=80};var play=new Button{Content="Phát lại",MinWidth=80};footer.Children.Add(close);footer.Children.Add(play);
            var media=new MediaElement{LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Manual,Source=new Uri(output)};dock.Children.Add(media);
            close.Click+=(_,_)=>window.Close();play.Click+=(_,_)=>{media.Position=TimeSpan.Zero;media.Play();};window.Loaded+=(_,_)=>media.Play();window.Closed+=(_,_)=>{media.Close();media.Source=null;};window.ShowDialog();
        }catch(Exception error){App.Log(error);SetStatus("Chưa dựng được bản xem trước: "+error.Message);}
        finally{await Task.Run(()=>DeleteVideoAudioDirectory(work));}
    }
}
