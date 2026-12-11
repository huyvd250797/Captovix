using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
namespace Captovix;

public partial class MainWindow
{
    private sealed record StorageSchedule(bool Enabled=false,string Folder="",int Days=7,DateTime? LastSuccess=null,DateTime? LastAttempt=null);
    private StorageSchedule _storageSchedule=new();
    private bool _storageTrashOpen;
    private readonly DispatcherTimer _storageBackupTimer=new(DispatcherPriority.Background){Interval=TimeSpan.FromMinutes(5)};
    private string StorageSchedulePath=>Path.Combine(App.DataRoot,"storage-schedule.json");
    private void InitializeStorageSchedule(){
        if(App.IsTestProcess)return;
        try{if(File.Exists(StorageSchedulePath))_storageSchedule=JsonSerializer.Deserialize<StorageSchedule>(File.ReadAllText(StorageSchedulePath))??new();_storageBackupTimer.Tick+=async(_,_)=>await RunScheduledStorageBackup();_storageBackupTimer.Start();}catch(Exception ex){App.Log(ex);}
    }
    private void SaveStorageSchedule(StorageSchedule value){MediaStore.AtomicWrite(StorageSchedulePath,JsonSerializer.Serialize(value));_storageSchedule=value;}
    private async Task RunScheduledStorageBackup(){
        var s=_storageSchedule;var today=DateTime.Today;if(!s.Enabled||s.Days is <1 or >365||string.IsNullOrWhiteSpace(s.Folder)||s.LastAttempt?.Date==today||(s.LastSuccess is {} last&&today<last.Date.AddDays(s.Days))||!Directory.Exists(s.Folder)||_busy||_smartLibraryOpen||_storageTrashOpen||_settingsDialog!=null||_updateApplying||_exportInProgress||_libraryTransferBusy||_bar!=null||_session?.Dirty==true||!_store.DestructiveChangesAllowed)return;
        try{SaveStorageSchedule(s with{LastAttempt=today});await CreateStorageBackup(s.Folder);SaveStorageSchedule(_storageSchedule with{LastSuccess=DateTime.Now});SetStatus("Đã hoàn thành sao lưu tự động.");}catch(Exception ex){App.Log(ex);SetStatus("Sao lưu tự động chưa thành công: "+ex.Message);}
    }
    private async Task<string> CreateStorageBackup(string parent){
        if(_busy||_updateApplying||_exportInProgress||_libraryTransferBusy||!_store.DestructiveChangesAllowed||MediaTrash.HasPending(App.DataRoot)||File.Exists(Path.Combine(App.DataRoot,"retention-pending.json"))||!FlushEdits()||!FlushVideoProject())throw new IOException("Chưa thể sao lưu: kết thúc phiên làm việc và phục hồi dữ liệu trước.");
        _store.Save();SetBusy(true);WorkspaceGrid.IsEnabled=false;_captureCancellation=new();try{return await Task.Run(()=>StorageSnapshot.Create(App.DataRoot,parent,_captureCancellation.Token));}finally{_captureCancellation.Dispose();_captureCancellation=null;WorkspaceGrid.IsEnabled=true;SetBusy(false);if(_exitRequested)_=Dispatcher.BeginInvoke(RequestExit);}
    }
    private FrameworkElement BuildSafeStorageActions(){
        var panel=new StackPanel{Margin=new(0,10,0,12)};panel.Children.Add(new TextBlock{Text="Trung tâm lưu trữ & phục hồi",FontSize=20,FontWeight=FontWeights.SemiBold});
        panel.Children.Add(new TextBlock{Text="Sao lưu đầy đủ thư viện và dự án video sang thư mục riêng, kiểm tra SHA256. Bản sao chứa ảnh gốc chưa che, không bao gồm KEY. Phục hồi ra thư mục độc lập, không ghi đè dữ liệu đang dùng.",TextWrapping=TextWrapping.Wrap,Margin=new(0,6,0,8)});
        var bar=new WrapPanel();panel.Children.Add(bar);var status=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new(0,8,0,8)};var result=new ListBox{MaxHeight=200,Visibility=Visibility.Collapsed};
        Button Add(string title){var b=new Button{Content=title,Margin=new(0,0,6,6)};bar.Children.Add(b);return b;}
        var trash=Add("Thùng rác Captovix");var backup=Add("Tạo backup đầy đủ");var verify=Add("Kiểm tra backup");var recover=Add("Phục hồi sang thư mục mới");var scan=Add("Kiểm tra toàn vẹn");var duplicates=Add("Tìm file trùng SHA256");var location=Add("Đổi nơi lưu media mới");
        panel.Children.Add(status);panel.Children.Add(result);
        string? Pick(string title){var d=new OpenFolderDialog{Title=title,Multiselect=false};return d.ShowDialog(_settingsDialog??this)==true?d.FolderName:null;}
        async Task Run(Func<Task<string>> action){if(_busy||_updateApplying)return;panel.IsEnabled=false;var owner=_settingsDialog;if(owner!=null)owner.IsEnabled=false;status.Text="Đang xử lý…";result.Visibility=Visibility.Collapsed;try{status.Text=await action();}catch(Exception ex){App.Log(ex);status.Text="Chưa hoàn thành: "+ex.Message;}finally{panel.IsEnabled=true;if(owner!=null)owner.IsEnabled=true;}}
        trash.Click+=(_,_)=>OpenStorageTrash(_settingsDialog??this);
        backup.Click+=async(_,_)=>{if(Pick("Chọn thư mục chứa bản sao lưu") is {} p)await Run(async()=>"Đã tạo và kiểm tra backup: "+await CreateStorageBackup(p));};
        verify.Click+=async(_,_)=>{if(Pick("Chọn thư mục Captovix-backup") is {} p)await Run(async()=>{var m=await Task.Run(()=>StorageSnapshot.Verify(p));return $"SHA256 hợp lệ · {m.Files.Count} tệp · {StorageMaintenance.Size(m.Files.Sum(f=>f.Bytes))}";});};
        recover.Click+=async(_,_)=>{if(Pick("Chọn thư mục backup") is not {} p||Pick("Chọn thư mục đích phục hồi độc lập") is not {} dest)return;await Run(async()=>"Đã phục hồi ra: "+await Task.Run(()=>StorageSnapshot.RecoverToFolder(p,dest)));};
        async Task Scan(bool dup){await Run(async()=>{var items=_store.Items.ToArray();var issues=await Task.Run(()=>SafeStorage.Scan(items,App.DataRoot,dup));result.ItemsSource=issues.Select(i=>$"{i.Kind}: {i.Path} · {i.Detail}").ToArray();result.Visibility=Visibility.Visible;return $"{items.Length} nội dung · {issues.Length} phát hiện. Không tự xóa hoặc sửa dữ liệu.";});}
        scan.Click+=async(_,_)=>await Scan(false);duplicates.Click+=async(_,_)=>await Scan(true);
        location.Click+=(_,_)=>ChooseMediaFolder_Click(this,new());
        panel.Children.Add(new TextBlock{Text="Sao lưu tự động",FontWeight=FontWeights.SemiBold,Margin=new(0,12,0,4)});var enabled=new CheckBox{Style=(Style)FindResource("SettingsToggle"),Content="Bật sao lưu tự động khi Captovix rảnh",IsChecked=_storageSchedule.Enabled};panel.Children.Add(enabled);var folder=new TextBox{Text=_storageSchedule.Folder,IsReadOnly=true};panel.Children.Add(folder);var browse=new Button{Content="Chọn thư mục backup"};panel.Children.Add(browse);browse.Click+=(_,_)=>{if(Pick("Chọn thư mục lưu backup tự động") is {} p)folder.Text=p;};var days=new TextBox{Text=_storageSchedule.Days.ToString(),Width=80,HorizontalAlignment=HorizontalAlignment.Left};panel.Children.Add(new TextBlock{Text="Chu kỳ (ngày, 1–365)"});panel.Children.Add(days);var save=new Button{Content="Lưu lịch sao lưu"};panel.Children.Add(save);save.Click+=(_,_)=>{try{if(!int.TryParse(days.Text,out int n)||n is <1 or >365)throw new IOException("Chu kỳ 1–365 ngày.");if(enabled.IsChecked==true&&(!Path.IsPathFullyQualified(folder.Text)||!Directory.Exists(folder.Text)||!SafeStorage.Plain(folder.Text)||SafeStorage.Within(App.DataRoot,folder.Text)||SafeStorage.Same(App.DataRoot,folder.Text)))throw new IOException("Chọn thư mục ngoài dữ liệu Captovix, đang kết nối.");SaveStorageSchedule(_storageSchedule with{Enabled=enabled.IsChecked==true,Folder=folder.Text,Days=n,LastAttempt=null});status.Text="Đã lưu lịch; chỉ chạy khi ứng dụng đang hoạt động và rảnh. Không tự xóa bản sao cũ.";}catch(Exception ex){status.Text=ex.Message;}};
        return panel;
    }
    private void OpenStorageTrash(Window owner){
        if(_busy||_updateApplying)return;var dialog=new Window{Owner=owner,Title="Captovix · Thùng rác",Width=Math.Min(850,SystemParameters.WorkArea.Width-32),Height=Math.Min(560,SystemParameters.WorkArea.Height-32),WindowStartupLocation=WindowStartupLocation.CenterOwner};var root=new DockPanel{Margin=new(16)};dialog.Content=root;var header=new StackPanel();DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);header.Children.Add(new TextBlock{Text="Thùng rác Captovix",FontSize=23,FontWeight=FontWeights.SemiBold});header.Children.Add(new TextBlock{Text="Khôi phục theo cả lần xóa, kể cả sau khi khởi động lại. Không ghi đè file đang có. Thùng rác Windows cũ được quản lý riêng.",TextWrapping=TextWrapping.Wrap,Margin=new(0,6,0,10)});
        var footer=new StackPanel();DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);var message=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new(0,8,0,8),MaxHeight=90};footer.Children.Add(message);var actions=new WrapPanel();footer.Children.Add(actions);var refresh=new Button{Content="Làm mới"};var restore=new Button{Content="Khôi phục lần xóa đã chọn"};actions.Children.Add(refresh);actions.Children.Add(restore);var recycle=new Button{Content="Chuyển sang thùng rác Windows"};actions.Children.Add(recycle);var list=new ListBox{DisplayMemberPath="Label"};root.Children.Add(list);
        void Load(){try{var data=SafeStorage.Trash(App.DataRoot);list.ItemsSource=data.Rows;message.Text=$"{data.Rows.Length} lần xóa · {StorageMaintenance.Size(data.Rows.Sum(r=>r.Bytes))}"+(data.Errors.Length>0?"\nCần kiểm tra: "+string.Join("; ",data.Errors.Take(3)):"");recycle.IsEnabled=restore.IsEnabled=_store.DestructiveChangesAllowed&&data.Rows.Length>0;}catch(Exception ex){message.Text=ex.Message;recycle.IsEnabled=restore.IsEnabled=false;}}
        refresh.Click+=(_,_)=>Load();restore.Click+=(_,_)=>{if(list.SelectedItem is not SafeTrashRow row)return;if(AppDialog.Show(dialog,$"Khôi phục {row.Items.Length} nội dung về vị trí gốc? Nội dung hết hạn có thể bị tự dọn lại nếu chưa đánh dấu bảo vệ.","Khôi phục",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;_libraryRefreshHold++;try{int count=SafeStorage.Restore(_store,row.Receipt.Folder,r=>RunTrashTransfer(dialog,"Đang khôi phục",(token,progress)=>{MediaTrash.StageRestore(r,token,progress);return true;}));_lastDeleted=null;Load();message.Text=$"Đã khôi phục {count} nội dung và metadata.";}catch(Exception ex){App.Log(ex);message.Text="Chưa khôi phục: "+ex.Message;}finally{_libraryRefreshHold--;RefreshLibrary();}};
        recycle.Click+=(_,_)=>{if(list.SelectedItem is not SafeTrashRow row)return;if(AppDialog.Show(dialog,"Chuyển cả lần xóa sang thùng rác Windows? Không còn phục hồi trực tiếp trong Captovix. Windows có thể xóa vĩnh viễn nếu vượt giới hạn hoặc theo cấu hình hệ thống.","Chuyển thùng rác",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;try{SafeStorage.SendTrashToWindows(_store,row.Receipt.Folder);Load();message.Text="Đã chuyển sang thùng rác Windows.";}catch(Exception ex){message.Text=ex.Message;}};
        Load();_storageTrashOpen=true;try{dialog.ShowDialog();}finally{_storageTrashOpen=false;}
    }
}
