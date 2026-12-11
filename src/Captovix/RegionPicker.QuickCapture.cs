using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
namespace Captovix;
public sealed partial class RegionPicker
{
    private readonly Image _quickPreview=new(){Stretch=Stretch.Fill,IsHitTestVisible=false,Visibility=Visibility.Collapsed};
    private readonly Rectangle _quickGesture=new(){Stroke=Brushes.DeepSkyBlue,StrokeThickness=1,StrokeDashArray=new DoubleCollection{3,2},IsHitTestVisible=false,Visibility=Visibility.Collapsed};
    private WrapPanel? _quickTools;
    private TextBlock? _quickStatus;
    private TextBox? _quickText;
    private Point? _quickStart;
    private readonly List<AnnotationPoint> _quickPoints=[];
    private readonly Dictionary<string,Button> _quickButtons=new();
    internal static string QuickToolLabel(string tool)=>tool switch{"Rectangle"=>"Khung","Ellipse"=>"Tròn","Arrow"=>"Mũi tên","Line"=>"Đường","Freehand"=>"Bút","Text"=>"Chữ","Callout"=>"Callout","Highlight"=>"Tô sáng","Blur"=>"Blur","Pixelate"=>"Pixelate","Cover"=>"Che kín","Step"=>"Đánh số","Color"=>"Lấy màu","Measure"=>"Đo","Ocr"=>"OCR","Pin"=>"Ghim ảnh",_=>tool};
    private void BuildQuickTools(WrapPanel actions)
    {
        if(_session.Quick is not {} q)return;
        _canvas.Children.Add(_quickPreview);Panel.SetZIndex(_quickPreview,1);Panel.SetZIndex(_selection,3);Panel.SetZIndex(_contrast,2);Panel.SetZIndex(_crosshair,4);foreach(var h in _handles)Panel.SetZIndex(h,5);
        _canvas.Children.Add(_quickGesture);Panel.SetZIndex(_quickGesture,6);
        _quickTools=new WrapPanel{Visibility=Visibility.Collapsed,Orientation=Orientation.Horizontal};actions.Children.Add(_quickTools);
        Button Add(string label,Action handler){var b=new Button{Content=label,FontSize=11,Margin=new(1),Padding=new(6,3,6,3),MinHeight=26,Focusable=false};b.Click+=(_,e)=>{e.Handled=true;try{handler();}catch(Exception ex){App.Log(ex);QuickMessage(ex.Message);}};_quickTools.Children.Add(b);return b;}
        void Select(string tool){q.Tool=tool;foreach(var w in _session.Windows)w.SyncQuickTools();QuickMessage(tool=="Region"?"Chỉnh vùng · nếu có chú thích hãy Undo trước":"Kéo vẽ trong vùng · "+QuickToolLabel(tool));}
        _quickButtons["Region"]=Add("Vùng",()=>Select("Region"));
        foreach(var tool in q.Options.Order.Where(t=>!q.Options.Hidden.Contains(t))){var t=tool;_quickButtons[t]=Add(QuickToolLabel(t),()=>{if(t=="Ocr")FinishQuick(QuickCaptureAction.Ocr);else if(t=="Pin")FinishQuick(QuickCaptureAction.Pin);else Select(t);});}
        if(!q.Options.Hidden.Contains("Ocr"))Add("Bảo mật",()=>FinishQuick(QuickCaptureAction.Privacy));
        foreach(var color in new[]{"#EF495B","#F0B52C","#258CFF","#25AA83","#FFFFFF","#000000"}){var b=Add("●",()=>{q.Options.Color=color;QuickMessage("Màu "+color);});b.Foreground=(Brush)new BrushConverter().ConvertFromString(color)!;b.ToolTip=color;}
        Add("Nét −",()=>{q.Options.Stroke=Math.Max(1,q.Options.Stroke-1);QuickMessage($"Nét {q.Options.Stroke} px");});Add("Nét +",()=>{q.Options.Stroke=Math.Min(40,q.Options.Stroke+1);QuickMessage($"Nét {q.Options.Stroke} px");});
        _quickText=new TextBox{Width=150,MaxLength=1000,ToolTip="Nhập chữ trước khi kéo Text/Callout",Visibility=Visibility.Collapsed};_quickText.TextChanged+=(_,_)=>q.Text=_quickText.Text;_quickTools.Children.Add(_quickText);
        Add("Undo",()=>{q.Undo();_session.Draw();});Add("Redo",()=>{q.Redo();_session.Draw();});
        Add("Copy",()=>FinishQuick(QuickCaptureAction.Copy));Add("Lưu",()=>FinishQuick(QuickCaptureAction.Save));Add("Editor",()=>FinishQuick(QuickCaptureAction.Editor));
        _quickStatus=new TextBlock{Foreground=Brushes.White,FontSize=11,VerticalAlignment=VerticalAlignment.Center,Margin=new(5,0,3,0),MaxWidth=260,TextTrimming=TextTrimming.CharacterEllipsis};_quickTools.Children.Add(_quickStatus);SyncQuickTools();
    }
    private void QuickMessage(string text){foreach(var w in _session.Windows)if(w._quickStatus!=null){w._quickStatus.Text=text;w._quickStatus.ToolTip=text;}}
    private void SyncQuickTools(){if(_session.Quick is not {} q)return;foreach(var pair in _quickButtons)pair.Value.Background=pair.Key==q.Tool?new SolidColorBrush(Color.FromRgb(112,74,207)):null;if(_quickText!=null){_quickText.Visibility=q.Tool is "Text" or "Callout"?Visibility.Visible:Visibility.Collapsed;if(_quickText.Text!=q.Text)_quickText.Text=q.Text;}}
    private void FinishQuick(QuickCaptureAction action){if(_session.Quick is not {} q||!_session.Locked||!CaptureSelection.Valid(_session.Current))return;q.Ensure(_session.Frozen!,_session.Current);q.Refresh();q.Action=action;_session.Finish();}
    private Point QuickPoint(Native.POINT p)=>new(Math.Clamp(p.X-_session.Current.X,0,_session.Current.Width),Math.Clamp(p.Y-_session.Current.Y,0,_session.Current.Height));
    private bool QuickDown(Native.POINT p)
    {
        var s=_session;if(s.Quick is not {} q||!s.Locked||!CaptureSelection.Valid(s.Current))return false;
        if(q.Tool=="Region"){if(q.HasEdits){QuickMessage("Undo chú thích trước khi đổi vùng.");return true;}return false;}
        if(!ElementSelection.Contains(s.Current,p.X,p.Y))return true;
        try{q.Ensure(s.Frozen!,s.Current);if(q.Tool=="Color"){if(q.HasEdits){QuickMessage("Lấy màu chỉ hỗ trợ vùng chưa chú thích.");return true;}if(s.Frozen!.Frame.TryColor(p.X,p.Y,out var b,out var g,out var r)){q.ResultText=$"#{r:X2}{g:X2}{b:X2}";FinishQuick(QuickCaptureAction.Color);}return true;}
            _quickStart=QuickPoint(p);_quickPoints.Clear();_quickPoints.Add(new(_quickStart.Value.X,_quickStart.Value.Y));CaptureMouse();return true;
        }catch(Exception ex){App.Log(ex);QuickMessage(ex.Message);return true;}
    }
    private bool QuickMove(Native.POINT p){if(_quickStart is not {} a||_session.Quick is not {} q)return false;var b=QuickPoint(p);if(q.Tool=="Freehand"&&_quickPoints.Count<Annotation.MaxPoints)_quickPoints.Add(new(b.X,b.Y));var origin=_session.Current;var first=PointFromScreen(new(origin.X+a.X,origin.Y+a.Y));var end=PointFromScreen(new(origin.X+b.X,origin.Y+b.Y));Canvas.SetLeft(_quickGesture,Math.Min(first.X,end.X));Canvas.SetTop(_quickGesture,Math.Min(first.Y,end.Y));_quickGesture.Width=Math.Max(1,Math.Abs(first.X-end.X));_quickGesture.Height=Math.Max(1,Math.Abs(first.Y-end.Y));_quickGesture.Visibility=Visibility.Visible;if(q.Tool=="Measure")QuickMessage($"{Math.Abs(a.X-b.X):0} × {Math.Abs(a.Y-b.Y):0} px · {(b-a).Length:0.0} px");return true;}
    private void CancelQuickGesture(){_quickStart=null;_quickGesture.Visibility=Visibility.Collapsed;_quickPoints.Clear();}
    private bool QuickUp(Native.POINT p){if(_quickStart is not {} a||_session.Quick is not {} q)return false;_quickStart=null;_quickGesture.Visibility=Visibility.Collapsed;var points=_quickPoints.ToList();ReleaseMouseCapture();var b=QuickPoint(p);try{if(q.Tool=="Measure"){QuickMessage($"{Math.Abs(a.X-b.X):0} × {Math.Abs(a.Y-b.Y):0} px · {(b-a).Length:0.0} px");}else{if(q.Tool=="Freehand"&&points.Count<Annotation.MaxPoints)points.Add(new(b.X,b.Y));q.Add(a,b,points);QuickMessage($"{q.Session!.Document.Annotations.Count} chú thích");_session.Draw();}}catch(Exception ex){App.Log(ex);QuickMessage(ex.Message);}return true;}
    private void DrawQuick(bool valid){var s=_session;if(s.Quick is not {} q)return;if(q.Region!=s.Current&&!q.HasEdits&&q.Session!=null)q.Reset();if(_quickTools!=null){_quickTools.MaxWidth=Math.Max(80,ActualWidth-40);_quickTools.Visibility=s.Locked&&valid&&!s.Dragging?Visibility.Visible:Visibility.Collapsed;}
        if(q.HasEdits&&q.Region==s.Current){var a=PointFromScreen(new(q.Region.X,q.Region.Y));var b=PointFromScreen(new(q.Region.Right,q.Region.Bottom));_quickPreview.Source=q.Preview;Canvas.SetLeft(_quickPreview,a.X);Canvas.SetTop(_quickPreview,a.Y);_quickPreview.Width=Math.Max(1,b.X-a.X);_quickPreview.Height=Math.Max(1,b.Y-a.Y);_quickPreview.Visibility=Visibility.Visible;}else{_quickPreview.Visibility=Visibility.Collapsed;_quickPreview.Source=null;}}
}
