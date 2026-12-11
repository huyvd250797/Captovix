using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace Captovix;
public sealed partial class MediaStore
{
    private sealed record ThumbEntry(MediaItem Item,BitmapSource Image);
    private readonly BudgetCache<(string Id,string Path,long Time,long Length,string Revision),ThumbEntry> _thumbCache=new(12*1024*1024,96);
    private readonly HashSet<string> _pendingThumbnails=[];
    private readonly Dictionary<string,MediaItem> _retryThumbnails=[];
    private int _thumbnailGeneration;
    private readonly SemaphoreSlim _thumbnailWorkers=new(2);
    private readonly CancellationTokenSource _thumbnailStop=new();
    // Only track physical worker tasks, not UI continuations. Access on the UI thread.
    private readonly HashSet<Task> _thumbnailReads=[];
    internal Task StopThumbnailWork()
    {
        _thumbnailStop.Cancel();_thumbnailGeneration++;_retryThumbnails.Clear();
        // Await completion even for failed/canceled reads; RequestThumbnail owns error handling.
        return Task.WhenAll(_thumbnailReads.Select(t=>t.ContinueWith(_=>{},CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default)).ToArray());
    }
    internal int PendingThumbnailCount=>_pendingThumbnails.Count;
    internal bool ThumbnailPending(string id)=>_pendingThumbnails.Contains(id);
    public CacheSnapshot ThumbnailCacheStats=>_thumbCache.Stats;
    private static (string Id,string Path,long Time,long Length,string Revision) ThumbKey(MediaItem item){string thumb=DocumentStore.ThumbnailPath(item.Id),path=File.Exists(thumb)?thumb:item.FilePath;var info=new FileInfo(path);return(item.Id,path,info.LastWriteTimeUtc.Ticks,info.Length,item.IsVideo?"video":LibraryOcrIndex.Revision(item)??"missing");}
    private static BitmapSource DecodeThumbnail(string path){using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);var header=BitmapDecoder.Create(input,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None).Frames[0];double ratio=Math.Min(1,Math.Min(240d/header.PixelWidth,160d/header.PixelHeight));int width=Math.Max(1,(int)Math.Floor(header.PixelWidth*ratio));input.Position=0;var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=width;image.StreamSource=input;image.EndInit();image.Freeze();return image;}
    private static BitmapSource RebuildThumbnail(MediaItem item,string path){var original=LoadImage(path);var session=DocumentStore.Load(item,original,out var warning);try{if(warning!=null||AdaptiveEditorOperations.HiddenPrivacy(session.Document))throw new IOException("Bản chỉnh cần kiểm tra.");var layout=new ImageLayout(session.Document.Viewport,session.Document.Appearance);return EditorRenderer.Render(original,session.Document,Math.Max(1,(int)Math.Min(240,160d*layout.Width/Math.Max(1,layout.Height))));}finally{EditorRenderer.ReleaseImageCaches(original,clearSharedRaster:false);}}
    public void ClearThumbnailCache()
    {
        _thumbnailGeneration++;
        _retryThumbnails.Clear();
        _thumbCache.Clear();
        foreach(var item in Items.Where(i=>i.Thumbnail!=null))item.Thumbnail=null;
    }

    public async void RequestThumbnail(MediaItem item)
    {
        if(_thumbnailStop.IsCancellationRequested)return;
        if(item.IsVideo&&!File.Exists(DocumentStore.ThumbnailPath(item.Id))){item.ThumbnailStatus="Chưa có ảnh video";return;}
        var dispatcher=Application.Current?.Dispatcher;if(dispatcher==null)return;
        if(dispatcher.HasShutdownStarted)return;
        if(!dispatcher.CheckAccess()){_=dispatcher.BeginInvoke(()=>RequestThumbnail(item),DispatcherPriority.Background);return;}
        if(!_pendingThumbnails.Add(item.Id))
        {
            _retryThumbnails[item.Id]=item;
            return;
        }
        item.Thumbnail=null;item.ThumbnailStatus="Đang tải…";
        var generation=_thumbnailGeneration;
        var source=new MediaItem{Id=item.Id,FilePath=item.FilePath,IsVideo=item.IsVideo};
        bool retry=false;var token=_thumbnailStop.Token;
        try
        {
            await _thumbnailWorkers.WaitAsync(token);
            try
            {
                token.ThrowIfCancellationRequested();
                var work=Task.Run(async ()=>
                {
                    token.ThrowIfCancellationRequested();
                    var current=ThumbKey(source);
                    BitmapSource decoded;
                    if(_thumbCache.TryGet(current,out var cached))decoded=cached.Image;
                    else if(!source.IsVideo&&(File.Exists(DocumentStore.EditPath(source.Id))||File.Exists(RecoveryFiles.BackupPath(DocumentStore.EditPath(source.Id)))))
                    {
                        BitmapSource? rebuilt=null;
                        await StaImageWorker.Run(()=>{token.ThrowIfCancellationRequested();rebuilt=RebuildThumbnail(source,source.FilePath);}).ConfigureAwait(false);
                        decoded=rebuilt!;
                    }
                    else {try{decoded=DecodeThumbnail(source.IsVideo?current.Path:source.FilePath);}catch when(!source.IsVideo){BitmapSource? rebuilt=null;await StaImageWorker.Run(()=>{token.ThrowIfCancellationRequested();rebuilt=RebuildThumbnail(source,source.FilePath);}).ConfigureAwait(false);decoded=rebuilt!;}}
                    token.ThrowIfCancellationRequested();
                    return (current,decoded,ThumbKey(source)!=current);
                },token);
                _thumbnailReads.Add(work);
                ((string Id,string Path,long Time,long Length,string Revision) key,BitmapSource image,bool changed) result;
                try{result=await work;}finally{_thumbnailReads.Remove(work);}
                var (key,image,changed)=result;
                retry=changed;
                await Dispatcher.Yield(DispatcherPriority.Background);
                if(source.IsVideo&&!File.Exists(DocumentStore.ThumbnailPath(source.Id)))return;
                if(token.IsCancellationRequested||retry||generation!=_thumbnailGeneration||_retryThumbnails.ContainsKey(item.Id)||
                    !string.Equals(source.FilePath,item.FilePath,StringComparison.OrdinalIgnoreCase))return;
                var evicted=_thumbCache.Add(key,new(item,image),(long)image.PixelWidth*image.PixelHeight*Math.Max(4,(image.Format.BitsPerPixel+7)/8));
                foreach(var old in evicted)
                    if(ReferenceEquals(old.Item.Thumbnail,old.Image)&&!ReferenceEquals(old.Image,image))old.Item.Thumbnail=null;
                item.Thumbnail=image;
            }
            finally{_thumbnailWorkers.Release();}
        }
        catch(OperationCanceledException)when(token.IsCancellationRequested){}
        catch(Exception error){if(token.IsCancellationRequested)return;item.ThumbnailStatus=File.Exists(item.FilePath)?"Không tải được ảnh":"Thiếu file nguồn";App.Log(error);}
        finally
        {
            _pendingThumbnails.Remove(item.Id);
            if(!token.IsCancellationRequested){if(_retryThumbnails.Remove(item.Id,out var latest))RequestThumbnail(latest);
            else if(retry&&generation==_thumbnailGeneration)RequestThumbnail(item);}
        }
    }
}
