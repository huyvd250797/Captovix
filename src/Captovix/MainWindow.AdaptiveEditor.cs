using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
namespace Captovix;
public partial class MainWindow
{
    private readonly List<string> _recentAdaptiveCommands=[];
    private readonly Dictionary<EditorTool,Annotation> _adaptiveToolStyles=[];
    private bool _adaptiveMapQueued,_mapPinned,_mapWanted,_mapNavigating;
    private double _mapLastZoom=-1,_mapLastX=double.NaN,_mapLastY=double.NaN;
    private long _mapThumbRevision=-1;
    private EditorSession? _mapThumbSession;
    private readonly DispatcherTimer _mapIdle=new(){Interval=TimeSpan.FromSeconds(2)};
    private int _mapAnimationEpoch;
    private Point? _mapDrag;
    private bool _mapClosedByUser;
    private void MapAnimate(bool show){
        if(_mapWanted==show)return;
        _mapWanted=show;int epoch=++_mapAnimationEpoch;double current=AdaptiveMapHost.Visibility==Visibility.Collapsed?0:AdaptiveMapHost.Opacity;
        AdaptiveMapHost.BeginAnimation(UIElement.OpacityProperty,null);AdaptiveMapHost.Opacity=current;
        if(show)AdaptiveMapHost.Visibility=Visibility.Visible;AdaptiveMapHost.IsHitTestVisible=show;
        var animation=new DoubleAnimation(current,show?1:0,TimeSpan.FromMilliseconds(show?180:250)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseInOut}};
        animation.Completed+=(_,_)=>{if(epoch!=_mapAnimationEpoch)return;AdaptiveMapHost.BeginAnimation(UIElement.OpacityProperty,null);AdaptiveMapHost.Opacity=show?1:0;if(!show)AdaptiveMapHost.Visibility=Visibility.Collapsed;};
        AdaptiveMapHost.BeginAnimation(UIElement.OpacityProperty,animation);
    }
    private void MapIdleRestart(){_mapIdle.Stop();if(!_mapPinned&&!AdaptiveMapHost.IsMouseOver&&!AdaptiveMap.IsMouseCaptured&&!_mapNavigating)_mapIdle.Start();}
    private void MapHide(){_mapIdle.Stop();MapAnimate(false);}
    private void AdaptiveMapToggle_Click(object sender,RoutedEventArgs e){if(_mapWanted){_mapPinned=false;AdaptiveMapPin.Content="◇";_mapClosedByUser=true;MapHide();}else if(AdaptiveImageReady&&!_fitMode&&(ImageScroll.ScrollableWidth>=1||ImageScroll.ScrollableHeight>=1)){_mapClosedByUser=false;UpdateMapThumbnail();MapAnimate(true);MapIdleRestart();}}
    private void UpdateMapThumbnail(){if(_session==null||Surface.Original==null)return;if(AdaptiveEditorOperations.HiddenPrivacy(_session.Document)){AdaptiveMap.SetThumbnail(null);return;}if(ReferenceEquals(_mapThumbSession,_session)&&_mapThumbRevision==_session.Revision)return;_mapThumbSession=_session;_mapThumbRevision=_session.Revision;AdaptiveMap.SetThumbnail(null);try{var l=Surface.Layout;if(l==null||AdaptiveEditorOperations.HiddenPrivacy(_session.Document))return;int width=Math.Max(1,(int)Math.Min(240,160d*l.Width/Math.Max(1,l.Height)));AdaptiveMap.SetThumbnail(EditorRenderer.Render(Surface.Original,_session.Document,width));}catch(Exception ex){App.Log(ex);}}

    private GroupTreeSelection? _adaptiveLayerDrag;
    private sealed record AdaptiveCommand(string Id,string Label,string Keywords,Func<bool> Available,Action Run);
    private bool AdaptiveImageReady=>_session!=null&&ReferenceEquals(_session,Surface.Session)&&ImageScroll.Visibility==Visibility.Visible&&!_busy&&!Surface.IsInteracting;
    private bool AdaptiveSelectionReady=>AdaptiveImageReady&&ObjectControl.CanEdit(_session!.Document,Surface.SelectedIds)&&Surface.Tool!=EditorTool.Crop;
    private void InitializeAdaptiveEditor()
    {
        Surface.VisualChanged+=QueueAdaptiveMap;
        _mapIdle.Tick+=(_,_)=>{_mapIdle.Stop();if(!_mapPinned&&!AdaptiveMapHost.IsMouseOver&&!AdaptiveMap.IsMouseCaptured)MapHide();};
        AdaptiveMap.AddHandler(UIElement.MouseLeftButtonUpEvent,new MouseButtonEventHandler((_,_)=>MapIdleRestart()),true);
        if(AdaptiveMapHost.Parent is FrameworkElement mapParent)mapParent.SizeChanged+=(_,_)=>{if(AdaptiveMapHost.HorizontalAlignment==HorizontalAlignment.Left){var m=AdaptiveMapHost.Margin;AdaptiveMapHost.Margin=new Thickness(Math.Clamp(m.Left,0,Math.Max(0,mapParent.ActualWidth-AdaptiveMapHost.ActualWidth)),Math.Clamp(m.Top,0,Math.Max(0,mapParent.ActualHeight-AdaptiveMapHost.ActualHeight)),0,0);}};
        AdaptiveMapHost.MouseEnter+=(_,_)=>_mapIdle.Stop();AdaptiveMapHost.MouseLeave+=(_,_)=>MapIdleRestart();
        AdaptiveMapPin.Click+=(_,_)=>{_mapPinned=!_mapPinned;AdaptiveMapPin.Content=_mapPinned?"◆":"◇";if(_mapPinned)_mapIdle.Stop();else MapIdleRestart();};
        AdaptiveMapClose.Click+=(_,_)=>AdaptiveMapToggle_Click(this,new());
        Surface.PreviewMouseLeftButtonDown+=(_,_)=>{if(!_mapPinned)MapHide();};
        Surface.PreviewKeyDown+=(_,e)=>{if(!_mapPinned&&InlineText.IsKeyboardFocusWithin)MapHide();};
        AdaptiveMapHeader.MouseLeftButtonDown+=(_,e)=>{if(e.OriginalSource is DependencyObject d&&Ancestor<Button>(d)!=null)return;_mapDrag=e.GetPosition(AdaptiveMapHost);AdaptiveMapHeader.CaptureMouse();_mapIdle.Stop();e.Handled=true;};
        AdaptiveMapHeader.MouseMove+=(_,e)=>{if(_mapDrag is not {} offset||e.LeftButton!=MouseButtonState.Pressed||AdaptiveMapHost.Parent is not FrameworkElement host)return;var at=e.GetPosition(host);AdaptiveMapHost.HorizontalAlignment=HorizontalAlignment.Left;AdaptiveMapHost.VerticalAlignment=VerticalAlignment.Top;AdaptiveMapHost.Margin=new Thickness(Math.Clamp(at.X-offset.X,0,Math.Max(0,host.ActualWidth-AdaptiveMapHost.ActualWidth)),Math.Clamp(at.Y-offset.Y,0,Math.Max(0,host.ActualHeight-AdaptiveMapHost.ActualHeight)),0,0);};
        AdaptiveMapHeader.MouseLeftButtonUp+=(_,_)=>{_mapDrag=null;AdaptiveMapHeader.ReleaseMouseCapture();MapIdleRestart();};
        AdaptiveMapHeader.LostMouseCapture+=(_,_)=>{_mapDrag=null;MapIdleRestart();};
        InlineText.IsVisibleChanged+=(_,_)=>{if(InlineText.IsVisible&&!_mapPinned)MapHide();};
        Closed+=(_,_)=>_mapIdle.Stop();
        ImageScroll.ScrollChanged+=(_,_)=>QueueAdaptiveMap();ImageScroll.IsVisibleChanged+=(_,_)=>QueueAdaptiveMap();
        AdaptiveMap.Navigate+=(x,y)=>{_mapNavigating=true;try{if(!AdaptiveImageReady)return;_fitMode=false;var o=Surface.TranslatePoint(new Point(EditorSurface.WorkspacePad,EditorSurface.WorkspacePad),ImageScroll);var l=Surface.Layout!;ImageScroll.ScrollToHorizontalOffset(ImageScroll.HorizontalOffset+o.X+x*l.Width*Surface.Zoom-ImageScroll.ViewportWidth/2);ImageScroll.ScrollToVerticalOffset(ImageScroll.VerticalOffset+o.Y+y*l.Height*Surface.Zoom-ImageScroll.ViewportHeight/2);}finally{_mapNavigating=false;MapIdleRestart();}};
        // Keep original tool order; wrap within available column instead of clipping a long row.
        ImageTools.SizeChanged+=(_,_)=>{if(ImageTools.ActualWidth>0)ToolBox.MaxWidth=ImageTools.ActualWidth;};
    }
    private void QueueAdaptiveMap()
    {
        if(_adaptiveMapQueued)return;_adaptiveMapQueued=true;
        Dispatcher.BeginInvoke(new Action(()=>{_adaptiveMapQueued=false;UpdateAdaptiveMap();}),DispatcherPriority.Background);
    }
    private void UpdateAdaptiveMap()
    {
        if(!IsLoaded||!AdaptiveImageReady||_fitMode||Surface.Layout is not {} l||(ImageScroll.ScrollableWidth<1&&ImageScroll.ScrollableHeight<1)){MapHide();if(_session==null||!ReferenceEquals(_mapThumbSession,_session)){AdaptiveMap.SetThumbnail(null);_mapThumbSession=null;_mapThumbRevision=-1;}return;}
        var origin=Surface.TranslatePoint(new Point(EditorSurface.WorkspacePad,EditorSurface.WorkspacePad),ImageScroll);double z=Surface.Zoom;
        AdaptiveMap.SetView(new Size(l.Width,l.Height),new Rect(-origin.X/z,-origin.Y/z,Math.Max(0,ImageScroll.ViewportWidth/z),Math.Max(0,ImageScroll.ViewportHeight/z)));
        bool moved=z!=_mapLastZoom||ImageScroll.HorizontalOffset!=_mapLastX||ImageScroll.VerticalOffset!=_mapLastY;
        _mapLastZoom=z;_mapLastX=ImageScroll.HorizontalOffset;_mapLastY=ImageScroll.VerticalOffset;
        if(InlineText.IsVisible&&!_mapPinned){MapHide();return;}
        if(moved){_mapClosedByUser=false;UpdateMapThumbnail();MapAnimate(true);MapIdleRestart();}else if(_mapPinned&&!_mapClosedByUser){UpdateMapThumbnail();MapAnimate(true);}else if(_mapWanted&&_mapThumbRevision!=_session!.Revision){AdaptiveMap.SetThumbnail(null);}
    }
    private void AdaptiveGrid_Click(object sender,RoutedEventArgs e){if(!RequireLicense()||!AdaptiveImageReady)return;bool show=!Surface.AdaptiveGridVisible;Surface.SetAdaptiveGuides(show,Surface.AdaptiveRulerVisible);AdaptiveGridMenu.IsChecked=show;SetStatus(show?"Lưới 20 px · Snap khi bật bắt dính; Ctrl tạm bỏ snap.":"Đã ẩn lưới.");}
    private void AdaptiveRuler_Click(object sender,RoutedEventArgs e){if(!RequireLicense()||!AdaptiveImageReady)return;bool show=!Surface.AdaptiveRulerVisible;Surface.SetAdaptiveGuides(Surface.AdaptiveGridVisible,show);AdaptiveRulerMenu.IsChecked=show;}
    private bool AdaptiveEditorKey(KeyEventArgs e,bool typing)
    {
        if(typing||Keyboard.FocusedElement is ComboBox or ComboBoxItem or PasswordBox||_busy||Surface.IsInteracting||_settingsDialog!=null)return false;
        if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.K){
            // Existing custom shortcuts take precedence; menu remains available.
            if(_editorShortcuts.Any(s=>s.Enabled&&s.Modifiers==2&&s.Key==0x4B)||_workflow.Hotkeys.Any(s=>s.Enabled&&s.Modifiers==2&&s.Key==0x4B))return false;
            if(!e.IsRepeat)AdaptiveCommands_Click(this,new());e.Handled=true;return true;
        }return false;
    }
    private void AdaptiveCommands_Click(object sender,RoutedEventArgs e)
    {
        if(!RequireLicense()||_busy||Surface.IsInteracting||_settingsDialog!=null)return;
        var commands=new List<AdaptiveCommand>();
        void Add(string id,string label,string words,Func<bool> enabled,Action run)=>commands.Add(new(id,label,words,enabled,run));
        bool Img()=>AdaptiveImageReady;bool Obj()=>AdaptiveSelectionReady;bool Any()=>!_busy;
        Add("copy","Copy ảnh đã chỉnh","copy image clipboard",Img,()=>{Surface.Focus();Copy_Click(this,new());});
        Add("save","Lưu chỉnh sửa","save image",Img,()=>{_ = SaveEditorAsync();});
        Add("export","Xuất ảnh PNG / JPEG","export",Img,()=>Export_Click(this,new()));
        Add("fit","Ảnh vừa khung","fit canvas",Img,()=>Fit_Click(this,new()));
        Add("actual","100% pixel thật","actual size zoom",Img,()=>Actual_Click(this,new()));
        Add("grid","Bật/tắt lưới 20 px","grid snap",Img,()=>AdaptiveGrid_Click(this,new()));
        Add("ruler","Bật/tắt thước","ruler pixel",Img,()=>AdaptiveRuler_Click(this,new()));
        Add("minimap","Mở / ẩn sơ đồ khung nhìn","minimap navigation",Img,()=>AdaptiveMapToggle_Click(this,new()));
        Add("copystyle","Sao chép định dạng","copy style format painter",()=>Obj()&&Surface.SelectedIds.Count==1,CopyStudioStyle);
        Add("pastestyle","Áp dụng định dạng","paste style format painter",()=>Obj()&&_studioCopiedStyle!=null,PasteStudioStyle);
        Add("savetemplate","Lưu mẫu chú thích","save annotation template",Obj,SaveStudioTemplate);
        Add("inserttemplate","Chèn mẫu chú thích","insert annotation template",Img,InsertStudioTemplate);
        Add("history","Lịch sử chỉnh sửa","history undo redo",Img,()=>AdaptiveHistory_Click(this,new()));
        Add("undo","Hoàn tác","undo ctrl z",()=>Img()&&_session!.CanUndo,()=>Undo_Click(this,new()));
        Add("redo","Làm lại","redo ctrl y",()=>Img()&&_session!.CanRedo,()=>Redo_Click(this,new()));
        Add("duplicate","Nhân bản đối tượng","duplicate",Obj,()=>ObjectCommand("Duplicate"));
        Add("group","Nhóm đối tượng","group",Obj,()=>ObjectCommand("Group"));
        Add("ungroup","Tách nhóm","ungroup",Obj,()=>ObjectCommand("Ungroup"));
        foreach(var a in new[]{("Left","Căn trái"),("Right","Căn phải"),("CenterX","Căn giữa ngang"),("Top","Căn trên"),("Bottom","Căn dưới"),("CenterY","Căn giữa dọc")})Add("align"+a.Item1,a.Item2,"align "+a.Item1,Obj,()=>AlignObjects(a.Item1));
        Add("distH","Chia đều ngang","distribute horizontal",Obj,()=>ObjectCommand("Horizontal"));Add("distV","Chia đều dọc","distribute vertical",Obj,()=>ObjectCommand("Vertical"));
        Add("ocr","Nhận dạng văn bản OCR","ocr text",Img,()=>Assist_Click(this,new()));
        Add("library","Mở quản lý thư viện","library",Any,()=>Archive_Click(this,new()));Add("trash","Thùng rác Captovix","trash restore",Any,()=>RestoreMedia_Click(this,new()));Add("repeat","Chụp lại vùng gần nhất","repeat capture",Any,()=>RepeatCapture_Click(this,new()));Add("settings","Mở cài đặt","settings",Any,()=>OpenSettings("Capture"));
        foreach(var tool in new[]{EditorTool.Select,EditorTool.Shape,EditorTool.Arrow,EditorTool.Callout,EditorTool.Text,EditorTool.Crop,EditorTool.Blur,EditorTool.Cover,EditorTool.Highlight,EditorTool.Step,EditorTool.Freehand}){
            string label=tool switch{EditorTool.Select=>"Chọn",EditorTool.Shape=>"Khung hình",EditorTool.Arrow=>"Mũi tên",EditorTool.Callout=>"Callout",EditorTool.Text=>"Chữ",EditorTool.Crop=>"Cắt ảnh",EditorTool.Blur=>"Làm mờ",EditorTool.Cover=>"Che kín",EditorTool.Highlight=>"Tô sáng",EditorTool.Step=>"Đánh số",_=>"Vẽ tự do"};Add("tool"+tool,"Công cụ: "+label,tool.ToString(),Img,()=>{SelectUserTool(tool);Surface.Focus();});
        }
        var window=new Window{Owner=this,Title="Tìm chức năng",Width=560,Height=475,MinWidth=340,MinHeight=280,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};
        var root=new DockPanel{Margin=new Thickness(14)};window.Content=root;
        var search=new TextBox{Margin=new Thickness(0,0,0,8),ToolTip="Tìm tiếng Việt có dấu, không dấu hoặc tiếng Anh"};DockPanel.SetDock(search,Dock.Top);root.Children.Add(search);
        var status=new TextBlock{Text="↑/↓ chọn · Enter thực thi · Esc đóng",Margin=new Thickness(0,8,0,0),TextWrapping=TextWrapping.Wrap};DockPanel.SetDock(status,Dock.Bottom);root.Children.Add(status);
        var list=new ListBox{HorizontalContentAlignment=HorizontalAlignment.Stretch};root.Children.Add(list);AdaptiveCommand? chosen=null;
        void Filter(){list.ItemsSource=commands.Where(c=>AdaptiveEditorOperations.Matches(c.Label+" "+c.Keywords,search.Text)).OrderBy(c=>{int i=_recentAdaptiveCommands.IndexOf(c.Id);return i<0?int.MaxValue:i;}).Select(c=>new ListBoxItem{Content=c.Label+(c.Available()?"":" · Chưa khả dụng"),Tag=c,IsEnabled=c.Available()}).ToArray();list.SelectedItem=list.Items.OfType<ListBoxItem>().FirstOrDefault(i=>i.IsEnabled);status.Text=list.Items.Count==0?"Không tìm thấy chức năng.":"↑/↓ chọn · Enter thực thi · Esc đóng";}
        void Run(){if(list.SelectedItem is ListBoxItem {Tag:AdaptiveCommand c}&&c.Available()){chosen=c;window.Close();}}
        search.TextChanged+=(_,_)=>Filter();list.MouseDoubleClick+=(_,_)=>Run();window.PreviewKeyDown+=(_,key)=>{if(key.Key==Key.Escape){key.Handled=true;window.Close();}else if(key.Key==Key.Enter){key.Handled=true;Run();}else if(key.Key is Key.Down or Key.Up){var step=key.Key==Key.Down?1:-1;for(int i=list.SelectedIndex+step;i>=0&&i<list.Items.Count;i+=step)if(list.Items[i] is ListBoxItem item&&item.IsEnabled){list.SelectedIndex=i;list.ScrollIntoView(item);break;}key.Handled=true;}};
        Filter();window.Loaded+=(_,_)=>search.Focus();window.ShowDialog();if(chosen is {} c&&c.Available()){_recentAdaptiveCommands.Remove(c.Id);_recentAdaptiveCommands.Insert(0,c.Id);if(_recentAdaptiveCommands.Count>12)_recentAdaptiveCommands.RemoveAt(12);try{c.Run();}catch(Exception ex){SetStatus(ex.Message);}}
    }
    private void AdaptiveHistory_Click(object sender,RoutedEventArgs e)
    {
        if(!RequireLicense()||!AdaptiveImageReady||!PrepareEditorSave())return;
        var session=_session!;var w=new Window{Owner=this,Title="Lịch sử chỉnh sửa",Width=410,Height=440,MinHeight=260,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};var root=new DockPanel{Margin=new Thickness(12)};w.Content=root;
        var note=new TextBlock{Text="Chỉ các mốc còn trong bộ nhớ của ảnh đang mở. Mốc cũ có thể được giải phóng theo giới hạn RAM.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)};DockPanel.SetDock(note,Dock.Top);root.Children.Add(note);
        var list=new ListBox();var apply=new Button{Content="Quay đến mốc",Margin=new Thickness(0,8,0,0),IsDefault=true};DockPanel.SetDock(apply,Dock.Bottom);root.Children.Add(apply);root.Children.Add(list);
        var labels=session.HistoryLabels;for(int i=0;i<labels.Count;i++)list.Items.Add(new ListBoxItem{Content=$"{i:00} · {labels[i]}"+(i==session.HistoryPosition?"  · Hiện tại":"")});list.SelectedIndex=session.HistoryPosition;int target=-1;long revision=session.Revision;
        void Pick(){target=list.SelectedIndex;w.Close();}apply.Click+=(_,_)=>Pick();list.MouseDoubleClick+=(_,_)=>Pick();w.PreviewKeyDown+=(_,k)=>{if(k.Key==Key.Escape){k.Handled=true;w.Close();}};w.ShowDialog();
        if(target<0||!ReferenceEquals(_session,session)||session.Revision!=revision||target==session.HistoryPosition)return;
        if(target<session.HistoryPosition&&session.Document.Annotations.Any(a=>a.IsRedaction)&&AppDialog.Show(this,"Quay về mốc cũ có thể bỏ thao tác che thông tin. Hãy kiểm tra ảnh trước khi chia sẻ. Tiếp tục?","Lịch sử chỉnh sửa",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
        try{Surface.CancelInteraction();session.JumpHistory(target);Surface.Refresh();SyncProperties();Surface.Focus();}catch(Exception ex){SetStatus(ex.Message);}
    }
    private bool ConfirmAdaptiveHiddenPrivacy()=>_session==null||!AdaptiveEditorOperations.HiddenPrivacy(_session.Document)||AppDialog.Show(this,"Ảnh có lớp che đang ẩn. Copy/xuất có thể để lộ nội dung gốc. Tiếp tục?","Cảnh báo bảo mật",MessageBoxButton.YesNo,MessageBoxImage.Warning)==MessageBoxResult.Yes;
    private static bool AdaptiveRememberable(EditorTool tool)=>tool is EditorTool.Shape or EditorTool.Arrow or EditorTool.Line or EditorTool.Freehand or EditorTool.Rectangle or EditorTool.Ellipse or EditorTool.Text or EditorTool.Callout or EditorTool.Step or EditorTool.Highlight or EditorTool.Blur or EditorTool.Pixelate or EditorTool.Cover;
    private void RememberAdaptiveTool(EditorTool next){if(!_editorReady||_session==null||Surface.Tool==next||Surface.Selected!=null||!AdaptiveRememberable(Surface.Tool)||_skipSavedStyle)return;var style=StudioTarget().Copy();style.PixelPng=null;style.EffectSize=Surface.EffectSize;_adaptiveToolStyles[Surface.Tool]=style;}
    private void RestoreAdaptiveTool(EditorTool tool){if(_skipSavedStyle||!_adaptiveToolStyles.TryGetValue(tool,out var style))return;
        // Explicit saved favorites retain their existing precedence.
        if(_favorites.Any(f=>f.Style.Kind==style.Kind||tool==EditorTool.Shape&&ShapeStudio.IsClosed(f.Style.Kind)))return;
        var dest=FocusStudio.Supports(style.Kind)?Surface.FocusDefaultsFor(style.Kind):TextStudio.IsText(style.Kind)?Surface.TextDefaultsFor(style.Kind):Surface.ShapeDefaults;ShapeStudio.CopyStyle(style,dest);TextStudio.CopyStyle(style,dest);if(FocusStudio.Supports(style.Kind))FocusStudio.CopyStyle(style,dest);dest.ObjectOpacity=style.ObjectOpacity;
        Surface.InkColor=style.Color;Surface.StrokeSize=style.Stroke;Surface.TextSize=style.FontSize;Surface.EffectSize=style.EffectSize;Surface.ArrowRoute=style.Route;if(tool==EditorTool.Shape)Surface.ShapeKind=style.Kind;
    }
    private void WireAdaptiveLayerDrag(FrameworkElement row)
    {
        Point? start=null;row.AllowDrop=true;
        row.PreviewMouseLeftButtonDown+=(_,e)=>{start=Ancestor<Button>(e.OriginalSource as DependencyObject)==null?e.GetPosition(row):null;};
        row.PreviewMouseMove+=(_,e)=>{if(e.LeftButton!=MouseButtonState.Pressed){start=null;return;}if(start is not {} p||row.Tag is not GroupTreeSelection source||!AdaptiveImageReady)return;var d=e.GetPosition(row)-p;if(Math.Abs(d.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(d.Y)<SystemParameters.MinimumVerticalDragDistance)return;start=null;_adaptiveLayerDrag=source;try{DragDrop.DoDragDrop(row,new DataObject("Captovix.LayerOrder","local"),DragDropEffects.Move);}finally{_adaptiveLayerDrag=null;}e.Handled=true;};
        row.DragOver+=(_,e)=>{e.Effects=DragDropEffects.None;if(_adaptiveLayerDrag is GroupTreeSelection from&&row.Tag is GroupTreeSelection to&&from.Scope==to.Scope&&!from.Ids.Intersect(to.Ids).Any()&&AdaptiveImageReady)e.Effects=DragDropEffects.Move;e.Handled=true;};
        row.Drop+=(_,e)=>{e.Handled=true;if(!RequireLicense()||!AdaptiveImageReady||_adaptiveLayerDrag is not GroupTreeSelection from||row.Tag is not GroupTreeSelection to||from.Scope!=to.Scope)return;bool above=e.GetPosition(row).Y<row.ActualHeight/2;try{if(!PrepareEditorSave())return;bool moved=false;_session!.Change(doc=>moved=AdaptiveEditorOperations.ReorderSibling(doc,from.Ids,to.Ids,from.Scope,above));if(moved){Surface.SelectInGroup(from.Ids,from.Primary,from.Scope);Surface.Refresh();SyncProperties();}else SetStatus("Không đổi thứ tự: chỉ kéo các đối tượng/nhóm hoàn chỉnh, cùng cha và cùng lớp bảo vệ.");}catch(Exception ex){SetStatus(ex.Message);}};
    }
}
