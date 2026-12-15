using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
namespace Captovix;
public partial class MainWindow
{
    private bool _quickVideo;
    private string _quickVideoTab="trim";
    private VideoRange? _quickShownClip;
    private VideoAudioTrack[]? _quickShownAudio;
    private VideoProject? _quickThumbnailProject;
    
    private TextBox? _quickIn,_quickOut;
    private QuickTrimBar? _quickRange;
    private bool _quickTrimSync;
    private TextBlock? _quickTrimDuration;
    private bool _quickMergeBusy;
    private void ResetQuickVideo(){if(_quickVideo&&_videoTool=="Crop")SetVideoTool(null);_quickVideo=false;_quickShownClip=null;_quickShownAudio=null;_quickThumbnailProject=null;_quickFrameStep?.Cancel();_quickSnapshotWork?.Cancel();_quickFrameIndex=null;ClearQuickTrimPreview();ResetQuickFilmstrip();VideoStrip.SetQuickFrames(null);}
    private void QuickVideo_Click(object sender,RoutedEventArgs e){
        if(!RequireLicense()||!VideoCanEdit||_videoStudio||_videoFullscreen!=null)return;
        PauseVideoForEditing();if(_quickVideo){ResetQuickVideo();}else{if(_videoPosterWork!=null)CancelVideoPoster();_quickVideo=true;_quickVideoTab="trim";_quickShownClip=null;}
        VideoTools.Opacity=1;VideoTools.IsHitTestVisible=true;_viewerIdle.Stop();QuickVideoButton.Content=_quickVideo?"Thoát chỉnh sửa nhanh":"Chỉnh sửa nhanh";
        UpdateVideoWorkspace();RefreshVideoControls();if(_quickVideo){RequestVideoAudio();if(_videoDecoderSuspended)OpenVideoMedia();}
    }
    private void QuickVideoTab_Click(object sender,RoutedEventArgs e){if(sender is Button{Tag:string tab}&&_quickVideo){ClearQuickTrimPreview();PauseVideoForEditing();if(_videoTool=="Crop")SetVideoTool(null);_quickVideoTab=tab;BuildQuickVideoOptions();UpdateVideoMarks();}}
    private bool QuickTimingAllowed(){
        if(!_quickVideo||_timeline is not {} t)return true;
        if(t.Project.Tracks.Length==0&&t.Project.AudioTracks.All(a=>a.Cuts.Length==0&&a.File==null))return true;
        SetStatus("Dự án có lớp chú thích hoặc âm thanh theo thời gian. Chỉnh các lớp trong Studio trước khi thay đổi timeline.");return false;
    }
    private void SyncQuickVideo(VideoProject? project){
        if(project==null||_timeline==null)return;
        QuickVideoSummary.Text=$"Đoạn {_timeline.Selected.Number} · {project.Clips.Length} đoạn · {VideoTimecode.Format(project.Duration, false)}";
        if(_quickShownClip!=_timeline.Selected||!ReferenceEquals(_quickShownAudio,project.AudioTracks)){BuildQuickVideoOptions();}
        if (_quickThumbnailProject is not {} prior || !ReferenceEquals(prior.Clips, project.Clips)
            || prior.Canvas != project.Canvas || !ReferenceEquals(prior.Tracks, project.Tracks)
            || !ReferenceEquals(prior.Cues, project.Cues) || prior.ShowCues != project.ShowCues || !ReferenceEquals(prior.Cameras, project.Cameras)
            || !ReferenceEquals(prior.AdditionalSources, project.AdditionalSources) || prior.SourcePath != project.SourcePath || prior.Source != project.Source)
        {
            _quickThumbnailProject = project;
            CloseQuickHover();
            VideoStrip.SetQuickFrames(new());
            RefreshQuickFilmstrip();
        }
        if (_playing) VideoStrip.RevealPlayhead();
    }
    private static TextBox QuickField(string value,double width=108)=>new(){Text=value,Width=width,MinHeight=34,Padding=new Thickness(7,3,7,3),VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(4)};
    private static ComboBox QuickPicker(string[] values,int index,double width=120)=>new(){ItemsSource=values,SelectedIndex=Math.Clamp(index,0,values.Length-1),Width=width,MinHeight=34,Margin=new Thickness(4),VerticalContentAlignment=VerticalAlignment.Center};
    private static bool QuickNumber(string text,out double value)=>double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out value)&&double.IsFinite(value);
    private static bool QuickTime(string text,out TimeSpan value){if(QuickNumber(text,out var seconds)&&seconds>=0&&seconds<=TimeSpan.FromDays(30).TotalSeconds){value=TimeSpan.FromSeconds(seconds);return true;}return TimeSpan.TryParse(text,CultureInfo.InvariantCulture,out value)&&value>=TimeSpan.Zero&&value<=TimeSpan.FromDays(30);}
    private void BuildQuickVideoOptions(){
        if(!_quickVideo||_timeline is not {} timeline)return;
        foreach(var button in QuickVideoTabs.Children.OfType<Button>()){if(button.Tag is string tag){button.SetResourceReference(Control.BackgroundProperty,tag==_quickVideoTab?"Soft":"Surface");button.SetResourceReference(Control.ForegroundProperty,tag==_quickVideoTab?"AccentText":"Text");}}
        var project=timeline.Project;var clip=timeline.Selected;_quickShownClip=clip;_quickShownAudio=project.AudioTracks;
        _quickIn=_quickOut=null;_quickRange=null;_quickTrimDuration=null;
        var body=new StackPanel();var row=new WrapPanel();body.Children.Add(row);QuickVideoOptions.Content=body;
        void Label(string text)=>row.Children.Add(new TextBlock{Text=text,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(5,0,2,0)});
        void Add(string title,Action run,bool primary=false){var button=new Button{Content=title,MinHeight=34,Padding=new Thickness(10,4,10,4),Margin=new Thickness(3)};if(primary)button.SetResourceReference(StyleProperty,"Primary");button.Click+=(_,_)=>{if(!RequireLicense()||!VideoCanEdit||!ReferenceEquals(_timeline,timeline))return;try{run();}catch(Exception error){App.Log(error);SetStatus(error.Message);}};row.Children.Add(button);}
        void Note(string text){var note=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new Thickness(5,3,5,0)};note.SetResourceReference(TextBlock.ForegroundProperty,"Muted");body.Children.Add(note);}
        void Commit(Func<bool> action,bool timing=false){if(timing&&!QuickTimingAllowed())return;PauseVideoForEditing();if(action())CommitVideoEdit();else SetStatus("Không có thay đổi hoặc giá trị nằm ngoài phạm vi cho phép.");}
        if(_quickVideoTab=="trim"){
            Label("Bắt đầu (nguồn)");_quickIn=QuickField(VideoTimecode.Format(clip.Start));row.Children.Add(_quickIn);
            Label("Kết thúc (nguồn)");_quickOut=QuickField(VideoTimecode.Format(clip.End));row.Children.Add(_quickOut);
            Add("Đặt đầu (I)",()=>SetQuickTrimPoint(true));Add("Đặt cuối (O)",()=>SetQuickTrimPoint(false));Add("Phát vùng chọn",PlayQuickTrim);Add("Áp dụng cắt",ApplyQuickTrim,true);
            _quickRange=new QuickTrimBar{Height=47,Margin=new Thickness(4,4,4,0),ToolTip="Kéo hai tay nắm để xác định điểm đầu/cuối"};body.Children.Add(_quickRange);
            _quickRange.SetRange(clip.Start.TotalSeconds,clip.End.TotalSeconds,clip.Start.TotalSeconds,clip.End.TotalSeconds);
            _quickRange.RangeChanged+=(a,b)=>{_quickTrimSync=true;try{_quickIn.Text=VideoTimecode.Format(TimeSpan.FromSeconds(a));_quickOut.Text=VideoTimecode.Format(TimeSpan.FromSeconds(b));}finally{_quickTrimSync=false;}};
            _quickTrimDuration=new TextBlock{Margin=new Thickness(5,2,5,0)};_quickTrimDuration.SetResourceReference(TextBlock.ForegroundProperty,"AccentText");body.Children.Add(_quickTrimDuration);
            _quickIn.TextChanged+=(_,_)=>UpdateQuickTrimDuration();_quickOut.TextChanged+=(_,_)=>UpdateQuickTrimDuration();UpdateQuickTrimDuration();
            Note("Kéo hai tay nắm hoặc nhập HH:mm:ss.fff. Điểm cắt tính theo thời gian của clip nguồn. Chỉ áp dụng sau khi bấm nút.");
        }else if(_quickVideoTab=="split"){
            Add("Tách tại vạch phát (S)",()=>ExecuteVideoEdit("split"));Add("Xóa đoạn đã chọn",()=>ExecuteVideoEdit("delete-clip"));Add("Thêm MP4",()=>VideoAddClip_Click(this,new()));Add("Thêm từ thư viện",()=>_ = QuickMergeLibraryAsync());
            Note("Chọn clip trên timeline, kéo thả để đổi thứ tự. Xóa đoạn sẽ nối các đoạn còn lại; giữ nguyên các file nguồn.");
        }else if(_quickVideoTab=="audio"){
            var lanes=VideoAudioPlan.Create(project,File.Exists).Select(a=>a.Lane).Distinct().Where(l=>l!=VideoAudioLane.Music).ToArray();if(lanes.Length==0)lanes=[VideoAudioLane.Original];
            var lane=QuickPicker(lanes.Select(l=>l switch{VideoAudioLane.Microphone=>"Micro",VideoAudioLane.System=>"Tiếng máy",_=>"Âm thanh gốc"}).ToArray(),0,145);row.Children.Add(lane);
            var volume=QuickField("100",65);var fadeIn=QuickField("0",62);var fadeOut=QuickField("0",62);var mute=new CheckBox{Content="Tắt tiếng",VerticalAlignment=VerticalAlignment.Center};
            void Load(){var track=VideoAudioPlan.Settings(project,lanes[lane.SelectedIndex]);volume.Text=track.Volume.ToString(CultureInfo.InvariantCulture);fadeIn.Text=track.FadeIn.TotalSeconds.ToString(CultureInfo.InvariantCulture);fadeOut.Text=track.FadeOut.TotalSeconds.ToString(CultureInfo.InvariantCulture);mute.IsChecked=track.Muted;}
            Label("Âm lượng %");row.Children.Add(volume);Label("Fade in (s)");row.Children.Add(fadeIn);Label("Fade out (s)");row.Children.Add(fadeOut);row.Children.Add(mute);lane.SelectionChanged+=(_,_)=>Load();Load();
            Add("Áp dụng",()=>{if(!QuickNumber(volume.Text,out var v)||v<0||v>200||!QuickNumber(fadeIn.Text,out var a)||a<0||a>10||!QuickNumber(fadeOut.Text,out var b)||b<0||b>10){SetStatus("Âm lượng 0–200%, fade 0–10 giây.");return;}var current=VideoAudioPlan.Settings(timeline.Project,lanes[lane.SelectedIndex]);Commit(()=>timeline.SetAudio(current with{Volume=v,Muted=mute.IsChecked==true,FadeIn=TimeSpan.FromSeconds(a),FadeOut=TimeSpan.FromSeconds(b)}));},true);
            Note("Chỉ hiển thị các track âm thanh có nguồn. Giữ nguyên các track nhạc và thiết lập Studio.");
        }else if(_quickVideoTab=="speed"){
            double[] rates=[.25,.5,1,1.5,2,4];var speed=QuickPicker(rates.Select(x=>x.ToString(CultureInfo.InvariantCulture)+"×").ToArray(),Array.IndexOf(rates,clip.Timing.Speed),100);Label("Tốc độ đoạn");row.Children.Add(speed);
            Add("Áp dụng",()=>Commit(()=>timeline.SetMotion(timeline.Selected.Timing with{Speed=rates[speed.SelectedIndex]}),true),true);Note("Thay đổi tốc độ đầu ra của đoạn đang chọn; engine phối âm giữ cao độ bằng atempo.");
        }else if(_quickVideoTab=="crop"){
            var layout=clip.Layout??VideoClipLayout.Default;var aspect=QuickPicker(["Theo nguồn","16:9","9:16","1:1","4:3"],(int)project.Canvas.Aspect);row.Children.Add(aspect);
            var rotation=QuickPicker(["0°","90°","180°","270°"],layout.Rotation/90,78);row.Children.Add(rotation);
            var fields=new[]{layout.Left,layout.Top,layout.Right,layout.Bottom}.Select(v=>QuickField((v*100).ToString("0.##",CultureInfo.InvariantCulture),56)).ToArray();for(int i=0;i<4;i++){Label(new[]{"Trái %","Trên %","Phải %","Dưới %"}[i]);row.Children.Add(fields[i]);}
            var flip = new CheckBox { Content = "Lật ngang", IsChecked = layout.FlipHorizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6) };
            row.Children.Add(flip);
            Add("Vẽ vùng crop", () => { PauseVideoForEditing(); SetVideoTool(_videoTool == "Crop" ? null : "Crop"); UpdateVideoMarks(); SetStatus(_videoTool == "Crop" ? "Kéo vùng muốn giữ ngay trên video. Esc để hủy." : "Đã thoát vẽ vùng crop."); });
            Add("Đặt lại", () => Commit(() => timeline.SetCanvas(VideoCanvasLayout.Default, VideoClipLayout.Default)));
            Add("Áp dụng",()=>{var v=new double[4];for(int i=0;i<4;i++)if(!QuickNumber(fields[i].Text,out v[i])||v[i]<0||v[i]>95){SetStatus("Nhập tỷ lệ cắt 0–95%.");return;}var next=new VideoClipLayout(rotation.SelectedIndex*90,v[0]/100,v[1]/100,v[2]/100,v[3]/100,flip.IsChecked==true);Commit(()=>timeline.SetCanvas(project.Canvas with{Aspect=(VideoAspect)aspect.SelectedIndex},next));},true);Note("Kéo trực tiếp trên video hoặc nhập phần trăm theo từng cạnh.");
        }else if(_quickVideoTab=="frame"){
            Add("Khung trước",()=>StepQuickFrame(-1));Add("Khung sau",()=>StepQuickFrame(1));Add("Lưu PNG",()=>_ = TakeQuickSnapshotAsync("save"));Add("Sao chép ảnh",()=>_ = TakeQuickSnapshotAsync("copy"));Add("Lưu vào thư viện",()=>_ = TakeQuickSnapshotAsync("library"));
            var hold=QuickField(clip.Timing.Hold.TotalSeconds.ToString(CultureInfo.InvariantCulture),70);Label("Giữ cuối đoạn (s)");row.Children.Add(hold);Add("Áp dụng",()=>{if(QuickNumber(hold.Text,out var seconds)&&seconds>=0&&seconds<=10)Commit(()=>timeline.SetMotion(timeline.Selected.Timing with{Hold=TimeSpan.FromSeconds(seconds)}),true);else SetStatus("Thời gian giữ hình 0–10 giây.");},true);Note("Tách tại vị trí phát trước khi giữ cuối đoạn. Dùng ← → để tiến hoặc lùi theo timestamp của khung nguồn.");
        }
    }
    private void UpdateQuickTrimDuration(){if(_quickTrimDuration==null||_quickIn==null||_quickOut==null||_timeline==null)return;var clip=_timeline.Selected;if(QuickTime(_quickIn.Text,out var a)&&QuickTime(_quickOut.Text,out var b)&&a>=clip.Start&&b<=clip.End&&a<b){_quickTrimDuration.Text="Thời lượng vùng chọn: "+VideoTimecode.Format(clip.Timing.Playback(b-a));if(!_quickTrimSync)_quickRange?.SetRange(clip.Start.TotalSeconds,clip.End.TotalSeconds,a.TotalSeconds,b.TotalSeconds);}else _quickTrimDuration.Text="Chọn khoảng thời gian hợp lệ.";}
    private void SetQuickTrimPoint(bool start){if(_timeline is not {} t||_quickIn==null||_quickOut==null)return;PauseVideoForEditing();var source=t.Map(t.Project.Position).SourcePosition;(start?_quickIn:_quickOut).Text=VideoTimecode.Format(source);}
    private void ApplyQuickTrim(){if(!QuickTimingAllowed()||_timeline is not {} t||_quickIn==null||_quickOut==null)return;if(!QuickTime(_quickIn.Text,out var from)||!QuickTime(_quickOut.Text,out var to)){SetStatus("Điểm cắt không hợp lệ.");return;}PauseVideoForEditing();if(t.TrimRange(from,to,TimeSpan.FromSeconds(1d/Math.Max(1,t.Selected.SourceIndex==0&&(_videoItem?.Fps??0)>0?_videoItem!.Fps:30))))CommitVideoEdit();else SetStatus("Điểm cắt phải nằm trong đoạn hiện tại và giữ thời lượng hợp lệ.");}
    private void StepQuickFrame(int direction) => _ = StepQuickFrameAsync(direction);
    private bool HandleQuickVideoKey(KeyEventArgs e){if(Keyboard.Modifiers==ModifierKeys.None&&e.Key is Key.Left or Key.Right){StepQuickFrame(e.Key==Key.Left?-1:1);e.Handled=true;return true;}if(Keyboard.Modifiers==ModifierKeys.Shift&&e.Key is Key.Left or Key.Right){SkipVideo(e.Key==Key.Left?-10:10);e.Handled=true;return true;}if(Keyboard.Modifiers!=ModifierKeys.None)return false;if(e.Key is Key.I or Key.O){_quickVideoTab="trim";if(_quickIn==null)BuildQuickVideoOptions();SetQuickTrimPoint(e.Key==Key.I);}else if(e.Key==Key.S)ExecuteVideoEdit("split");else if(e.Key==Key.Escape){if(_videoTool=="Crop"){SetVideoTool(null);UpdateVideoMarks();}else QuickVideo_Click(this,e);}else return false;e.Handled=true;return true;}
    private async Task QuickMergeLibraryAsync(){if(_quickMergeBusy||!QuickTimingAllowed()||_timeline is not {} t)return;var list=new ListBox{SelectionMode=SelectionMode.Extended,DisplayMemberPath="Title",ItemsSource=_store.Items.Where(i=>i.IsVideo&&File.Exists(i.FilePath)).ToArray()};var window=new Window{Owner=this,Title="Thêm video từ thư viện",Width=520,Height=430,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};var dock=new DockPanel{Margin=new Thickness(14)};window.Content=dock;var add=new Button{Content="Thêm video đã chọn",MinHeight=36};DockPanel.SetDock(add,Dock.Bottom);dock.Children.Add(add);dock.Children.Add(list);add.Click+=(_,_)=>window.DialogResult=true;if(window.ShowDialog()!=true)return;var chosen=list.SelectedItems.OfType<MediaItem>().ToArray();_quickMergeBusy=true;try{PauseVideoForEditing();foreach(var item in chosen){var input=await VideoTrimExport.ReadInputAsync(item.FilePath);if(!ReferenceEquals(t,_timeline)||!VideoCanEdit||!_quickVideo)return;if(!t.Append(input))break;CommitVideoEdit();}}catch(Exception error){SetStatus(error.Message);}finally{_quickMergeBusy=false;}}
}
