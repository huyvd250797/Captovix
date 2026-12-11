using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Media.Imaging;
namespace Captovix;

// Per-user encrypted, rebuildable cache; never authoritative for the library.
internal sealed class LibraryOcrIndex
{
    private sealed record Entry(string Revision,string Text,int Width,int Height,OcrTextLine[] Lines);
    private readonly Dictionary<string,Entry> _entries=new(StringComparer.Ordinal);
    private readonly HashSet<string> _loaded=new(StringComparer.Ordinal);
    private static string Folder=>Path.Combine(App.DataRoot,"OcrIndex176");
    private static string PathFor(string id)=>Path.Combine(Folder,Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)))+".bin");
    internal static string? Revision(MediaItem i){try{if(i.IsVideo)return null;var file=new FileInfo(i.FilePath);if(!file.Exists)return null;var edit=DocumentStore.EditPath(i.Id);string Stamp(string p){var f=new FileInfo(p);return f.Exists?$"{f.Length}:{f.LastWriteTimeUtc.Ticks}:{f.CreationTimeUtc.Ticks}":"-";}return i.FilePath+"|"+Stamp(i.FilePath)+"|"+Stamp(edit)+"|"+Stamp(RecoveryFiles.BackupPath(edit));}catch{return null;}}
    internal static void Invalidate(string id){var p=PathFor(id);if(File.Exists(p))File.Delete(p);if(File.Exists(p+".tmp"))File.Delete(p+".tmp");}
    private Entry? Get(MediaItem i){var rev=Revision(i);if(rev==null)return null;try{if(_loaded.Add(i.Id)){var path=PathFor(i.Id);if(File.Exists(path)&&new FileInfo(path).Length<=4_100_000&&JsonSerializer.Deserialize<Entry>(Protect.Read(path)) is {} e)_entries[i.Id]=e;}if(_entries.TryGetValue(i.Id,out var entry)&&entry.Revision==rev&&File.Exists(PathFor(i.Id)))return entry;_entries.Remove(i.Id);return null;}catch{return null;}}
    internal string? Text(MediaItem i)=>Get(i)?.Text;
    internal (OcrTextLine[] Lines,int Width,int Height)? Matches(MediaItem i,string query){var e=Get(i);if(e==null||string.IsNullOrWhiteSpace(query))return null;var q=SmartLibraryQuery.Normalize(query).Trim('"');if(q.Length==0)return null;var words=q.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);return (e.Lines.Where(l=>words.All(SmartLibraryQuery.Normalize(l.Text).Contains)).ToArray(),e.Width,e.Height);}
    internal void Prune(IEnumerable<MediaItem> items){if(!Directory.Exists(Folder))return;var live=items.Where(i=>!i.IsVideo).Select(i=>PathFor(i.Id)).ToHashSet(StringComparer.OrdinalIgnoreCase);foreach(var path in Directory.EnumerateFiles(Folder,"*.bin"))if(!live.Contains(path))File.Delete(path);}
    internal void Clear(){_entries.Clear();_loaded.Clear();if(Directory.Exists(Folder))Directory.Delete(Folder,true);}
    internal async Task<bool> Index(MediaItem item,CancellationToken token){var rev=Revision(item);if(rev==null)return false;var bitmap=await Snapshot(item,token,true);var result=await OcrService.RecognizeAsync(bitmap,new(0,0,bitmap.PixelWidth,bitmap.PixelHeight),"vie+eng",3,token);token.ThrowIfCancellationRequested();if(result.Error!=null||rev!=Revision(item))return false;var entry=new Entry(rev,result.Text,bitmap.PixelWidth,bitmap.PixelHeight,result.Lines??[]);Directory.CreateDirectory(Folder);Protect.Write(PathFor(item.Id),JsonSerializer.SerializeToUtf8Bytes(entry));_loaded.Add(item.Id);_entries[item.Id]=entry;return true;}
    internal static async Task<BitmapSource> Snapshot(MediaItem item,CancellationToken token,bool indexing=false){BitmapSource? rendered=null;await StaImageWorker.Run(()=>{token.ThrowIfCancellationRequested();var original=MediaStore.LoadImage(item.FilePath);try{var session=DocumentStore.Load(item,original,out var warning,token);if(warning!=null||AdaptiveEditorOperations.HiddenPrivacy(session.Document)||(indexing&&session.Document.Annotations.Any(a=>a.IsRedaction&&a.Kind!=AnnotationKind.Cover)))throw new IOException("Cần kiểm tra bản chỉnh và lớp che trước khi OCR.");var layout=new ImageLayout(session.Document.Viewport,session.Document.Appearance);double scale=Math.Min(1,Math.Min(32768d/Math.Max(layout.Width,layout.Height),Math.Sqrt((double)OcrContract.MaxPixels/Math.Max(1d,(double)layout.Width*layout.Height))));int width=Math.Max(1,(int)Math.Floor(layout.Width*scale));rendered=EditorRenderer.Render(original,session.Document,scale<1?width:0);}finally{EditorRenderer.ReleaseImageCaches(original,clearSharedRaster:false);}});token.ThrowIfCancellationRequested();return rendered??throw new IOException("Chưa tạo được ảnh OCR.");}
}
