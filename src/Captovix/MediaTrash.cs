using System.IO;
using System.Text.Json;
using System.Security.Cryptography;
namespace Captovix;
public sealed record TrashEntry(string Original,string Stored, string? Sha256 = null, long Bytes = 0);
public sealed record TrashReceipt(string Folder,string Metadata,List<TrashEntry> Entries);
public static class MediaTrash
{
    private static bool Plain(string path){for(string? p=Path.GetFullPath(path);p!=null;p=Path.GetDirectoryName(p))if((File.Exists(p)||Directory.Exists(p))&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return false;return true;}
    private static string Pending(TrashReceipt r)=>Path.Combine(r.Folder,"pending.json");
    private static string Receipt(TrashReceipt r)=>Path.Combine(r.Folder,"receipt.json");
    public static bool IsPending(TrashReceipt r)=>File.Exists(Pending(r));
    public static bool HasPending(string root){try{var dir=Path.Combine(root,"Trash");return Directory.Exists(dir)&&Directory.EnumerateDirectories(dir).Any(d=>File.Exists(Path.Combine(d,"pending.json")));}catch{return true;}}
    public sealed record Transaction(TrashReceipt Receipt,string Operation);
    private static void Durable(string path,string text){var tmp=path+".tmp";using(var fs=new FileStream(tmp,FileMode.Create,FileAccess.Write,FileShare.None)){var bytes=System.Text.Encoding.UTF8.GetBytes(text);fs.Write(bytes);fs.Flush(true);}File.Move(tmp,path,true);}
    private static void Begin(TrashReceipt r,string operation)=>Durable(Pending(r),JsonSerializer.Serialize(new Transaction(r,operation)));
    private static bool SameVolume(string a,string b)=>string.Equals(Path.GetPathRoot(a),Path.GetPathRoot(b),StringComparison.OrdinalIgnoreCase);
    private static string Hash(Stream stream)=>Convert.ToHexString(SHA256.HashData(stream));
    private static bool Verified(string path,TrashEntry e){if(e.Sha256==null||!Plain(path)||!File.Exists(path))return false;using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);return input.Length==e.Bytes&&Hash(input).Equals(e.Sha256,StringComparison.OrdinalIgnoreCase);}
    private static string Temp(string to,TrashEntry e)=>Path.Combine(Path.GetDirectoryName(to)!,".cvx-"+Path.GetFileName(Path.GetDirectoryName(e.Stored))+"-"+Path.GetFileName(e.Stored).Split('-')[0]+".partial");
    private static void CheckSpace(IEnumerable<(string Path,long Bytes)> files){foreach(var group in files.GroupBy(x=>Path.GetPathRoot(x.Path)!,StringComparer.OrdinalIgnoreCase)){var required=group.Sum(x=>x.Bytes);if(new DriveInfo(group.Key).AvailableFreeSpace<required)throw new IOException("Không đủ dung lượng trên ổ "+group.Key+". Giữ nguyên dữ liệu.");}}
    // The journal contains the expected hash BEFORE any source is removed. A partial copy is never authoritative.
    private static void Transfer(string from,string to,TrashEntry entry,CancellationToken token=default,Action<long>? progress=null)
    {
        if(!Plain(from)||!Plain(to)||!Plain(Temp(to,entry))||File.Exists(to)||Directory.Exists(to))throw new IOException("Đường dẫn không an toàn hoặc đã tồn tại: "+to);
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        if(entry.Sha256==null){token.ThrowIfCancellationRequested();if(!SameVolume(from,to))throw new IOException("Receipt cũ thiếu checksum cho giao dịch khác ổ.");File.Move(from,to);return;}
        var tmp=Temp(to,entry);if(File.Exists(tmp))throw new IOException("Còn bản sao tạm cần phục hồi: "+tmp);
        using var input=new FileStream(from,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete,1024*1024,FileOptions.SequentialScan);
        if(input.Length!=entry.Bytes)throw new IOException("Kích thước nguồn đã thay đổi.");
        using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None,1024*1024,FileOptions.SequentialScan)){
            var buffer=new byte[1024*1024];int n;while((n=input.Read(buffer,0,buffer.Length))>0){token.ThrowIfCancellationRequested();output.Write(buffer,0,n);progress?.Invoke(n);}output.Flush(true);
        }
        if(!Verified(tmp,entry))throw new IOException("Checksum bản sao không khớp. Giữ nguyên nguồn.");
        token.ThrowIfCancellationRequested();File.Move(tmp,to); // atomic within destination volume
        if(!Verified(to,entry))throw new IOException("Không xác minh được đích.");
        File.Delete(from); // destination is durable and verified; pending journal remains until metadata commits
    }
    public static TrashReceipt Stage(string root,string metadata,IEnumerable<string> files,bool forceVerifiedCopy=false,CancellationToken token=default,Action<long>? progress=null)
    {
        if(HasPending(root))throw new IOException("Previous trash transaction requires recovery.");
        var folder=Path.Combine(root,"Trash",DateTime.UtcNow.ToString("yyyyMMddHHmmssfff")+"-"+Guid.NewGuid().ToString("N"));
        var entries=files.Where(File.Exists).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).Select((p,i)=>new TrashEntry(p,Path.Combine(folder,i+"-"+Path.GetFileName(p)))).ToList();
        foreach(var e in entries)if(!Plain(e.Original)||!Plain(e.Stored))throw new IOException("Đường dẫn qua liên kết chưa được xác minh; giữ nguyên file nguồn.");
        for(int i=0;i<entries.Count;i++){token.ThrowIfCancellationRequested();var e=entries[i];if(forceVerifiedCopy||!SameVolume(e.Original,e.Stored)){using var input=new FileStream(e.Original,FileMode.Open,FileAccess.Read,FileShare.Read);entries[i]=e with {Sha256=Hash(input),Bytes=input.Length};}}
        foreach(var e in entries.Where(e=>e.Sha256!=null))if(File.Exists(Temp(e.Original,e))||File.Exists(Temp(e.Stored,e)))throw new IOException("Trùng đường dẫn tạm; không xóa.");
        CheckSpace(entries.Where(e=>e.Sha256!=null).Select(e=>(e.Stored,e.Bytes)));Directory.CreateDirectory(folder);
        var receipt=new TrashReceipt(folder,metadata,entries);Begin(receipt,"delete");
        try{foreach(var e in entries)Transfer(e.Original,e.Stored,e,token,progress);return receipt;}
        catch{RollbackFiles(receipt,"delete");FinishRollback(receipt);throw;}
    }
    public static TrashReceipt Move(string root,string metadata,IEnumerable<string> files){var r=Stage(root,metadata,files);CommitDelete(r);return r;}
    public static void CommitDelete(TrashReceipt r){Durable(Receipt(r),JsonSerializer.Serialize(r));File.Delete(Pending(r));}
    public static void StageRestore(TrashReceipt r,CancellationToken token=default,Action<long>? progress=null){foreach(var e in r.Entries)if(!Plain(e.Original)||!Plain(e.Stored)||File.Exists(e.Original)||Directory.Exists(e.Original)||!File.Exists(e.Stored)||(e.Sha256!=null&&!Verified(e.Stored,e)))throw new IOException("Đường dẫn khôi phục đã tồn tại hoặc file trong thùng rác không hợp lệ.");CheckSpace(r.Entries.Where(e=>e.Sha256!=null).Select(e=>(e.Original,e.Bytes)));foreach(var e in r.Entries.Where(e=>e.Sha256!=null))if(File.Exists(Temp(e.Original,e))||File.Exists(Temp(e.Stored,e)))throw new IOException("Trùng đường dẫn tạm; không phục hồi.");Begin(r,"restore");try{foreach(var e in r.Entries)Transfer(e.Stored,e.Original,e,token,progress);}catch{RollbackFiles(r,"restore");FinishRollback(r);throw;}}
    public static void CommitRestore(TrashReceipt r){if(File.Exists(Receipt(r)))File.Move(Receipt(r),Receipt(r)+".restored",true);File.Delete(Pending(r));}
    public static string Restore(TrashReceipt r){StageRestore(r);CommitRestore(r);return r.Metadata;}
    public static void UndoRestore(TrashReceipt r){Begin(r,"restore");RollbackFiles(r,"restore");FinishRollback(r);}
    public static void RollbackFiles(TrashReceipt r,string operation)
    {
        if(operation is not ("delete" or "restore"))throw new InvalidDataException("Unknown trash transaction.");
        foreach(var e in r.Entries.AsEnumerable().Reverse()){
            var from=operation=="delete"?e.Stored:e.Original;var to=operation=="delete"?e.Original:e.Stored;
            if(!Plain(from)||!Plain(to)||!Plain(Temp(from,e))||!Plain(Temp(to,e)))throw new IOException("Đường dẫn phục hồi không an toàn.");
            // On crash both verified copies may exist. Roll back only when BOTH match the recorded source.
            if(File.Exists(from)&&File.Exists(to)){
                if(e.Sha256==null||!Verified(from,e)||!Verified(to,e))throw new IOException("Xung đột đường dẫn; giữ nhật ký để khôi phục thủ công: "+to);
                File.Delete(from);
            }else if(!File.Exists(from)){
                if(!File.Exists(to)||(e.Sha256!=null&&!Verified(to,e)))throw new IOException("Thiếu bản tệp hợp lệ: "+to);
            }else{
                if(e.Sha256!=null&&!Verified(from,e))throw new IOException("Checksum bản phục hồi không hợp lệ: "+from);
                // A previous interrupted rollback can leave a partial file at the rollback destination.
                if(e.Sha256!=null&&File.Exists(Temp(to,e)))File.Delete(Temp(to,e));
                Transfer(from,to,e);
            }
            if(e.Sha256!=null){if(File.Exists(Temp(from,e)))File.Delete(Temp(from,e));if(File.Exists(Temp(to,e)))File.Delete(Temp(to,e));}

        }
    }
    public static void FinishRollback(TrashReceipt r)
    {
        var p=Pending(r);if(!File.Exists(p))return;var tx=JsonSerializer.Deserialize<Transaction>(File.ReadAllText(p))??throw new InvalidDataException("Invalid trash journal.");
        if(tx.Operation=="delete"){if(File.Exists(Receipt(r)))File.Delete(Receipt(r));}
        else if(tx.Operation=="restore"){Durable(Receipt(r),JsonSerializer.Serialize(r));if(File.Exists(Receipt(r)+".restored"))File.Delete(Receipt(r)+".restored");}
        else throw new InvalidDataException("Invalid trash operation.");
        File.Delete(p);
    }
    public static IEnumerable<Transaction> PendingTransactions(string root)
    {
        var trash=Path.Combine(root,"Trash");if(!Directory.Exists(trash))yield break;
        foreach(var folder in Directory.EnumerateDirectories(trash)){
            var p=Path.Combine(folder,"pending.json");if(!File.Exists(p))continue;
            var tx=JsonSerializer.Deserialize<Transaction>(File.ReadAllText(p))??throw new InvalidDataException("Invalid trash journal.");
            if(tx.Operation is not ("delete" or "restore")||tx.Receipt.Entries.Select(e=>e.Original).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=tx.Receipt.Entries.Count||tx.Receipt.Entries.Any(e=>!Path.IsPathFullyQualified(e.Original)||!Path.IsPathFullyQualified(e.Stored)))throw new InvalidDataException("Invalid trash transaction paths.");
            if(!Path.GetFullPath(tx.Receipt.Folder).Equals(Path.GetFullPath(folder),StringComparison.OrdinalIgnoreCase)||tx.Receipt.Entries.Any(e=>!Path.GetFullPath(Path.GetDirectoryName(e.Stored)!).Equals(Path.GetFullPath(folder),StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException("Trash journal points outside its folder.");
            yield return tx;
        }
    }
}
