using System.IO;
using System.Windows;
using System.Windows.Controls;
namespace Captovix;
public partial class MainWindow
{
    private void OpenPendingRecordings()
    {
        if(_busy||!RequireLicense())return;
        var dialog=new Window{Owner=_settingsDialog??this,Title="Phục hồi bản quay dang dở",Width=660,Height=440,MinWidth=440,MinHeight=320,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};dialog.SetResourceReference(StyleProperty,typeof(Window));
        var root=new DockPanel{Margin=new Thickness(16)};dialog.Content=root;
        var intro=new TextBlock{Text="Chỉ nhập lại MP4 có cấu trúc và thời lượng hợp lệ. File pending gốc và tệp âm thanh/webcam phụ được giữ nguyên; không sửa file MP4 bị hỏng.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};DockPanel.SetDock(intro,Dock.Top);root.Children.Add(intro);
        var footer=new StackPanel();DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
        var status=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,8)};footer.Children.Add(status);
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};footer.Children.Add(actions);var close=new Button{Content="Đóng"};var recover=new Button{Content="Kiểm tra & nhập bản sao",IsEnabled=false};actions.Children.Add(close);actions.Children.Add(recover);close.Click+=(_,_)=>dialog.Close();
        var list=new ListBox{DisplayMemberPath="Name"};root.Children.Add(list);
        bool working=false;dialog.Closing+=(_,e)=>{if(working)e.Cancel=true;};
        try{list.ItemsSource=Directory.EnumerateFiles(_store.Root,"*.pending.mp4",SearchOption.TopDirectoryOnly).Select(p=>new FileInfo(p)).Where(f=>!f.Attributes.HasFlag(FileAttributes.ReparsePoint)).OrderByDescending(f=>f.LastWriteTime).ToArray();if(list.Items.Count==0)status.Text="Không tìm thấy bản quay dang dở trong thư mục lưu hiện tại.";}catch(Exception ex){status.Text="Không đọc được thư mục: "+ex.Message;}
        list.SelectionChanged+=(_,_)=>recover.IsEnabled=!working&&list.SelectedItem is FileInfo;
        recover.Click+=async(_,_)=>{
            if(working||_busy||list.SelectedItem is not FileInfo file)return;
            working=true;recover.IsEnabled=close.IsEnabled=list.IsEnabled=false;string? temporary=null;
            try{
                string source=file.FullName;if(!SafeStorage.Plain(source)||!SafeStorage.Within(_store.Root,source))throw new IOException("Đường dẫn nguồn không an toàn.");
                string final=_store.NewPath(true);temporary=Path.ChangeExtension(final,".recovering.mp4");
                long length=file.Length;if(RecordingProfile.AvailableBytes(final) is long free&&free<length+1048576)throw new IOException("Không đủ dung lượng để tạo bản sao.");
                status.Text="Đang sao chép và kiểm tra MP4…";
                await Task.Run(()=>{using var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read);using var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None);input.CopyTo(output);output.Flush(true);if(input.Length!=output.Length)throw new IOException("Kích thước bản sao không khớp.");});
                var info=await RecordingMedia.VerifyAsync(temporary,CancellationToken.None);double fps=await Task.Run(()=>RecordingFrameRate.Read(temporary));
                if(_busy||!LicenseRuntime.Full)throw new IOException("Phiên làm việc đã thay đổi; chưa nhập video.");
                File.Move(temporary,final);temporary=null;
                var item=new MediaItem{FilePath=final,Title="Video phục hồi "+DateTime.Now.ToString("dd-MM HH:mm:ss"),IsVideo=true,Width=info.Width,Height=info.Height,Seconds=info.Duration.TotalSeconds,Fps=(int)Math.Round(fps),Source="Phục hồi MP4 pending"};
                _store.Add(item);status.Text="Đã nhập bản sao vào thư viện. File pending gốc vẫn được giữ nguyên.";
            }catch(Exception ex){status.Text="Chưa phục hồi: "+ex.Message+". File nguồn được giữ nguyên.";App.Log(ex);}
            finally{if(temporary!=null)try{File.Delete(temporary);}catch(Exception ex){App.Log(ex);}working=false;recover.IsEnabled=close.IsEnabled=list.IsEnabled=true;}
        };dialog.ShowDialog();
    }
}
