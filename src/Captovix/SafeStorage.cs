using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace Captovix;

public sealed record StorageIssue(string Kind,string Path,string Detail);
public sealed record SafeTrashRow(TrashReceipt Receipt,MediaItem[] Items,DateTime Created,long Bytes)
{
    public string Label=>$"{Created.ToLocalTime():dd/MM/yyyy HH:mm} · {Items.Length} nội dung · {StorageMaintenance.Size(Bytes)} · {string.Join(", ",Items.Take(3).Select(i=>i.Title))}";
}
public static class SafeStorage
{
    internal static bool Plain(string path){for(string? p=Path.GetFullPath(path);p!=null;p=Path.GetDirectoryName(p))if((File.Exists(p)||Directory.Exists(p))&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return false;return true;}
    internal static string Hash(string path){using var s=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(s));}
    internal static bool Same(string a,string b)=>Path.GetFullPath(a).Equals(Path.GetFullPath(b),StringComparison.OrdinalIgnoreCase);
    internal static bool Within(string root,string path)=>Path.GetFullPath(path).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root))+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    internal static IEnumerable<string> Sidecars(string path)=>new[]{RecordingAudioFiles.PathFor(path,false),RecordingAudioFiles.PathFor(path,true),RecordingPresenter.PathFor(path),RecordingCamera.PathFor(path),RecordingCamera.MetadataFor(path)};
    public static SafeTrashRow ReadTrash(string root,string folder){
        if(!Within(Path.Combine(root,"Trash"),folder)||!Same(Path.GetDirectoryName(folder)!,Path.Combine(root,"Trash"))||!Plain(folder))throw new IOException("Thư mục thùng rác không hợp lệ.");
        string file=Path.Combine(folder,"receipt.json");if(!Plain(file)||File.Exists(Path.Combine(folder,"pending.json")))throw new IOException("Giao dịch chưa hoàn tất.");
        var r=JsonSerializer.Deserialize<TrashReceipt>(File.ReadAllText(file))??throw new InvalidDataException("Receipt trống.");
        if(!Same(r.Folder,folder)||r.Entries==null||r.Entries.Select(e=>e.Stored).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=r.Entries.Count||r.Entries.Select(e=>e.Original).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=r.Entries.Count)throw new InvalidDataException("Receipt không hợp lệ.");
        using var metadata=JsonDocument.Parse(r.Metadata);var normalized=metadata.RootElement.ValueKind==JsonValueKind.Object?"["+r.Metadata+"]":r.Metadata;var items=LibraryMetadataRecovery.Parse(normalized).ToArray();r=r with{Metadata=normalized};if(items.Length==0)throw new InvalidDataException("Không có nội dung.");
        var allowed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var i in items){if(!i.IsLinkedVideo){allowed.Add(Path.GetFullPath(i.FilePath));if(i.IsVideo)allowed.UnionWith(Sidecars(i.FilePath).Select(Path.GetFullPath));}string edit=DocumentStore.EditPath(i.Id);allowed.Add(edit);allowed.Add(DocumentStore.ThumbnailPath(i.Id));if(HybridCapture.MetadataPath(root,i.Id) is {} hybrid)allowed.Add(hybrid);if(i.IsVideo&&Guid.TryParseExact(i.Id,"N",out _)){string p=Path.Combine(root,"VideoProjects",i.Id+".cvxvideo");allowed.Add(p);allowed.Add(p+".bak");}}
        long size=0;foreach(var e in r.Entries){if(!Path.IsPathFullyQualified(e.Original)||!Path.IsPathFullyQualified(e.Stored)||!Same(Path.GetDirectoryName(e.Stored)!,folder)||!Plain(e.Stored)||!Plain(e.Original)||!File.Exists(e.Stored)||Same(e.Stored,file))throw new InvalidDataException("Tệp thùng rác thiếu hoặc không an toàn.");string p=Path.GetFullPath(e.Original);if(!allowed.Contains(p)&&!items.Any(i=>p.StartsWith(DocumentStore.EditPath(i.Id)+".",StringComparison.OrdinalIgnoreCase)&&p.EndsWith(".bak",StringComparison.OrdinalIgnoreCase)&&Same(Path.GetDirectoryName(p)!,Path.GetDirectoryName(DocumentStore.EditPath(i.Id))!)))throw new InvalidDataException("Đường dẫn phục hồi không thuộc nội dung.");size+=new FileInfo(e.Stored).Length;}
        return new(r,items,File.GetCreationTimeUtc(file),size);
    }
    public static (SafeTrashRow[] Rows,string[] Errors) Trash(string root){var rows=new List<SafeTrashRow>();var errors=new List<string>();string path=Path.Combine(root,"Trash");if(Directory.Exists(path)&&Plain(path))foreach(var folder in Directory.EnumerateDirectories(path)){try{if(File.Exists(Path.Combine(folder,"pending.json"))){errors.Add(Path.GetFileName(folder)+": giao dịch chưa hoàn tất");continue;}if(File.Exists(Path.Combine(folder,"receipt.json")))rows.Add(ReadTrash(root,folder));}catch(Exception ex){errors.Add(Path.GetFileName(folder)+": "+ex.Message);}}return(rows.OrderByDescending(r=>r.Created).ToArray(),errors.ToArray());}
    public static void SendTrashToWindows(MediaStore store,string folder){
        if(!store.DestructiveChangesAllowed||MediaTrash.HasPending(App.DataRoot)||File.Exists(Path.Combine(App.DataRoot,"retention-pending.json")))throw new IOException("Cần hoàn tất phục hồi giao dịch trước.");
        var row=ReadTrash(App.DataRoot,folder);var allowed=row.Receipt.Entries.Select(e=>Path.GetFullPath(e.Stored)).Append(Path.Combine(folder,"receipt.json")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(Directory.EnumerateFileSystemEntries(folder).Any(p=>!allowed.Contains(Path.GetFullPath(p))))throw new IOException("Thùng rác có tệp ngoài receipt; không chuyển tự động.");
        if(new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!).DriveType!=DriveType.Fixed)throw new IOException("Cần ổ cục bộ hỗ trợ thùng rác Windows.");
        Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(folder,Microsoft.VisualBasic.FileIO.UIOption.AllDialogs,Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin,Microsoft.VisualBasic.FileIO.UICancelOption.ThrowException);
    }
    public static int Restore(MediaStore store,string folder,Action<TrashReceipt>? stage=null){
        string root=App.DataRoot;if(!store.DestructiveChangesAllowed||MediaTrash.HasPending(root)||File.Exists(Path.Combine(root,"retention-pending.json")))throw new IOException("Cần hoàn tất phục hồi giao dịch trước.");
        var row=ReadTrash(root,folder);var r=row.Receipt;var items=row.Items;if(items.Any(i=>store.Items.Any(old=>old.Id.Equals(i.Id,StringComparison.OrdinalIgnoreCase))))throw new IOException("Mã nội dung đã có trong thư viện.");
        if(items.Any(i=>!File.Exists(i.FilePath)&&!r.Entries.Any(e=>Same(e.Original,i.FilePath))))throw new IOException("Thiếu tệp nguồn; chưa thể phục hồi toàn bộ giao dịch.");
        bool staged=false;try{if(stage==null)MediaTrash.StageRestore(r);else stage(r);staged=true;foreach(var i in items)store.Items.Add(i);store.Save();MediaTrash.CommitRestore(r);return items.Length;}
        catch{if(staged&&MediaTrash.IsPending(r))try{foreach(var i in items)store.Items.Remove(i);MediaTrash.RollbackFiles(r,"restore");store.Save();MediaTrash.FinishRollback(r);}catch(Exception ex){store.SuspendDestructiveChanges();App.Log(ex);}if(MediaTrash.HasPending(root))store.SuspendDestructiveChanges();throw;}
    }
    public static StorageIssue[] Scan(IEnumerable<MediaItem> items,string root,bool duplicates,CancellationToken token=default){
        var issues=new List<StorageIssue>();var files=new List<FileInfo>();foreach(var i in items){token.ThrowIfCancellationRequested();try{if(!File.Exists(i.FilePath)){issues.Add(new("Thiếu nguồn",i.FilePath,i.Title));continue;}if(!Plain(i.FilePath)){issues.Add(new("Liên kết",i.FilePath,"Không đọc qua reparse point"));continue;}var info=new FileInfo(i.FilePath);if(info.Length==0)issues.Add(new("File rỗng",i.FilePath,i.Title));files.Add(info);string edit=DocumentStore.EditPath(i.Id);if(File.Exists(edit))try{using var doc=JsonDocument.Parse(File.ReadAllText(edit));}catch(Exception ex){issues.Add(new("Bản chỉnh lỗi",edit,ex.Message));}}catch(Exception ex){issues.Add(new("Không đọc được",i.FilePath,ex.Message));}}
        string projects=Path.Combine(root,"VideoProjects");if(Directory.Exists(projects)&&Plain(projects))foreach(var p in Directory.EnumerateFiles(projects,"*.cvxvideo*")){token.ThrowIfCancellationRequested();if(!p.EndsWith(".cvxvideo",StringComparison.OrdinalIgnoreCase)&&!p.EndsWith(".cvxvideo.bak",StringComparison.OrdinalIgnoreCase))continue;try{if(!Plain(p))throw new IOException("Dự án là liên kết.");var project=VideoProject.Open(p);foreach(var source in project.Inputs.Select(i=>i.Path).Concat(project.Cameras.Values.Select(c=>c.Path)).Concat(project.AudioTracks.Select(a=>a.File).OfType<string>()).Distinct(StringComparer.OrdinalIgnoreCase))if(!File.Exists(source))issues.Add(new("Thiếu nguồn dự án",source,Path.GetFileName(p)));}catch(Exception ex){issues.Add(new("Dự án lỗi",p,ex.Message));}}
        if(duplicates)foreach(var sizeGroup in files.DistinctBy(f=>f.FullName,StringComparer.OrdinalIgnoreCase).GroupBy(f=>f.Length).Where(g=>g.Count()>1)){var hashes=new List<(string Path,string Hash)>();foreach(var f in sizeGroup){token.ThrowIfCancellationRequested();try{hashes.Add((f.FullName,Hash(f.FullName)));}catch(Exception ex){issues.Add(new("Không đọc được",f.FullName,ex.Message));}}foreach(var group in hashes.GroupBy(x=>x.Hash).Where(g=>g.Count()>1))foreach(var entry in group)issues.Add(new("Trùng byte",entry.Path,$"{group.Count()} tệp cùng SHA256 · chỉ báo cáo, không tự xóa"));}
        return issues.ToArray();
    }
}
