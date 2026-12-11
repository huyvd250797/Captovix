using System.Windows;
using System.Windows.Media.Imaging;
namespace Captovix;
public enum QuickCaptureAction { Default, Copy, Save, Editor, Pin, Ocr, Color, Measure, Privacy }
// One draft per capture; never put UI chrome into the saved bitmap.
public sealed class QuickCaptureDraft
{
    public QuickCaptureOptions Options {get;}
    public QuickCaptureAction Action {get;set;}
    public PixelRect Region {get;private set;}
    public EditorSession? Session {get;private set;}
    public BitmapSource? Source {get;private set;}
    public BitmapSource? Preview {get;private set;}
    public string Tool {get;set;}="Region";
    public string Text {get;set;}="";
    public string? ResultText {get;set;}
    public bool HasEdits=>Session?.Document.HasEdits==true;
    public QuickCaptureDraft(QuickCaptureOptions options){Options=options;}
    public void Reset(){if(Source!=null)EditorRenderer.ReleaseImageCaches(Source,clearSharedRaster:false);Region=default;Session=null;Source=null;Preview=null;Tool="Region";ResultText=null;Action=QuickCaptureAction.Default;}
    public void Ensure(FrozenDesktop desktop,PixelRect region){if(Region==region&&Session!=null)return;if(HasEdits)throw new InvalidOperationException("Hoàn tác chú thích trước khi đổi vùng.");var tool=Tool;Reset();Tool=tool;Region=region;Source=desktop.CropBitmap(region);Session=new(new(){OriginalWidth=region.Width,OriginalHeight=region.Height});Preview=Source;}
    public static Annotation? Create(string tool,Point a,Point b,string color,int stroke,string text,IReadOnlyList<AnnotationPoint> points,int step){
        if(!Enum.TryParse<AnnotationKind>(tool,out var kind)||!QuickCaptureOptions.Tools.Contains(tool))return null;
        double x=Math.Min(a.X,b.X),y=Math.Min(a.Y,b.Y),w=Math.Abs(a.X-b.X),h=Math.Abs(a.Y-b.Y);
        var mark=new Annotation{Kind=kind,X1=a.X,Y1=a.Y,X2=b.X,Y2=b.Y,Color=color,Stroke=stroke,Text=text,FontSize=24,Number=Math.Clamp(step,1,9999)};
        if(kind==AnnotationKind.Step){mark.X2=a.X+32;mark.Y2=a.Y+32;mark.Text="";}
        else if(kind==AnnotationKind.Freehand){mark.Points=points.Take(Annotation.MaxPoints).ToList();if(mark.Points.Count<2)return null;}
        else if(kind==AnnotationKind.Text||kind==AnnotationKind.Callout){if(string.IsNullOrWhiteSpace(text))return null;mark.X1=x;mark.Y1=y;mark.X2=x+Math.Max(w,kind==AnnotationKind.Callout?100:140);mark.Y2=y+Math.Max(h,48);mark.TailX=mark.X2;mark.TailY=mark.Y2+20;if(kind==AnnotationKind.Text){mark.TextFrame=true;mark.AutoFitText=false;}else{mark.FillEnabled=true;mark.FillColor="#FFFFFF";mark.TextColor="#202129";}}
        else if(kind is AnnotationKind.Arrow or AnnotationKind.Line){if((b-a).Length<2)return null;}
        else{if(w<2||h<2)return null;mark.X1=x;mark.Y1=y;mark.X2=x+w;mark.Y2=y+h;if(kind==AnnotationKind.Cover)mark.Color="#000000";}
        return mark;
    }
    public void Add(Point a,Point b,IReadOnlyList<AnnotationPoint> points){var s=Session!;var mark=Create(Tool,a,b,Options.Color,Options.Stroke,Text,points,s.Document.Annotations.Count(m=>m.Kind==AnnotationKind.Step)+1);if(mark==null)return;s.Change(d=>{d.Annotations.Add(mark);d.Validate(d.OriginalWidth,d.OriginalHeight,d.SourceHash);});Refresh();}
    public void Undo(){Session?.Undo();Refresh();}
    public void Redo(){Session?.Redo();Refresh();}
    public void Refresh(){Preview=null;if(Source!=null&&Session!=null){Session.Document.Validate(Source.PixelWidth,Source.PixelHeight,Session.Document.SourceHash);Preview=EditorRenderer.Render(Source,Session.Document);}}
    public void Apply(EditorSession target){if(Session!=null&&HasEdits){if(target.Document.OriginalWidth!=Region.Width||target.Document.OriginalHeight!=Region.Height)throw new InvalidOperationException("Kích thước Quick Capture không khớp ảnh gốc.");target.Change(d=>d.Annotations.AddRange(Session.Document.Annotations.Select(a=>a.Copy())));}}
}
