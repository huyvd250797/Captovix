using System.IO;
namespace Captovix;
public static class SmartAnnotationOperations
{
    public static bool StyleCompatible(Annotation source,Annotation target)=>!source.IsRedaction&&!target.IsRedaction&&source.Mockup==null&&target.Mockup==null&&source.Kind!=AnnotationKind.ImageLayer&&target.Kind!=AnnotationKind.ImageLayer&&(source.Kind==target.Kind||ShapeStudio.HasStroke(source.Kind)&&ShapeStudio.HasStroke(target.Kind));
    public static bool ApplyStyle(Annotation source,Annotation target){
        if(target.Locked||!StyleCompatible(source,target))return false;
        target.Color=source.Color;target.Stroke=source.Stroke;target.ObjectOpacity=source.ObjectOpacity;
        if(ShapeStudio.HasStroke(target.Kind)||target.Kind==AnnotationKind.Callout){ShapeStudio.CopyStyle(source,target);}
        if(TextStudio.IsText(target.Kind)){double width=target.TextWidth;bool fit=target.AutoFitText;var callout=target.CalloutStyle;TextStudio.CopyStyle(source,target);target.TextWidth=width;target.AutoFitText=fit;target.CalloutStyle=callout;target.FontSize=source.FontSize;target.FillColor=source.FillColor;target.FillEnabled=source.FillEnabled;target.FillOpacity=source.FillOpacity;}
        if(FocusStudio.Supports(target.Kind)){FocusStudio.CopyStyle(source,target);target.EffectSize=source.EffectSize;}
        return true;
    }
    public static AnnotationClipboardPacket ValidateTemplate(string json){var packet=AnnotationClipboard.Read(json);if(packet.Objects.Any(a=>a.IsRedaction||a.Mockup!=null||a.PixelPng!=null||a.Kind==AnnotationKind.ImageLayer||!a.Visible))throw new InvalidDataException("Mẫu chỉ chứa chú thích vector đang hiện, không chứa pixel nguồn hoặc vùng che.");return packet;}
    public static string CreateTemplate(EditorDocument doc,IEnumerable<string> ids){var json=AnnotationClipboard.Copy(doc,ids);ValidateTemplate(json);return json;}
}
