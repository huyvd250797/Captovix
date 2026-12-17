using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media.Imaging;

namespace Captovix;
public sealed class MediaItem : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private string _title="";
    private BitmapSource? _thumbnail;
    private string _thumbnailStatus="Đang tải…";
    [JsonIgnore] public string ThumbnailStatus {get=>_thumbnailStatus;set{_thumbnailStatus=value;PropertyChanged?.Invoke(this,new(nameof(ThumbnailStatus)));}}
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Title {get=>_title;set{_title=value;PropertyChanged?.Invoke(this,new(nameof(Title)));PropertyChanged?.Invoke(this,new(nameof(LibraryTitle)));}}
    public string FilePath {get;set;}="";
    public DateTimeOffset Created {get;set;}=DateTimeOffset.Now;
    public bool IsVideo {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsLinkedVideo {get;set;}
    public CapturePixelEvidence? Capture {get;set;}
    public string[] Tags {get;set;}=[];
    public string Collection {get;set;}="";
    public bool Favorite {get;set;}
    public bool Protected {get;set;}
    public bool Pinned {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public long? WorkspaceOrder {get;set;}
    public string Notes {get;set;}="";
    public string[] ExtraCollections {get;set;}=[];
    [JsonIgnore] public string PinGlyph=>Pinned?"◆":"◇";
    [JsonIgnore] public string ProtectionGlyph=>Protected||Pinned?"⬡":"○";
    [JsonIgnore] public string FavoriteGlyph=>Favorite?"★":"☆";
    public void RefreshLabels(){foreach(var p in new[]{nameof(Tags),nameof(Collection),nameof(Favorite),nameof(FavoriteGlyph),nameof(Pinned),nameof(PinGlyph),nameof(Protected),nameof(ProtectionGlyph),nameof(Notes),nameof(ExtraCollections),nameof(LibraryFlags)})PropertyChanged?.Invoke(this,new(p));}
    public int Width {get;set;}
    public int Height {get;set;}
    public string Source {get;set;}="";
    public bool Microphone {get;set;}
    public bool SystemAudio {get;set;}
    public string? MicrophoneName {get;set;}
    public string? SystemAudioName {get;set;}
    public int Fps {get;set;}
    public RecordingCue[]? RecordingCues {get;set;}
    public double Seconds {get;set;}
    [JsonIgnore] public BitmapSource? Thumbnail {get=>_thumbnail;set{_thumbnail=value;PropertyChanged?.Invoke(this,new(nameof(Thumbnail)));}}
    public void RefreshDetails()=>PropertyChanged?.Invoke(this,new(nameof(Detail)));
    [JsonIgnore] public string Year=>Created.ToLocalTime().ToString("yyyy");
    [JsonIgnore] public string Month=>Created.ToLocalTime().ToString("MM/yyyy");
    [JsonIgnore] public string Day=>Created.ToLocalTime().ToString("dd/MM/yyyy");
    [JsonIgnore] public string LibraryDay {get{var d=Created.LocalDateTime.Date;return (d==DateTime.Today?"Hôm nay · ":d==DateTime.Today.AddDays(-1)?"Hôm qua · ":"")+d.ToString("dd/MM/yyyy");}}
    [JsonIgnore] public string LibraryTitle=>Title.StartsWith("Ảnh "+Created.LocalDateTime.ToString("dd-MM"),StringComparison.Ordinal)?Created.LocalDateTime.ToString("HH:mm:ss"):Title;
    [JsonIgnore] public string LibraryCaption=>IsVideo?$"Video · {TimeSpan.FromSeconds(Math.Max(0,Seconds)):g}":$"Ảnh · {Width}×{Height}";
    [JsonIgnore] public string LibraryFlags=>string.Join("  ",new[]{Pinned?"◆":"",Favorite?"★":"",Protected?"⬡":""}.Where(v=>v.Length>0));
    [JsonIgnore] public string Badge => IsVideo ? "▶ VIDEO" : "▧ ẢNH";
    [JsonIgnore] public string CompactDetail=>$"{Created:HH:mm} · {(IsVideo?$"{Seconds:F0}s":$"{Width}×{Height}")}";
    [JsonIgnore] public string Detail => $"{Created:dd/MM HH:mm} · {(IsVideo?$"{Seconds:F0} giây":$"{Width}×{Height}")}";
}
public sealed class AppSettings
{
    public bool ObjectSnap {get;set;}=true;
    public bool ObjectKeepRatio {get;set;}=true;
    public int ObjectAlignmentReference {get;set;}
    public int SourceMode {get;set;}
    public int Delay {get;set;}=0;
    public int Fps {get;set;}=30;
    public bool Cursor {get;set;}=true;
    public bool RecordingCursor {get;set;}=true;
    public bool Mic {get;set;}=false;
    public bool SystemAudio {get;set;}=true;
    public string? MicDevice {get;set;}
    public string? SystemAudioDevice {get;set;}
    public bool Hardware {get;set;}=true;
    public RecordingProfile? VideoProfile {get;set;}
    public bool HighlightRecordingClicks {get;set;}=true;
    public string Display {get;set;}="";
}
public sealed partial class MediaStore
{
    private static readonly JsonSerializerOptions Json = new(){WriteIndented=true};
    public string Root {get;private set;}=Path.Combine(App.DataRoot,"Media");
    private string? _locationError;
    public void SetMediaRoot(string folder){string candidate=Path.GetFullPath(folder),program=Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar);if(candidate.Equals(program,StringComparison.OrdinalIgnoreCase)||candidate.StartsWith(program+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException("Chọn thư mục ngoài thư mục chương trình để giữ media khi cập nhật.");var path=MediaLocation.Validate(folder);MediaLocation.Save(App.DataRoot,path);Root=path;_locationError=null;}
    public string Metadata => Path.Combine(App.DataRoot,"library.json");
    public string SettingsPath => Path.Combine(App.DataRoot,"settings.json");
    public ObservableCollection<MediaItem> Items {get;}=[];
    public string? StartupWarning {get;private set;}
    public bool DestructiveChangesAllowed {get;private set;}=true;
    internal void SuspendDestructiveChanges()=>DestructiveChangesAllowed=false;
    public MediaStore()
    {
        // Migrate only lightweight metadata. Existing media remain at their original paths.
        try{if(!App.IsTestProcess)DataMigration.ImportLegacy(App.DataRoot,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HuyVo","CaptureFoundation"));}
        catch(Exception ex){App.Log(ex);StartupWarning="Chưa nhập được lịch sử V0.1. Thư mục dữ liệu cũ vẫn giữ nguyên.\n"+ex.Message;}
        try{Root=MediaLocation.Load(App.DataRoot);Directory.CreateDirectory(Root);}catch(Exception ex){_locationError="Không truy cập được thư mục media. Hãy chọn lại thư mục lưu. "+ex.Message;StartupWarning=_locationError;App.Log(ex);}
        try{
            var loaded=LibraryMetadataRecovery.Load(Metadata,out bool recovered,out bool degraded);foreach(var i in loaded)Items.Add(i);
            if(recovered)StartupWarning="Đã phục hồi metadata từ bản lưu hợp lệ. Kiểm tra thư viện trước khi xóa nội dung.";
            if(degraded||File.Exists(Metadata+".review-required")){DestructiveChangesAllowed=false;StartupWarning="Metadata mới nhất không còn đáng tin cậy. Đang quét phục hồi media; tạm khóa ghi/xóa/tự dọn. Giữ các bản metadata lỗi để phục hồi thủ công.";AtomicWrite(Metadata+".review-required","Review recovered library before enabling deletion.");}
        }catch(Exception ex){DestructiveChangesAllowed=false;StartupWarning="Không đọc được metadata; tạm khóa xóa/tự dọn. "+ex.Message;App.Log(ex);}
        try{if(DestructiveChangesAllowed)RecoverTrash();}catch(Exception ex){DestructiveChangesAllowed=false;StartupWarning="Còn giao dịch xóa cần khôi phục: "+ex.Message;App.Log(ex);}
        try{if(DestructiveChangesAllowed)RetentionBatch.Recover(this);}catch(Exception error){DestructiveChangesAllowed=false;App.Log(error);StartupWarning="Chưa khôi phục xong phiên tự dọn thư viện: "+error.Message;}
        // Recover media committed before a crash between file completion and metadata commit.
        try{
        var knownPaths=Items.Select(i=>i.FilePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        try{knownPaths.UnionWith(LibraryRetentionSettings.Load(App.DataRoot).RemovedSourcePaths??[]);}catch(Exception error){App.Log(error);}
        foreach(var path in (_locationError==null?Directory.EnumerateFiles(Root):Enumerable.Empty<string>()).Where(p=>System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(p),@"^\d{8}-\d{6}-\d{3}-[0-9a-f]{6}\.(png|mp4)$",System.Text.RegularExpressions.RegexOptions.IgnoreCase)))
            if(knownPaths.Add(path))Items.Insert(0,new(){FilePath=path,Title=Path.GetFileNameWithoutExtension(path),IsVideo=Path.GetExtension(path)==".mp4",Created=File.GetCreationTime(path),Source="Khôi phục từ ổ đĩa"});
        }catch(Exception ex){_locationError="Không đọc được thư mục media. Hãy chọn lại thư mục lưu. "+ex.Message;StartupWarning=_locationError;App.Log(ex);}
        foreach(var i in Items.OrderByDescending(i=>i.Created).Take(30))RequestThumbnail(i);
    }
    public static BitmapSource LoadImage(string path,int decodeWidth=0)
    {
        var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;
        if(decodeWidth>0)bitmap.DecodePixelWidth=decodeWidth;
        using var s=RecoveryFiles.OpenReadSnapshot(path);bitmap.StreamSource=s;bitmap.EndInit();bitmap.Freeze();return bitmap;
    }
    public void TryThumbnail(MediaItem i)=>RequestThumbnail(i);
    public string NewPath(bool video) {if(!DestructiveChangesAllowed)throw new IOException("Thư viện cần phục hồi metadata trước khi ghi nội dung mới.");if(_locationError!=null)throw new IOException(_locationError);Directory.CreateDirectory(Root);return Path.Combine(Root,$"{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid().ToString("N")[..6]}{(video?".mp4":".png")}");}
    public void Add(MediaItem item){if(!DestructiveChangesAllowed)throw new IOException("Thư viện cần phục hồi metadata.");TryThumbnail(item);Items.Insert(0,item);try{Save();}catch{Items.Remove(item);throw;}}
    public void CommitRecording(string pending,MediaItem item)
    {
        if(!DestructiveChangesAllowed)throw new IOException("Thư viện cần phục hồi metadata.");
        var moves=new List<(string Pending,string Final)>();
        try{
            foreach(bool system in new[]{false,true}){
                string source=RecordingAudioFiles.PathFor(pending,system);
                if(File.Exists(source))Move(source,RecordingAudioFiles.PathFor(item.FilePath,system));
            }
            string cues=RecordingPresenter.PathFor(pending);
            if(File.Exists(cues))Move(cues,RecordingPresenter.PathFor(item.FilePath));
            string camera=RecordingCamera.PathFor(pending),cameraMetadata=RecordingCamera.MetadataFor(pending);
            if(File.Exists(cameraMetadata)&&File.Exists(camera)){
                Move(camera,RecordingCamera.PathFor(item.FilePath));
                Move(cameraMetadata,RecordingCamera.MetadataFor(item.FilePath));
            }
            Move(pending,item.FilePath);
            Items.Insert(0,item);
            Save();
        }catch{
            Items.Remove(item);
            foreach(var move in moves.AsEnumerable().Reverse())File.Move(move.Final,move.Pending);
            throw;
        }
        void Move(string source,string destination){
            File.Move(source,destination);
            moves.Add((source,destination));
        }
        TryThumbnail(item);
    }
    private void RecoverTrash(){
        foreach(var tx in MediaTrash.PendingTransactions(App.DataRoot)){
            var items=JsonSerializer.Deserialize<MediaItem[]>(tx.Receipt.Metadata)??throw new InvalidDataException("Invalid trash metadata.");
            MediaTrash.RollbackFiles(tx.Receipt,tx.Operation);
            if(tx.Operation=="delete"){foreach(var item in items)if(!Items.Any(i=>i.Id==item.Id))Items.Add(item);}
            else if(tx.Operation=="restore"){foreach(var item in Items.Where(i=>items.Any(old=>old.Id==i.Id)).ToArray())Items.Remove(item);}
            else throw new InvalidDataException("Invalid trash operation.");
            Save();MediaTrash.FinishRollback(tx.Receipt);
        }
    }
    public void Save(){
        if(!DestructiveChangesAllowed)throw new IOException("Thư viện đang cần kiểm tra phục hồi metadata; chưa ghi thay đổi.");
        var content=JsonSerializer.Serialize(Items,Json);LibraryMetadataRecovery.Parse(content);
        if(File.Exists(Metadata))LibraryMetadataRecovery.Rotate(Metadata);
        AtomicWrite(Metadata+".backup-stale","A newer metadata commit may exist.");
        AtomicWrite(Metadata,content);
        // Keep a mirror of the latest successful commit, including deletions.
        try{AtomicWrite(Metadata+".bak.1",content);File.Delete(Metadata+".backup-stale");}catch(Exception ex){App.Log(ex);}
    }
    public AppSettings LoadSettings(){try{return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath))??new();}catch{return new();}}
    public void SaveSettings(AppSettings s)=>AtomicWrite(SettingsPath,JsonSerializer.Serialize(s,Json));
    public static void AtomicWrite(string path,string content){Directory.CreateDirectory(Path.GetDirectoryName(path)!);var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{using(var fs=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){var bytes=System.Text.Encoding.UTF8.GetBytes(content);fs.Write(bytes);fs.Flush(true);}File.Move(temp,path,true);}finally{if(File.Exists(temp))File.Delete(temp);}}
}
