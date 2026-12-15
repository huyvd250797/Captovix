namespace Captovix;
// Session-local, bounded by the supported tool enum. Never retains object text or geometry.
internal sealed class ToolRecall
{
    private readonly Dictionary<AnnotationKind,Annotation> _styles=[];
    private AnnotationKind? _lastShape;
    internal void Remember(Annotation a)
    {
        if(!ObjectMorphing.Supported(a.Kind)||a.Locked||!a.Visible||a.Mockup!=null||a.PixelPng!=null)return;
        var style=Annotation.CaptureMorphStyle(a);
        style.Text="";style.Number=1;style.StepDecimal=null;style.StepSequence=0;
        style.Route=a.Route;style.TextFrame=a.TextFrame;
        _styles[a.Kind]=style;
        if(ShapeStudio.IsClosed(a.Kind))_lastShape=a.Kind;
    }
    internal AnnotationKind ShapeOr(AnnotationKind fallback)=>_lastShape??fallback;
    internal Annotation? Find(AnnotationKind kind)=>_styles.TryGetValue(kind,out var style)?style:null;
    internal static void ApplyFormatting(Annotation style,Annotation target)
    {
        var text=target.Text;var number=target.Number;var step=target.StepDecimal;var sequence=target.StepSequence;
        Annotation.ApplyMorphStyle(style,target);
        target.Text=text;target.Number=number;target.StepDecimal=step;target.StepSequence=sequence;
    }
}
