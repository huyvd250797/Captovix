using System.IO;
using System.Windows;
using System.Windows.Controls;
namespace Captovix;
internal sealed record QuickExportOptions(int Height=0,int Fps=0,string Codec="libx264",int Quality=14,bool Audio=true)
{
    internal bool Default=>Height==0&&Fps==0&&Codec=="libx264"&&Quality==14&&Audio;
    internal string[] Arguments(string input,string output){
        var args=new List<string>{"-i",input,"-map","0:v:0"};
        if(Height>0)args.AddRange(["-vf",$"scale=-2:{Height}:flags=lanczos,setsar=1"]);
        if(Fps>0)args.AddRange(["-r",Fps.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
        args.AddRange(["-c:v",Codec,"-preset","fast","-crf",Quality.ToString(System.Globalization.CultureInfo.InvariantCulture),"-pix_fmt","yuv420p"]);
        if(Codec=="libx265")args.AddRange(["-tag:v","hvc1"]);
        if(Audio)args.AddRange(["-map","0:a?","-c:a","aac","-b:a","192k"]);else args.Add("-an");
        args.AddRange(["-movflags","+faststart",output]);return args.ToArray();
    }
}
public partial class MainWindow
{
    private QuickExportOptions _studioExportOptions=new();
    private QuickExportOptions? ChooseQuickExport(VideoProject project, VideoRange[] clips){
        var dialog=new Window{Owner=this,Title="Captovix · Xuất video",Width=530,Height=540,MinHeight=400,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,ResizeMode=ResizeMode.CanResize};
        var root=new DockPanel{Margin=new Thickness(18)};dialog.Content=root;var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
        var cancel=new Button{Content="Hủy",MinWidth=90,Height=36,IsCancel=true};var apply=new Button{Content="Tiếp tục · Xuất MP4",MinWidth=140,Height=36,IsDefault=true};apply.SetResourceReference(StyleProperty,"Primary");apply.Click+=(_,_)=>dialog.DialogResult=true;footer.Children.Add(cancel);footer.Children.Add(apply);
        var body=new StackPanel();root.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});body.Children.Add(new TextBlock{Text="Xuất video",FontSize=22,FontWeight=FontWeights.SemiBold,Margin=new Thickness(4,0,4,6)});
        var info=new TextBlock{Text="Xuất bản sao MP4 · giữ nguyên nguồn và dự án",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,0,4,12)};info.SetResourceReference(TextBlock.ForegroundProperty,"Muted");body.Children.Add(info);
        ComboBox Field(string label,string[] values){body.Children.Add(new TextBlock{Text=label,Margin=new Thickness(4,3,4,0)});var picker=QuickPicker(values,0);picker.Width=double.NaN;picker.Height=36;body.Children.Add(picker);return picker;}
        var height=Field("Độ phân giải theo chiều cao",["Theo nguồn / canvas","720 px","1080 px","1440 px","2160 px"]);var fps=Field("Tốc độ khung hình",["Theo nguồn","24 FPS","30 FPS","60 FPS"]);var codec=Field("Codec",["H.264 · tương thích rộng","H.265 · cần thiết bị hỗ trợ"]);var quality=Field("Chất lượng",["Cao / mặc định","Tối đa","Cân bằng","Tiết kiệm"]);
        var audio=new CheckBox{Content="Bao gồm âm thanh",IsChecked=true,Margin=new Thickness(4,8,4,4)};body.Children.Add(audio);
        var tip=new TextBlock{Text="",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};tip.SetResourceReference(TextBlock.ForegroundProperty,"Muted");body.Children.Add(tip);
        var duration = TimeSpan.FromTicks(clips.Sum(clip => clip.Duration.Ticks));
        void Estimate()
        {
            int px = new[] { 0, 720, 1080, 1440, 2160 }[height.SelectedIndex];
            int rate = new[] { 0, 24, 30, 60 }[fps.SelectedIndex];
            bool original = px == 0 && rate == 0 && codec.SelectedIndex == 0 && quality.SelectedIndex == 0 && audio.IsChecked == true;
            bool exact = original && VideoExportIdentity.CanCopy(project, clips);
            double estimate;
            if (exact)
                estimate = new FileInfo(project.Input(clips[0].SourceIndex).Path).Exists
                    ? new FileInfo(project.Input(clips[0].SourceIndex).Path).Length : 0;
            else
            {
                var factor = new[] { 1.25, 1.8, .8, .38 }[quality.SelectedIndex];
                double lines = px == 0 ? Math.Max(360, _videoItem?.Height ?? 1080) : px;
                double speed = rate == 0 ? Math.Max(1, _videoItem?.Fps ?? 30) : rate;
                double bitrate = 5_500_000 * Math.Pow(lines / 1080, 1.7) * Math.Pow(speed / 30, .62) *
                    factor * (codec.SelectedIndex == 1 ? .72 : 1) + (audio.IsChecked == true ? 192_000 : 0);
                estimate = duration.TotalSeconds * bitrate / 8;
            }
            string volume = exact ? $"{estimate / 1048576:0.#} MB" :
                $"khoảng {estimate * .55 / 1048576:0.#}–{estimate * 1.65 / 1048576:0.#} MB";
            var mode = exact ? "Sao chép nguyên tệp" : original ? "Tự kiểm tra khả năng sao chép luồng" : "Mã hóa theo thông số đã chọn";
            tip.Text = $"{mode} · {VideoTimecode.Format(duration, false)} · {volume}";
        }
        foreach (var picker in new[] { height, fps, codec, quality }) picker.SelectionChanged += (_, _) => Estimate();
        audio.Checked += (_, _) => Estimate();
        audio.Unchecked += (_, _) => Estimate();
        if(_videoStudio){
            height.SelectedIndex=Math.Max(0,Array.IndexOf(new[]{0,720,1080,1440,2160},_studioExportOptions.Height));
            fps.SelectedIndex=Math.Max(0,Array.IndexOf(new[]{0,24,30,60},_studioExportOptions.Fps));
            codec.SelectedIndex=_studioExportOptions.Codec=="libx265"?1:0;
            quality.SelectedIndex=Math.Max(0,Array.IndexOf(new[]{14,10,20,27},_studioExportOptions.Quality));
            audio.IsChecked=_studioExportOptions.Audio;
        }
        Estimate();
        if(dialog.ShowDialog()!=true)return null;
        var result=new QuickExportOptions(new[]{0,720,1080,1440,2160}[height.SelectedIndex],new[]{0,24,30,60}[fps.SelectedIndex],codec.SelectedIndex==0?"libx264":"libx265",new[]{14,10,20,27}[quality.SelectedIndex],audio.IsChecked==true);
        if(_videoStudio)_studioExportOptions=result;
        return result;
    }
    private static async Task ExportQuickProjectAsync(VideoProject project,string destination,VideoRange[] clips,TimeSpan at,QuickExportOptions options,IProgress<double> progress,CancellationToken token,bool smart,Action<double>? encoderSpeed){
        if(project.Inputs.Select(i=>i.Path).Concat(project.Cameras.Values.Select(c=>c.Path)).Any(p=>SamePath(p,destination)))throw new IOException("Không được ghi đè nguồn video.");
        if (options.Default)
        {
            if (smart && !VideoExportIdentity.CanCopy(project, clips) &&
                await VideoSmartExport.TryStreamCopyAsync(project, destination, clips, progress, token)) return;
            await VideoTrimExport.ExportAsync(project, destination, clips, at, progress, token, encoderSpeed);
            return;
        }
        var ffmpeg=VideoTrimExport.FindFfmpeg()??throw new IOException("Thiếu FFmpeg để xuất tùy chỉnh.");var work=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(destination))!,".captovix-quick-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(work);
        try{var rendered=Path.Combine(work,"render.mp4");var output=Path.Combine(work,"output.mp4");var duration=TimeSpan.FromTicks(clips.Sum(c=>c.Duration.Ticks));
            await VideoTrimExport.ExportAsync(project,rendered,clips,at,new Progress<double>(v=>progress.Report(v*.75)),token,encoderSpeed);
            await VideoTrimExport.RunFfmpegAsync(ffmpeg,options.Arguments(rendered,output),duration,v=>progress.Report(75+v*24),token,"Không xuất được MP4 tùy chỉnh.",encoderSpeed:encoderSpeed);
            RecordingContainer.Verify(output);var metadata=await VideoProbe.ReadAsync(output,token);if((metadata.Duration-duration).Duration()>TimeSpan.FromSeconds(.25)||options.Height>0&&metadata.Height!=options.Height||options.Fps>0&&Math.Abs(metadata.Fps-options.Fps)>.2)throw new IOException("Thông số video đầu ra không khớp.");
            token.ThrowIfCancellationRequested();File.Move(output,destination,true);progress.Report(100);
        }finally{try{Directory.Delete(work,true);}catch(Exception error) when(error is IOException or UnauthorizedAccessException){App.Log(error);}}
    }
}
