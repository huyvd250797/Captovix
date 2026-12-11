using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace Captovix;

public sealed record SnapshotFile(string Original,string Relative,long Bytes,string Sha256);
public sealed record SnapshotManifest(int Format,DateTimeOffset Created,List<SnapshotFile> Files);
/// <summary>Independent verified folder backup. No credentials, cache or destructive restore.</summary>
public static class StorageSnapshot
{
    const string Manifest="captovix-storage.json";
    static string Key(string path)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant())))[..32];
    static string RelativeMedia(string path)=>"Media/"+Key(path)+Path.GetExtension(path).ToLowerInvariant();
    static bool Reserved(string name){string stem=name.Split('.')[0].ToUpperInvariant();return stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"||stem.Length==4&&(stem.StartsWith("COM",StringComparison.Ordinal)||stem.StartsWith("LPT",StringComparison.Ordinal))&&"123456789¹²³".Contains(stem[3]);}
    static string Resolve(string root,string relative){
        var parts=relative.Split('/');if(parts.Length is <1 or >2||parts.Any(p=>p.Length==0||p is "." or ".."||p.EndsWith('.')||p.EndsWith(' ')||p.IndexOfAny(Path.GetInvalidFileNameChars())>=0||p.Contains('\\')||p.Contains(':')||Reserved(p)))throw new InvalidDataException("Đường dẫn backup không hợp lệ.");
        if(parts.Length==1&&relative!="library.json"||parts.Length==2&&parts[0] is not ("Media" or "Edits" or "HybridCaptures" or "VideoProjects"))throw new InvalidDataException("Loại dữ liệu backup không được hỗ trợ.");
        string full=Path.Combine(root,relative.Replace('/',Path.DirectorySeparatorChar));if(!SafeStorage.Within(root,full)||!SafeStorage.Plain(full))throw new IOException("Đường dẫn backup không an toàn.");return full;
    }
    public static string Create(string dataRoot,string parent,CancellationToken token=default){
        if(!SafeStorage.Plain(dataRoot)||!SafeStorage.Plain(parent)||SafeStorage.Within(dataRoot,parent)||SafeStorage.Same(dataRoot,parent))throw new IOException("Chọn thư mục backup ngoài dữ liệu Captovix, không qua liên kết.");
        Directory.CreateDirectory(parent);string final=Path.Combine(parent,"Captovix-backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..8]);string stage=final+".partial";Directory.CreateDirectory(stage);
        var plan=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);var used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var videos=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var otherMedia=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string path,string relative){path=Path.GetFullPath(path);if(plan.TryGetValue(path,out var prev)){if(!prev.Equals(relative,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Xung đột đường dẫn nguồn: "+path);return;}if(!File.Exists(path)||!SafeStorage.Plain(path))throw new IOException("Thiếu hoặc không an toàn: "+path);if(!used.Add(relative))throw new IOException("Trùng đích backup: "+relative);plan.Add(path,relative);}
        void Media(string path,bool video){path=Path.GetFullPath(path);if(!plan.ContainsKey(path))Add(path,RelativeMedia(path));if(video)foreach(var side in SafeStorage.Sidecars(path))if(File.Exists(side))Add(side,plan[path]+side[path.Length..]);}
        try{
            string library=Path.Combine(dataRoot,"library.json");var items=LibraryMetadataRecovery.Read(library);Add(library,"library.json");foreach(var i in items)(i.IsVideo?videos:otherMedia).Add(i.FilePath);
            foreach(string dir in new[]{"Edits","HybridCaptures","VideoProjects"}){string folder=Path.Combine(dataRoot,dir);if(!Directory.Exists(folder))continue;if(!SafeStorage.Plain(folder))throw new IOException("Thư mục liên kết: "+folder);foreach(var file in Directory.EnumerateFiles(folder)){token.ThrowIfCancellationRequested();string name=Path.GetFileName(file);if(dir=="VideoProjects"){
                        if(!name.EndsWith(".cvxvideo",StringComparison.OrdinalIgnoreCase)&&!name.EndsWith(".cvxvideo.bak",StringComparison.OrdinalIgnoreCase))continue;
                        if(!SafeStorage.Plain(file))throw new IOException("Dự án là liên kết: "+file);var project=VideoProject.Open(file);foreach(var input in project.Inputs)videos.Add(input.Path);foreach(var camera in project.Cameras.Values)otherMedia.Add(camera.Path);foreach(var audio in project.AudioTracks)if(audio.File is {} f)otherMedia.Add(f);
                    }else if(!name.EndsWith(".json",StringComparison.OrdinalIgnoreCase)&&!name.EndsWith(".bak",StringComparison.OrdinalIgnoreCase))continue;
                    Add(file,dir+"/"+name);
            }}
            foreach(var v in videos.OrderBy(p=>p.Length))Media(v,true);foreach(var p in otherMedia)Media(p,false);
            var manifest=new SnapshotManifest(1,DateTimeOffset.UtcNow,[]);foreach(var (source,rel) in plan){token.ThrowIfCancellationRequested();string target=Resolve(stage,rel);Directory.CreateDirectory(Path.GetDirectoryName(target)!);using var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read);using var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None);using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);var buffer=new byte[1024*1024];int n;long total=0;while((n=input.Read(buffer))>0){token.ThrowIfCancellationRequested();output.Write(buffer,0,n);hash.AppendData(buffer,0,n);total+=n;}output.Flush(true);manifest.Files.Add(new(source,rel,total,Convert.ToHexString(hash.GetHashAndReset())));}
            MediaStore.AtomicWrite(Path.Combine(stage,Manifest),JsonSerializer.Serialize(manifest));Verify(stage,token);Directory.Move(stage,final);return final;
        }catch{ // Never delete source data; only our own incomplete staging directory.
            try{Directory.Delete(stage,true);}catch{}throw;
        }
    }
    public static SnapshotManifest Verify(string folder,CancellationToken token=default){
        if(!SafeStorage.Plain(folder))throw new IOException("Backup là liên kết.");string manifestPath=Path.Combine(folder,Manifest);if(!SafeStorage.Plain(manifestPath)||new FileInfo(manifestPath).Length>64_000_000)throw new InvalidDataException("Manifest không an toàn hoặc quá lớn.");var m=JsonSerializer.Deserialize<SnapshotManifest>(File.ReadAllText(manifestPath))??throw new InvalidDataException("Thiếu manifest.");if(m.Format!=1||m.Files==null||m.Files.Count>100000||m.Files.Count(f=>f.Relative=="library.json")!=1||m.Files.Select(f=>f.Relative).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=m.Files.Count||m.Files.Select(f=>f.Original).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=m.Files.Count)throw new InvalidDataException("Manifest không hợp lệ.");
        foreach(var f in m.Files){token.ThrowIfCancellationRequested();if(!Path.IsPathFullyQualified(f.Original)||f.Bytes<0||f.Sha256 is not {Length:64}||!f.Sha256.All(Uri.IsHexDigit))throw new InvalidDataException("Thông tin file không hợp lệ.");string p=Resolve(folder,f.Relative);if(new FileInfo(p).Length!=f.Bytes||!SafeStorage.Hash(p).Equals(f.Sha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Checksum không khớp: "+f.Relative);}
        return m;
    }
    public static string RecoverToFolder(string backup,string parent,CancellationToken token=default){
        var manifest=Verify(backup,token);if(!SafeStorage.Plain(parent)||SafeStorage.Within(backup,parent)||SafeStorage.Same(backup,parent)||SafeStorage.Within(App.DataRoot,parent)||SafeStorage.Same(App.DataRoot,parent))throw new IOException("Chọn thư mục phục hồi ngoài backup và dữ liệu đang dùng.");Directory.CreateDirectory(parent);string final=Path.Combine(parent,"Captovix-recovered-"+Guid.NewGuid().ToString("N")[..12]),stage=final+".partial";Directory.CreateDirectory(stage);
        try{var map=manifest.Files.ToDictionary(f=>Path.GetFullPath(f.Original),f=>Resolve(final,f.Relative),StringComparer.OrdinalIgnoreCase);string Map(string p)=>map.TryGetValue(Path.GetFullPath(p),out var dest)?dest:throw new InvalidDataException("Backup thiếu nguồn: "+p);
        foreach(var f in manifest.Files){token.ThrowIfCancellationRequested();string target=Resolve(stage,f.Relative);Directory.CreateDirectory(Path.GetDirectoryName(target)!);File.Copy(Resolve(backup,f.Relative),target,false);if(new FileInfo(target).Length!=f.Bytes||!SafeStorage.Hash(target).Equals(f.Sha256,StringComparison.OrdinalIgnoreCase))throw new IOException("Backup thay đổi trong khi phục hồi.");}
            var library=Path.Combine(stage,"library.json");var items=LibraryMetadataRecovery.Read(library);foreach(var i in items){i.FilePath=Map(i.FilePath);i.IsLinkedVideo=false;}MediaStore.AtomicWrite(library,JsonSerializer.Serialize(items));
            foreach(var f in manifest.Files.Where(f=>f.Relative.StartsWith("VideoProjects/",StringComparison.Ordinal))){string p=Resolve(stage,f.Relative);var v=VideoProject.Open(p);v=v with{SourcePath=Map(v.SourcePath),AdditionalSources=v.AdditionalSources.Select(i=>i with{Path=Map(i.Path)}).ToArray(),Cameras=v.Cameras.ToDictionary(c=>c.Key,c=>c.Value with{Path=Map(c.Value.Path)}),AudioTracks=v.AudioTracks.Select(a=>a.File==null?a:a with{File=Map(a.File)}).ToArray()};v.Validate();MediaStore.AtomicWrite(p,JsonSerializer.Serialize(v));}
            MediaLocation.Save(stage,Path.Combine(final,"Media"));Directory.CreateDirectory(Path.Combine(stage,"Media"));File.WriteAllText(Path.Combine(stage,"RECOVERY-README.txt"),"Verified independent recovery. Original data untouched. To use as the live library, close Captovix, back up its existing data root, and use a separate Windows account or have an administrator replace the library metadata and corresponding Edits/HybridCaptures/VideoProjects and media-location.json together. Do not merge or overwrite existing files blindly. Keep this folder at its current path. License and settings not included.");Directory.Move(stage,final);return final;
        }catch{try{Directory.Delete(stage,true);}catch{}throw;}
    }
}
