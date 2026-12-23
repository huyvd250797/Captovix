using System.Windows;
namespace Captovix;
public partial class MainWindow
{
    private readonly ToolRecall _toolRecall=new();
    private bool _morphApplying;
    private void Morphing_Changed(object sender,RoutedEventArgs e){if(!_captureConfirmReady||_busy)return;try{var draft=_workflow.Clone();draft.SmartObjectMorphing=MorphingToggle.IsChecked==true;SaveWorkflow(draft);SetStatus(draft.SmartObjectMorphing?"Đã bật tự động chuyển đổi đối tượng.":"Đã tắt tự động chuyển đổi; công cụ vẫn nhớ định dạng vừa dùng.");}catch(Exception error){App.Log(error);_captureConfirmReady=false;MorphingToggle.IsChecked=_workflow.SmartObjectMorphing;_captureConfirmReady=true;SetStatus(error.Message);}}
    private void ResetMorphing_Click(object sender,RoutedEventArgs e)=>MorphingToggle.IsChecked=true;
    private void RecallDrawingStyle(EditorTool tool)
    {
        if(_skipSavedStyle)return;
        AnnotationKind kind;
        if(tool==EditorTool.Shape)kind=_toolRecall.ShapeOr(Surface.ShapeKind);
        else if(!Enum.TryParse(tool.ToString(),out kind))return;
        if(_toolRecall.Find(kind) is not {} style)return;
        var dest=FocusStudio.Supports(kind)?Surface.FocusDefaultsFor(kind):TextStudio.IsText(kind)?Surface.TextDefaultsFor(kind):Surface.ShapeDefaults;
        ToolRecall.ApplyFormatting(style,dest);
        Surface.InkColor=style.Color;Surface.StrokeSize=style.Stroke;Surface.TextSize=style.FontSize;Surface.EffectSize=style.EffectSize;
        Surface.ArrowRoute=style.Route;
        if(tool==EditorTool.Shape)Surface.ShapeKind=kind;
    }
    private void RememberCommittedTool(){if(!_morphApplying&&_editorReady&&ReferenceEquals(_session,Surface.Session)&&Surface.SelectedIds.Count==1&&Surface.Selected is {} a)_toolRecall.Remember(a);}
    private void SelectUserTool(EditorTool tool)=>SelectUserToolVariant(tool,null,null);
    private void SelectUserToolVariant(EditorTool tool,AnnotationKind? variant,Annotation? explicitStyle)
    {
        if(!TryMorphUserTool(tool,variant,explicitStyle))SelectTool(tool);
    }
    // Return true when the selection was handled (including an unsuccessful conversion).
    private bool TryMorphUserTool(EditorTool tool,AnnotationKind? variant,Annotation? explicitStyle)
    {
        if(!_workflow.SmartObjectMorphing||_session==null||Surface.SelectedIds.Count!=1||Surface.Selected is not {} a||Surface.IsInteracting)return false;
        // Flush inline input before reading the actual committed object/style. Clicking a tool
        // is an explicit request even when Callout's inline editor previously had focus.
        FlushAutoProperties();EndInlineText(true);_session.Commit();
        if(Surface.Selected is not {} selected)return false;
        a=selected;
        AnnotationKind target;
        if(variant is {} v)target=v;
        else if(tool==EditorTool.Shape)target=_toolRecall.ShapeOr(Surface.ShapeKind);
        else if(!Enum.TryParse(tool.ToString(),out target))return false;
        if(!ObjectMorphing.Supported(target)||target==AnnotationKind.Freehand)return false;
        if(!ObjectControl.CanEdit(_session.Document,Surface.SelectedIds)||a.Locked||!a.Visible||a.Mockup!=null||a.PixelPng!=null||a.IsRedaction||a.StartAnchor!=null||a.EndAnchor!=null||_session.Document.Annotations.Any(x=>x.StartAnchor?.TargetId==a.Id||x.EndAnchor?.TargetId==a.Id))return false;
        if(a.Kind==target&&explicitStyle==null){SelectToolCore(tool,true);return true;}
        if(a.Kind!=target&&!ObjectMorphing.CanConvert(a,target))return false;
        var id=a.Id;var before=a.Copy();_toolRecall.Remember(a);
        var recalled=explicitStyle??_toolRecall.Find(target);
        _morphApplying=true;
        try{
            _session.Change(d=>{
                var current=d.Annotations.Single(x=>x.Id==id);
                if(current.Kind==target){if(explicitStyle!=null){ToolRecall.ApplyFormatting(explicitStyle,current);if(ShapeStudio.IsLine(target)){current.Route=explicitStyle.Route;current.Control=null;}if(target==AnnotationKind.Text)current.TextFrame=explicitStyle.TextFrame;}}
                else ObjectMorphing.ConvertWithRecall(current,target,recalled,explicitStyle!=null);
                if(target==AnnotationKind.Step&&current.StepSequence==0)d.NumberNewStep(current);
                d.Validate(d.OriginalWidth,d.OriginalHeight,d.SourceHash);
            });
            if(tool==EditorTool.Shape)Surface.ShapeKind=target;
            SelectToolCore(tool,true);Surface.SelectIds([id],id);Surface.Refresh();
            if(before.Kind!=target)Surface.StartMorphPreview(before);
            SyncProperties();
            if(Surface.Selected is {} converted)_toolRecall.Remember(converted);
            SetStatus("Đã chuyển đổi đối tượng · khôi phục đúng kiểu đã dùng · Ctrl+Z hoàn tác.");
        }catch(Exception error){App.Log(error);SetStatus("Không chuyển được đối tượng: "+error.Message);}
        finally{_morphApplying=false;}
        return true;
    }
}
