using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Security.Cryptography;

namespace Captovix;
public partial class MainWindow
{
    private const string WorkspaceDragFormat="Captovix.WorkspaceOrder.1784";
    private Point _workspaceDragStart;
    private MediaItem? _workspaceDragItem;
    private readonly Stack<Dictionary<string,long?>> _workspaceUndo=new(),_workspaceRedo=new();
    private bool WorkspaceReady()=>!_busy&&!_updateApplying&&!_libraryTransferBusy&&_videoExportCancellation==null&&RequireLicense()&&_store.DestructiveChangesAllowed;
    private void BeginWorkspaceWrite(){SetBusy(true);WorkspaceGrid.IsEnabled=false;}
    private void EndWorkspaceWrite(){WorkspaceGrid.IsEnabled=true;SetBusy(false);if(_exitRequested)_=Dispatcher.BeginInvoke(RequestExit);}
    private MediaItem[] WorkspaceSelection()=>MediaList.Items.OfType<MediaItem>().Where(i=>MediaList.SelectedItems.Contains(i)).ToArray();
    private void InitializeLibraryWorkspace()
    {
        MediaList.AllowDrop=true;
        MediaList.PreviewDragOver+=(_,e)=>{
            if(!e.Data.GetDataPresent(WorkspaceDragFormat))return;
            e.Effects=Ancestor<ListBoxItem>(e.OriginalSource as DependencyObject)!=null?DragDropEffects.Move:DragDropEffects.None;e.Handled=true;
        };
        MediaList.PreviewDrop+=(_,e)=>{
            if(!e.Data.GetDataPresent(WorkspaceDragFormat))return;e.Handled=true;
            if(e.Data.GetData(WorkspaceDragFormat) is not string[] ids||Ancestor<ListBoxItem>(e.OriginalSource as DependencyObject) is not {} tile||tile.DataContext is not MediaItem target)return;
            var pos=e.GetPosition(tile);bool after=_libraryBottom?pos.X>tile.ActualWidth/2:pos.Y>tile.ActualHeight/2;
            if(!WorkspaceReady()||!FlushEdits()||!FlushVideoProject())return;
            var order=LibraryWorkspaceOrder.Move(_store.Items,ids,target.Id,after);
            if(order.SequenceEqual(LibraryWorkspaceOrder.Display(_store.Items)))return;
            ApplyWorkspaceOrder(order.Select((i,n)=>(i.Id,Rank:(long?)n)).ToDictionary(x=>x.Id,x=>x.Rank));
        };
    }
    private void WorkspaceGrip_Down(object sender,MouseButtonEventArgs e)
    {
        if(sender is not Button {Tag:MediaItem item})return;
        _workspaceDragItem=item;_workspaceDragStart=e.GetPosition(MediaList);e.Handled=true;Mouse.Capture((Button)sender);
        if(!MediaList.SelectedItems.Contains(item))MediaList.SelectedItem=item;
    }
    private void WorkspaceGrip_Move(object sender,MouseEventArgs e)
    {
        if(e.LeftButton!=MouseButtonState.Pressed){_workspaceDragItem=null;if(Mouse.Captured==sender)Mouse.Capture(null);return;}
        if(_workspaceDragItem==null||(e.GetPosition(MediaList)-_workspaceDragStart).Length<6)return;
        var item=_workspaceDragItem;_workspaceDragItem=null;if(Mouse.Captured==sender)Mouse.Capture(null);e.Handled=true;
        if(!WorkspaceReady())return;
        var ids=WorkspaceSelection().Select(i=>i.Id).ToArray();if(!ids.Contains(item.Id))ids=[item.Id];
        try{DragDrop.DoDragDrop(MediaList,new DataObject(WorkspaceDragFormat,ids),DragDropEffects.Move);}catch(Exception ex){SetStatus(ex.Message);}
    }
    private void WorkspaceGrip_Up(object sender,MouseButtonEventArgs e){_workspaceDragItem=null;if(Mouse.Captured==sender)Mouse.Capture(null);e.Handled=true;}
    private Dictionary<string,long?> WorkspaceSnapshot()=>_store.Items.ToDictionary(i=>i.Id,i=>i.WorkspaceOrder);
    private bool RestoreWorkspaceOrder(Dictionary<string,long?> snapshot)
    {
        if(!WorkspaceReady())return false;
        var previous=WorkspaceSnapshot();var selected=WorkspaceSelection();bool changing=_changingSelection;
        try{
            foreach(var item in _store.Items)if(snapshot.TryGetValue(item.Id,out var rank))item.WorkspaceOrder=rank;
            _store.Save();_changingSelection=true;RebuildRecent();MediaList.SelectedItems.Clear();foreach(var item in selected)if(MediaList.Items.Contains(item))MediaList.SelectedItems.Add(item);
            SetStatus("Đã lưu thứ tự thư viện.");return true;
        }catch(Exception ex){foreach(var i in _store.Items)i.WorkspaceOrder=previous[i.Id];SetStatus("Chưa lưu thứ tự: "+ex.Message);return false;}
        finally{_changingSelection=changing;}
    }
    private void ApplyWorkspaceOrder(Dictionary<string,long?> ranks)
    {
        var before=WorkspaceSnapshot();if(RestoreWorkspaceOrder(ranks)){_workspaceUndo.Push(before);_workspaceRedo.Clear();}
    }
    private void WorkspaceHistory(bool redo)
    {
        var from=redo?_workspaceRedo:_workspaceUndo;var to=redo?_workspaceUndo:_workspaceRedo;if(from.Count==0)return;
        var before=WorkspaceSnapshot();if(RestoreWorkspaceOrder(from.Peek())){from.Pop();to.Push(before);}
    }
    private bool HandleWorkspaceKeys(KeyEventArgs e)
    {
        if(!MediaList.IsKeyboardFocusWithin||!Keyboard.Modifiers.HasFlag(ModifierKeys.Control))return false;
        if(e.Key==Key.Z)WorkspaceHistory(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        else if(e.Key==Key.Y)WorkspaceHistory(true);
        else if(e.Key==Key.D)_=DuplicateWorkspaceImages();
        else return false;e.Handled=true;return true;
    }
    private void AddWorkspaceMenu(ContextMenu menu)
    {
        var chosen=WorkspaceSelection();bool images=chosen.Length>0&&chosen.All(i=>!i.IsVideo);
        void Add(string title,Action action,bool enabled=true){var m=new MenuItem{Header=title,IsEnabled=enabled};m.Click+=(_,_)=>action();menu.Items.Add(m);}
        Add("Nhân đôi ảnh đã chọn",()=>_=DuplicateWorkspaceImages(),images);
        Add("Ghép ảnh đã chọn…",()=>_=ComposeWorkspaceImages(),images&&chosen.Length>=2&&chosen.Length<=16);
        Add("Dán thành ảnh mới",()=>PasteWorkspaceImage_Click(this,new()));
        menu.Items.Add(new Separator());
        Add("Chọn tất cả ảnh / video hiển thị",()=>MediaList.SelectAll());
        Add("Đảo vùng lựa chọn",()=>{var current=WorkspaceSelection().ToHashSet();var inverse=MediaList.Items.OfType<MediaItem>().Where(i=>!current.Contains(i)).ToArray();bool changing=_changingSelection;_changingSelection=true;try{MediaList.UnselectAll();foreach(var item in inverse)MediaList.SelectedItems.Add(item);}finally{_changingSelection=changing;}MediaList.RaiseEvent(new SelectionChangedEventArgs(System.Windows.Controls.Primitives.Selector.SelectionChangedEvent,current.ToArray(),inverse));});
        Add("Bỏ chọn tất cả",()=>MediaList.UnselectAll());
        Add("Hoàn tác sắp xếp · Ctrl+Z",()=>WorkspaceHistory(false),_workspaceUndo.Count>0);
        Add("Làm lại sắp xếp · Ctrl+Y",()=>WorkspaceHistory(true),_workspaceRedo.Count>0);
        Add("Khôi phục thứ tự mặc định",()=>ApplyWorkspaceOrder(_store.Items.ToDictionary(i=>i.Id,i=>(long?)null)),_store.Items.Any(i=>i.WorkspaceOrder.HasValue));
        menu.Items.Add(new Separator());
    }
    private static BitmapSource? ReadWorkspaceClipboardImage()
    {
        var data=Clipboard.GetDataObject();var value=data?.GetData("PNG",false);byte[]? bytes=null;
        if(value is Stream stream){if(stream.CanSeek){if(stream.Length>72_000_000)throw new InvalidDataException("PNG clipboard quá lớn.");stream.Position=0;}using var output=new MemoryStream();var block=new byte[65536];int n;while((n=stream.Read(block,0,block.Length))>0){if(output.Length+n>72_000_000)throw new InvalidDataException("PNG clipboard quá lớn.");output.Write(block,0,n);}bytes=output.ToArray();}
        else if(value is byte[] b){if(b.Length>72_000_000)throw new InvalidDataException("PNG clipboard quá lớn.");bytes=b;}
        var bitmap=bytes!=null?RasterPixels.Decode(Convert.ToBase64String(bytes)):Clipboard.GetImage();
        if(bitmap==null&&data?.GetData(DataFormats.FileDrop) is string[] paths&&paths.Length==1&&new[]{".png",".jpg",".jpeg",".bmp"}.Contains(Path.GetExtension(paths[0]),StringComparer.OrdinalIgnoreCase))bitmap=MediaStore.LoadImage(paths[0]);
        if(bitmap==null)return null;if((long)bitmap.PixelWidth*bitmap.PixelHeight>PixelStudio.MaxPixels)throw new InvalidDataException("Ảnh vượt 40 MP.");return ImageTransfer.Detach(bitmap);
    }
    private void OpenWorkspaceItem(MediaItem item){OpenHistoryItem(item);}
    private async Task<MediaItem> CreateWorkspaceImage(string title,string source,Func<(BitmapSource Bitmap,EditorDocument? Document)> create)
    {
        var item=new MediaItem{FilePath=_store.NewPath(false),Title=title,Source=source};
        try{
            await StaImageWorker.Run(()=>{var result=create();var bitmap=result.Bitmap;item.Width=bitmap.PixelWidth;item.Height=bitmap.PixelHeight;ImageTransfer.Save(bitmap,item.FilePath);if(result.Document is {} doc){using(var input=File.OpenRead(item.FilePath))doc.SourceHash=Convert.ToHexString(SHA256.HashData(input));DocumentStore.Save(item,new EditorSession(doc),bitmap);}});
            _store.Add(item);return item;
        }catch{RemoveWorkspaceStaging(item);throw;}
    }
    private static void RemoveWorkspaceStaging(MediaItem item)
    {
        // Only paths allocated to this new item, never the original.
        try{DocumentStore.Delete(item);}catch(Exception ex){App.Log(ex);}
        try{File.Delete(item.FilePath);}catch(Exception ex){App.Log(ex);}
    }
    private async Task DuplicateWorkspaceImages()
    {
        var chosen=WorkspaceSelection();if(chosen.Length==0||chosen.Any(i=>i.IsVideo)||!WorkspaceReady()||!FlushEdits()||!FlushVideoProject())return;
        MediaItem? last=null;int count=0;BeginWorkspaceWrite();
        try{
            foreach(var original in chosen.Reverse()){
                if(_exitRequested)break;
                var item=new MediaItem{FilePath=_store.NewPath(false),Title=original.Title+" — Bản sao",Source="Nhân đôi ảnh",Tags=(original.Tags??[]).ToArray(),Collection=original.Collection,ExtraCollections=(original.ExtraCollections??[]).ToArray(),Notes=original.Notes,Capture=original.Capture};
                try{
                    await StaImageWorker.Run(()=>{
                        var bitmap=MediaStore.LoadImage(original.FilePath);try{var session=DocumentStore.Load(original,bitmap,out var warning);if(warning!=null)throw new IOException(warning);File.Copy(original.FilePath,item.FilePath,false);using(var source=File.OpenRead(item.FilePath)){if(!string.Equals(Convert.ToHexString(SHA256.HashData(source)),session.Document.SourceHash,StringComparison.OrdinalIgnoreCase))throw new IOException("Nguồn ảnh đã thay đổi trong lúc nhân đôi.");}if(HybridCapture.Load(App.DataRoot,original.Id,original.FilePath,bitmap.PixelWidth,bitmap.PixelHeight) is {} evidence)HybridCapture.Save(App.DataRoot,item.Id,item.FilePath,evidence);item.Width=bitmap.PixelWidth;item.Height=bitmap.PixelHeight;DocumentStore.Save(item,new EditorSession(session.Document.Clone()),bitmap);}finally{EditorRenderer.ReleaseImageCaches(bitmap);}
                    });_store.Add(item);last=item;count++;
                }catch{RemoveWorkspaceStaging(item);throw;}
            }
            SetStatus($"Đã nhân đôi {count} ảnh · bản gốc độc lập.");
        }catch(Exception ex){App.Log(ex);SetStatus($"Đã nhân đôi {count} ảnh; chưa hoàn tất: {ex.Message}");}finally{EndWorkspaceWrite();}
        if(last!=null&&!_exitRequested)OpenWorkspaceItem(last);
    }
    private async void NewWorkspaceCanvas_Click(object sender,RoutedEventArgs e)
    {
        if(!WorkspaceReady()||!FlushEdits()||!FlushVideoProject())return;
        var panel=new StackPanel{Margin=new(18)};var dialog=FormDialog("Tạo ảnh mới",panel,390,365);
        var presets=new ComboBox{ItemsSource=new[]{"Full HD · 1920 × 1080","HD · 1280 × 720","2K · 2560 × 1440","4K · 3840 × 2160","Vuông · 1080 × 1080","Dọc · 1080 × 1920"},SelectedIndex=0};panel.Children.Add(presets);
        var w=Input(panel,"Chiều rộng (px)","1920");var h=Input(panel,"Chiều cao (px)","1080");var bg=new ComboBox{ItemsSource=new[]{"Nền trắng","Trong suốt"},SelectedIndex=0};panel.Children.Add(bg);
        int[,] dimensions={{1920,1080},{1280,720},{2560,1440},{3840,2160},{1080,1080},{1080,1920}};presets.SelectionChanged+=(_,_)=>{int i=presets.SelectedIndex;if(i>=0){w.Text=dimensions[i,0].ToString();h.Text=dimensions[i,1].ToString();}};
        var error=new TextBlock{TextWrapping=TextWrapping.Wrap};panel.Children.Add(error);int width=0,height=0;
        panel.Children.Add(ActionButton("Tạo ảnh mới",()=>{try{width=int.Parse(w.Text);height=int.Parse(h.Text);new CompositionOptions{Width=width,Height=height}.Validate();dialog.DialogResult=true;}catch(Exception ex){error.Text=ex.Message;}}));
        if(dialog.ShowDialog()!=true)return;bool transparent=bg.SelectedIndex==1;BeginWorkspaceWrite();MediaItem? item=null;
        try{item=await CreateWorkspaceImage("Ảnh mới "+DateTime.Now.ToString("dd-MM HH:mm"),"Canvas mới",()=>{var pixels=new byte[checked(width*height*4)];var doc=new EditorDocument{OriginalWidth=width,OriginalHeight=height};doc.Appearance.Transparent=transparent;doc.Appearance.BackgroundColor="#FFFFFF";return(ImageTransfer.Bitmap(width,height,pixels),doc);});SetStatus("Đã tạo canvas mới.");}catch(Exception ex){App.Log(ex);SetStatus(ex.Message);}finally{EndWorkspaceWrite();}if(item!=null&&!_exitRequested)OpenWorkspaceItem(item);
    }
    private async void PasteWorkspaceImage_Click(object sender,RoutedEventArgs e)
    {
        if(!WorkspaceReady()||!FlushEdits()||!FlushVideoProject())return;MediaItem? item=null;
        try{var bitmap=ReadWorkspaceClipboardImage();if(bitmap==null){SetStatus("Clipboard chưa có ảnh.");return;}BeginWorkspaceWrite();item=await CreateWorkspaceImage("Ảnh dán "+DateTime.Now.ToString("dd-MM HH:mm"),"Clipboard",()=> (bitmap,null));}catch(Exception ex){App.Log(ex);SetStatus(ex.Message);}finally{EndWorkspaceWrite();}if(item!=null&&!_exitRequested)OpenWorkspaceItem(item);
    }
    private async Task ComposeWorkspaceImages()
    {
        var chosen=WorkspaceSelection().Reverse().ToArray();if(chosen.Length<2||chosen.Length>16||chosen.Any(i=>i.IsVideo)||!WorkspaceReady()||!FlushEdits()||!FlushVideoProject())return;
        var panel=new StackPanel{Margin=new(18)};var dialog=FormDialog("Ghép ảnh đã chọn",panel,420,400);
        var layouts=new ComboBox{ItemsSource=new[]{"Ngang","Dọc","Lưới"},SelectedIndex=2};panel.Children.Add(layouts);
        var width=Input(panel,"Rộng canvas (px)","1920");var height=Input(panel,"Cao canvas (px)","1080");var gap=Input(panel,"Khoảng cách (px)","24");var background=new ComboBox{ItemsSource=new[]{"Trắng","Trong suốt"},SelectedIndex=0};panel.Children.Add(background);
        var options=new CompositionOptions{Captions=false,Margin=24};var error=new TextBlock{TextWrapping=TextWrapping.Wrap};panel.Children.Add(error);
        panel.Children.Add(ActionButton("Ghép ảnh",()=>{try{options.Width=int.Parse(width.Text);options.Height=int.Parse(height.Text);options.Gap=int.Parse(gap.Text);options.Layout=layouts.SelectedIndex==0?CompositionLayout.SideBySide:layouts.SelectedIndex==1?CompositionLayout.Stacked:CompositionLayout.Grid;options.Validate();WorkspaceCompositionSlots(options,chosen.Length,layouts.SelectedIndex);dialog.DialogResult=true;}catch(Exception ex){error.Text=ex.Message;}}));
        if(dialog.ShowDialog()!=true)return;bool transparent=background.SelectedIndex==1;int layout=layouts.SelectedIndex;MediaItem? item=null;BeginWorkspaceWrite();
        try{item=await CreateWorkspaceImage("Bản ghép "+DateTime.Now.ToString("dd-MM HH:mm"),"Ghép ảnh thư viện",()=>{
            var bitmap=ImageTransfer.Bitmap(options.Width,options.Height,new byte[checked(options.Width*options.Height*4)]);var doc=new EditorDocument{OriginalWidth=options.Width,OriginalHeight=options.Height};doc.Appearance.Transparent=transparent;doc.Appearance.BackgroundColor="#FFFFFF";var slots=WorkspaceCompositionSlots(options,chosen.Length,layout);
            for(int n=0;n<chosen.Length;n++){var original=MediaStore.LoadImage(chosen[n].FilePath);try{var session=DocumentStore.Load(chosen[n],original,out var warning);if(warning!=null)throw new IOException(warning);if(AdaptiveEditorOperations.HiddenPrivacy(session.Document))throw new IOException("Ảnh có lớp che bảo mật đang ẩn.");var image=EditorRenderer.Render(original,session.Document);var box=slots[n];doc.Annotations.Add(new Annotation{Kind=AnnotationKind.ImageLayer,Name=chosen[n].Title[..Math.Min(80,chosen[n].Title.Length)],PixelPng=RasterPixels.Encode(image),ImageStyle=new(){Fit=ImageFit.Fit},X1=box.X,Y1=box.Y,X2=box.Right,Y2=box.Bottom});}finally{EditorRenderer.ReleaseImageCaches(original);}}
            return(bitmap,doc);
        });SetStatus($"Đã ghép {chosen.Length} ảnh vào canvas mới.");}catch(Exception ex){App.Log(ex);SetStatus(ex.Message);}finally{EndWorkspaceWrite();}if(item!=null&&!_exitRequested)OpenWorkspaceItem(item);
    }
    internal static AnnotationBox[] WorkspaceCompositionSlots(CompositionOptions options,int count,int layout)
    {
        if(count<1||count>16)throw new InvalidDataException("Chọn 1–16 ảnh.");options.Validate();int cols=layout==0?count:layout==1?1:(int)Math.Ceiling(Math.Sqrt(count));int rows=(count+cols-1)/cols;
        double w=(options.Width-2*options.Margin-(cols-1)*options.Gap)/(double)cols,h=(options.Height-2*options.Margin-(rows-1)*options.Gap)/(double)rows;
        if(w<32||h<32)throw new InvalidDataException("Canvas quá nhỏ cho số ảnh; hãy tăng kích thước hoặc giảm khoảng cách.");
        return Enumerable.Range(0,count).Select(n=>new AnnotationBox(options.Margin+n%cols*(w+options.Gap),options.Margin+n/cols*(h+options.Gap),w,h)).ToArray();
    }
}
