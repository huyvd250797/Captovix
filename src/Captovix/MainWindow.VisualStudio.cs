using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
namespace Captovix;
public partial class MainWindow
{
    private List<StyleFavorite> _favorites=[];
    private bool _favoritesReadOnly;
    private int _shadowDirection=7,_lastFrameBorder=2;
    private double _frameShadowDistance=12;
    private string? _galleryKey;
    private Popup? _paintPopup;
    private static readonly string[] DirectionArrows=["↖","↑","↗","←","●","→","↙","↓","↘"];
    private void InitializeVisualStudio()
    {
        LoadUtilityStars();_favorites=StyleFavoriteStore.Load(App.DataRoot,out var warning);_favoritesReadOnly=warning!=null;if(warning!=null){VisualStudioError.Text=warning;SetStatus(warning);}
        void Directions(UniformGrid grid,bool frame){for(int n=0;n<9;n++){int direction=n;var button=new Button{Content=new TextBlock{Text=DirectionArrows[n],FontSize=18,HorizontalAlignment=HorizontalAlignment.Center},Tag=n,Padding=new(2),MinHeight=32,Margin=new(2),HorizontalContentAlignment=HorizontalAlignment.Center,ToolTip=new[]{"Trên trái","Trên","Trên phải","Trái","Bóng quanh","Phải","Dưới trái","Dưới","Dưới phải"}[n]};System.Windows.Automation.AutomationProperties.SetName(button,button.ToolTip.ToString());button.Click+=(_,_)=>{
            FlushAutoProperties();if(frame){var offset=StudioStyle.Offset(direction,_frameShadowDistance);ApplyAppearance(a=>{a.Shadow=true;a.ShadowX=(int)offset.X;a.ShadowY=(int)offset.Y;});}
            else{_shadowDirection=direction;bool old=_syncProperties;_syncProperties=true;ObjectShadowEnabled.IsChecked=true;_syncProperties=old;ApplyObjectShadow();}
        };grid.Children.Add(button);}}
        Directions(ObjectShadowDirections,false);Directions(FrameShadowDirections,true);
    }
    private Annotation StudioTarget()
    {
        if(Surface.Selected is {} selected){
            if(selected.Kind!=AnnotationKind.Line&&selected.Mockup==null)return selected;
            var copy=selected.Copy();
            if(copy.Kind==AnnotationKind.Line){copy.Kind=AnnotationKind.Arrow;copy.Tip=ArrowTip.None;}
            if(copy.Mockup!=null)copy.PixelPng=null;
            return copy;
        }
        var kind=Surface.Tool switch{EditorTool.Shape=>Surface.ShapeKind,EditorTool.Rectangle=>AnnotationKind.Rectangle,EditorTool.Ellipse=>AnnotationKind.Ellipse,EditorTool.Arrow=>AnnotationKind.Arrow,EditorTool.Line=>AnnotationKind.Line,EditorTool.Callout=>AnnotationKind.Callout,EditorTool.Text=>AnnotationKind.Text,_=>AnnotationKind.Freehand};
        if(Enum.TryParse<AnnotationKind>(Surface.Tool.ToString(),out var toolKind)&&!ShapeStudio.IsClosed(kind))kind=toolKind;
        var a=(FocusStudio.Supports(kind)?Surface.FocusDefaultsFor(kind):TextStudio.IsText(kind)?Surface.TextDefaultsFor(kind):Surface.ShapeDefaults).Copy();a.Kind=kind;a.Color=Surface.InkColor;a.Stroke=Surface.StrokeSize;a.FontSize=Surface.TextSize;a.Route=Surface.ArrowRoute;return a;
    }
    private void SyncVisualStudio()
    {
        var a=StudioTarget();bool active=ShapeStudio.IsClosed(a.Kind)||ShapeStudio.IsLine(a.Kind)||a.Kind is AnnotationKind.Callout or AnnotationKind.Text or AnnotationKind.Step;
        CalloutOptions.Visibility=a.Kind==AnnotationKind.Callout?Visibility.Visible:Visibility.Collapsed;VisualStudioPanel.Visibility=active?Visibility.Visible:Visibility.Collapsed;
        PaintButton(FrameStrokePaint,"Viền ảnh",_session?.Document.Appearance is {BorderWidth:>0} frame?frame.BorderColor:null);PaintButton(FrameFillPaint,"Nền ảnh",_session?.Document.Appearance is {Transparent:false} fill?fill.BackgroundColor:null);
        if(_session?.Document.Appearance is {} appearance){if(appearance.BorderWidth>0)_lastFrameBorder=appearance.BorderWidth;if(appearance.ShadowX!=0||appearance.ShadowY!=0)_frameShadowDistance=Math.Max(Math.Abs(appearance.ShadowX),Math.Abs(appearance.ShadowY));int dir=(Math.Sign(appearance.ShadowY)+1)*3+Math.Sign(appearance.ShadowX)+1;MarkDirection(FrameShadowDirections,appearance.Shadow,dir);}
        ObjectShadowPanel.Visibility=active&&StudioStyle.SupportsShadow(a.Kind)?Visibility.Visible:Visibility.Collapsed;SyncAllFavorites(a);if(!active)return;bool text=a.Kind==AnnotationKind.Text;
        PaintButton(StrokePaintButton,text?"Chữ":"Viền",text?TextStudio.Foreground(a):a.StrokeEnabled?(a.Kind==AnnotationKind.Step?a.StepStrokeColor??"#FFFFFF":a.Color):null);PaintButton(FillPaintButton,"Nền",a.Kind==AnnotationKind.Step?(a.StepFillVisible==false?null:a.Color):a.FillEnabled?a.FillColor:null);FillPaintButton.IsEnabled=ShapeStudio.IsClosed(a.Kind)||a.Kind is AnnotationKind.Text or AnnotationKind.Callout or AnnotationKind.Step;
        ObjectShadowPanel.Visibility=StudioStyle.SupportsShadow(a.Kind)?Visibility.Visible:Visibility.Collapsed;_shadowDirection=a.Shadow.Direction;ObjectShadowEnabled.IsChecked=a.Shadow.Enabled;ObjectShadowDistance.Text=ShapeNumber(a.Shadow.Distance);ObjectShadowBlur.Text=ShapeNumber(a.Shadow.Blur);ObjectShadowOpacity.Text=ShapeNumber(a.Shadow.Opacity);MarkDirection(ObjectShadowDirections,a.Shadow.Enabled,a.Shadow.Direction);
        if(ShapeTileGrid.Parent is Expander sg)sg.Visibility=ShapeStudio.IsClosed(a.Kind)?Visibility.Visible:Visibility.Collapsed;if(VariantTileGrid.Parent is Expander vg)vg.Visibility=ShapeStudio.IsClosed(a.Kind)||ShapeStudio.IsLine(a.Kind)?Visibility.Visible:Visibility.Collapsed;
        string key=StudioStyle.Signature(a)+"|"+string.Join(",",_favorites.Select(f=>f.Id));if(key==_galleryKey)return;_galleryKey=key;ShapeTileGrid.Children.Clear();VariantTileGrid.Children.Clear();CalloutTileGrid.Children.Clear();
        if(a.Kind==AnnotationKind.Callout)foreach(var callout in Enum.GetValues<CalloutStyle>()){var preview=a.Copy();preview.CalloutStyle=callout;AddStyleTile(CalloutTileGrid,preview,CalloutLabel(callout),()=>ChooseStyle(preview));}
        if(ShapeStudio.IsClosed(a.Kind))foreach(var kind in ShapeStudio.Shapes){var preview=a.Copy();preview.Kind=kind;AddStyleTile(ShapeTileGrid,preview,ShapeStudio.Label(kind),()=>ChooseStyle(preview));}
        if(ShapeStudio.IsClosed(a.Kind)||ShapeStudio.IsLine(a.Kind))foreach(var dash in Enum.GetValues<StrokePattern>()){var preview=a.Copy();preview.Dash=dash;AddStyleTile(VariantTileGrid,preview,dash switch{StrokePattern.Solid=>"Liền",StrokePattern.Dash=>"Nét đứt",StrokePattern.Dot=>"Chấm",_=>"Đứt chấm"},()=>ChooseStyle(preview));}
        if(ShapeStudio.IsLine(a.Kind)){
            foreach(var route in Enum.GetValues<ConnectorRoute>()){var preview=a.Copy();preview.Route=route;AddStyleTile(VariantTileGrid,preview,route switch{ConnectorRoute.Straight=>"Thẳng",ConnectorRoute.Elbow=>"Gấp khúc",_=>"Cong"},()=>ChooseStyle(preview));}
            if(a.Kind==AnnotationKind.Arrow)foreach(var tip in Enum.GetValues<ArrowTip>()){var preview=a.Copy();preview.Tip=tip;AddStyleTile(VariantTileGrid,preview,tip switch{ArrowTip.None=>"Không đầu · đường",ArrowTip.Open=>"Đầu mở",ArrowTip.Diamond=>"Đầu thoi",ArrowTip.Circle=>"Đầu tròn",_=>"Tam giác"},()=>ChooseStyle(preview));}
        }
        if(ShapeTileGrid.Parent is Expander shapeGroup)shapeGroup.Visibility=ShapeTileGrid.Children.Count>0?Visibility.Visible:Visibility.Collapsed;
        if(VariantTileGrid.Parent is Expander variantGroup)variantGroup.Visibility=VariantTileGrid.Children.Count>0?Visibility.Visible:Visibility.Collapsed;

    }
    private static void MarkDirection(UniformGrid grid,bool enabled,int direction){foreach(var b in grid.Children.OfType<Button>()){b.SetResourceReference(Control.BackgroundProperty,enabled&&(int)b.Tag==direction?"Soft":"Surface");b.SetResourceReference(Control.BorderBrushProperty,enabled&&(int)b.Tag==direction?"AccentText":"Line");}}
    private void AddStyleTile(Panel host,Annotation style,string label,Action choose)
    {
        var snapshot=StudioStyle.Sample(style);var preview=snapshot.Copy();preview.Text=preview.Kind==AnnotationKind.Callout?"":"Aa";preview.FontSize=18;preview.TextPadding=4;preview.TextWidth=0;preview.LineSpacing=0;preview.VerticalAlignment=TextVertical.Center;preview.TextAlignment=TextAlign.Center;preview.Shadow.Enabled=false;preview.Stroke=Math.Min(3,preview.Stroke);var drawing=ToolPreview.Create(preview);
        var grid=new Grid{Width=64,Margin=new(2)};var content=new Grid{Height=38,Margin=new(8,6,8,6)};content.Children.Add(new Image{Source=new DrawingImage(drawing),Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,MaxWidth=46,MaxHeight=28});
        var select=new Button{Content=content,Padding=new(1),Margin=new(0),ToolTip=label};select.Click+=(_,_)=>{FlushAutoProperties();choose();};grid.Children.Add(select);
        var id=StudioStyle.Signature(snapshot);var star=new Button{Content=_favorites.Any(f=>f.Id==id)?"★":"☆",HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Padding=new(2,0,2,0),Margin=new(0),FontSize=11,ToolTip="Lưu / bỏ mẫu yêu thích",IsEnabled=!_favoritesReadOnly};star.Click+=(_,e)=>{try{var list=_favorites.ToList();if(list.Any(f=>f.Id==id))list.RemoveAll(f=>f.Id==id);else list.Add(new(id,label,snapshot.Copy()));StyleFavoriteStore.Save(App.DataRoot,list);_favorites=list;_galleryKey=null;SyncProperties();SyncVideoFavorites(CurrentVideoInk());}catch(Exception ex){VisualStudioError.Text=ex.Message;}e.Handled=true;};star.Opacity=0;grid.MouseEnter+=(_,_)=>star.Opacity=1;grid.MouseLeave+=(_,_)=>{if(!grid.IsKeyboardFocusWithin)star.Opacity=0;};grid.GotKeyboardFocus+=(_,_)=>star.Opacity=1;grid.LostKeyboardFocus+=(_,_)=>{if(!grid.IsMouseOver)star.Opacity=0;};grid.Children.Add(star);host.Children.Add(grid);
    }
    private static string CalloutLabel(CalloutStyle s)=>s switch{CalloutStyle.Speech=>"Hộp có mũi chỉ",CalloutStyle.RoundedSpeech=>"Bo góc có mũi chỉ",CalloutStyle.EllipseSpeech=>"Bầu dục có mũi chỉ",CalloutStyle.Rectangle=>"Hộp",CalloutStyle.RoundedRectangle=>"Hộp bo góc",CalloutStyle.PillSpeech=>"Viên thuốc có mũi chỉ",CalloutStyle.Pill=>"Viên thuốc",CalloutStyle.Ellipse=>"Bầu dục",CalloutStyle.DiamondSpeech=>"Thoi có mũi chỉ",_=>"Lục giác có mũi chỉ"};
    private void ChooseStyle(Annotation style)
    {
        if(!ShapeStudio.IsClosed(style.Kind)&&!ShapeStudio.IsLine(style.Kind)&&style.Kind!=AnnotationKind.Callout){ChooseOtherFavorite(style);return;}
        var next=style.Copy();
        var targetTool=next.Kind==AnnotationKind.Callout?EditorTool.Callout:ShapeStudio.IsClosed(next.Kind)?EditorTool.Shape:next.Kind==AnnotationKind.Line?EditorTool.Line:EditorTool.Arrow;
        if(TryMorphUserTool(targetTool,next.Kind,next))return;
        Surface.ShapeDefaults=next.Copy();Surface.ShapeKind=ShapeStudio.IsClosed(next.Kind)?next.Kind:Surface.ShapeKind;Surface.InkColor=next.Color;Surface.StrokeSize=next.Stroke;Surface.ArrowRoute=next.Route;
        bool Compatible(Annotation a)=>a.Mockup==null&&((ShapeStudio.IsClosed(a.Kind)&&ShapeStudio.IsClosed(next.Kind))||(ShapeStudio.IsLine(a.Kind)&&ShapeStudio.IsLine(next.Kind))||(a.Kind==AnnotationKind.Callout&&next.Kind==AnnotationKind.Callout));
        var ids=Surface.SelectedIds.ToArray();var primary=Surface.Selected?.Id;
        bool retain=ids.Length>0&&_session!=null&&_session.Document.Annotations.Where(a=>ids.Contains(a.Id)).All(Compatible);
        if(next.Kind==AnnotationKind.Callout){ShapeStudio.CopyStyle(next,Surface.CalloutDefaults);TextStudio.CopyStyle(next,Surface.CalloutDefaults);Surface.CalloutDefaults.ObjectOpacity=next.ObjectOpacity;Surface.CalloutDefaults.FontSize=next.FontSize;Surface.TextSize=next.FontSize;}
        if(retain)ChangeSelected(a=>{if(!Compatible(a))return;a.ObjectOpacity=next.ObjectOpacity;if(a.Kind==AnnotationKind.Callout){TextStudio.CopyStyle(next,a);ShapeStudio.CopyStyle(next,a);a.Color=next.Color;a.Stroke=next.Stroke;a.FontSize=next.FontSize;if(_session!=null)EditorRenderer.FitText(a,Surface.EditingBounds,true);return;}a.Kind=next.Kind;if(ShapeStudio.IsLine(a.Kind)){a.Route=next.Route;a.Control=null;}a.Color=next.Color;a.Stroke=next.Stroke;ShapeStudio.CopyStyle(next,a);});
        _skipSavedStyle=true;try{SelectTool(next.Kind==AnnotationKind.Callout?EditorTool.Callout:ShapeStudio.IsClosed(next.Kind)?EditorTool.Shape:EditorTool.Arrow);}finally{_skipSavedStyle=false;}
        if(retain)Surface.SelectIds(ids,primary);
        if(Surface.Selected is {} actual)_toolRecall.Remember(actual);else _toolRecall.Remember(next);
        Surface.Refresh();SyncProperties();
    }
    private void ApplyObjectShadow()
    {
        try{var shadow=new ObjectShadow{Enabled=ObjectShadowEnabled.IsChecked==true,Direction=_shadowDirection,Distance=ShapeValue(ObjectShadowDistance,"Khoảng cách bóng",0,80),Blur=ShapeValue(ObjectShadowBlur,"Độ mềm",0,40),Opacity=ShapeValue(ObjectShadowOpacity,"Độ đậm bóng",0,100)};StudioStyle.Validate(new(){Shadow=shadow});var kind=StudioTarget().Kind;if(kind==AnnotationKind.Callout)Surface.CalloutDefaults.Shadow=shadow.Copy();else Surface.ShapeDefaults.Shadow=shadow.Copy();ChangeSelected(a=>{if(StudioStyle.SupportsShadow(a.Kind))a.Shadow=shadow.Copy();});Surface.Refresh();SyncProperties();}catch(Exception ex){VisualStudioError.Text=ex.Message;}
    }
    private void StrokePaint_Click(object sender,RoutedEventArgs e){if(!RequireLicense())return;OpenPaint(StrokePaintButton,color=>SetObjectPaint(color,false),StudioTarget().Kind!=AnnotationKind.Text);}
    private void FillPaint_Click(object sender,RoutedEventArgs e){if(!RequireLicense())return;OpenPaint(FillPaintButton,color=>SetObjectPaint(color,true));}
    private void SetObjectPaint(string? color,bool fill)
    {
        FlushAutoProperties();var kind=StudioTarget().Kind;
        void Apply(Annotation a){if(a.Kind==AnnotationKind.Step){if(fill){a.StepFillVisible=color!=null;if(color!=null)a.Color=color;}else{a.StrokeEnabled=color!=null;a.StepStrokeColor=color??a.StepStrokeColor??"#FFFFFF";}return;}if(fill){a.FillEnabled=color!=null;if(color!=null)a.FillColor=color;}else if(a.Kind==AnnotationKind.Text){if(color!=null)a.TextColor=color;}else{a.StrokeEnabled=color!=null;if(color!=null)a.Color=color;}}
        var defaults=TextStudio.IsText(kind)?Surface.TextDefaultsFor(kind):Surface.ShapeDefaults;Apply(defaults);if(color!=null&&(kind!=AnnotationKind.Step?!fill:fill))Surface.InkColor=color;ChangeSelected(Apply);Surface.Refresh();SyncProperties();
    }
    private void FrameStrokePaint_Click(object sender,RoutedEventArgs e){if(!RequireLicense())return;OpenPaint(FrameStrokePaint,color=>ApplyAppearance(a=>{a.BorderWidth=color==null?0:a.BorderWidth>0?a.BorderWidth:_lastFrameBorder;if(color!=null)a.BorderColor=color;}));}
    private void FrameFillPaint_Click(object sender,RoutedEventArgs e){if(!RequireLicense())return;OpenPaint(FrameFillPaint,color=>ApplyAppearance(a=>{a.Transparent=color==null;if(color!=null)a.BackgroundColor=color;}));}
    private void PaintButton(Button button,string label,string? color)
    {
        string tooltip=label+": "+(color??"Trong suốt");
        if(button.ToolTip as string==tooltip&&button.Content is StackPanel)return;
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};var patch=new Border{Height=14,Width=26,BorderBrush=Brushes.SlateGray,BorderThickness=new(1),Background=color==null?(Brush)FindResource("TransparencyGrid"):EditorRenderer.Ink(color),Margin=new(0,0,7,0)};row.Children.Add(patch);row.Children.Add(new TextBlock{Text=label,FontSize=11,TextWrapping=TextWrapping.NoWrap,TextTrimming=TextTrimming.CharacterEllipsis,TextAlignment=TextAlignment.Center});button.Content=row;button.ToolTip=tooltip;button.MinHeight=32;button.Height=32;
    }
    private void OpenPaint(Button anchor,Action<string?> selected,bool transparent=true)
    {
        FlushAutoProperties();if(_paintPopup!=null)_paintPopup.IsOpen=false;var popup=new Popup{PlacementTarget=anchor,Placement=PlacementMode.Bottom,StaysOpen=false,AllowsTransparency=true};_paintPopup=popup;
        var stack=new StackPanel{Width=216,Margin=new(9)};var eyedropper=new Button{Content=AppIcons.Content("Eyedropper","Lấy màu trên màn hình"),ToolTip="Rê bút xem mã màu pixel · click áp dụng · Esc hủy"};eyedropper.Click+=async(_,_)=>{popup.IsOpen=false;var owner=Window.GetWindow(anchor)??this;try{var color=await ScreenColorPicker.PickAsync(owner);if(color!=null)selected(color);}catch(Exception ex){App.Log(ex);SetStatus("Chưa lấy được màu: "+ex.Message);}};stack.Children.Add(eyedropper);if(transparent){var clear=new Button{Content="▧ Trong suốt",ToolTip="Không viền / không tô nền"};clear.Click+=(_,_)=>{selected(null);popup.IsOpen=false;};stack.Children.Add(clear);}
        var swatches=new UniformGrid{Columns=6};foreach(var c in new[]{"#000000","#FFFFFF","#26364B","#64748B","#008B92","#16A34A","#D94155","#EA5362","#F97316","#F3C746","#2E5FA8","#7C3AED","#B9F2E6","#D4E5FC","#FFE28A","#FFD3DC","#F4F7FA","#101828"}){string color=c;var b=new Button{Width=28,Height=27,Margin=new(2),Padding=new(0),Background=EditorRenderer.Ink(color),ToolTip=color};b.Click+=(_,_)=>{selected(color);popup.IsOpen=false;};swatches.Children.Add(b);}stack.Children.Add(swatches);var more=new Button{Content="Chọn màu khác…"};more.Click+=(_,_)=>{popup.IsOpen=false;var color=NativeColorPicker.Pick(_settingsDialog??this);if(color!=null)selected(color);};stack.Children.Add(more);
        stack.Children.Add(new TextBlock{Text="Màu tùy chọn · #RRGGBB",FontSize=11,Margin=new(3,6,0,1)});var hex=new TextBox{MaxLength=7};var error=new TextBlock{FontSize=10,Foreground=Brushes.Firebrick,TextWrapping=TextWrapping.Wrap};hex.TextChanged+=(_,_)=>{var color=hex.Text.Trim().ToUpperInvariant();if(StudioStyle.Hex(color)){selected(color);error.Text="Đã áp dụng";}else error.Text="Nhập đủ # và 6 ký tự màu.";};stack.Children.Add(hex);stack.Children.Add(error);
        var paintPanel=new Border{Child=stack,BorderThickness=new(1),CornerRadius=new(7)};paintPanel.SetResourceReference(Border.BackgroundProperty,"Surface");paintPanel.SetResourceReference(Border.BorderBrushProperty,"Line");popup.Child=paintPanel;PopupPresentation.Attach(popup);popup.IsOpen=true;
    }
}
