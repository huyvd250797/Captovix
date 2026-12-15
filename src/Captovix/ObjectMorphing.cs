namespace Captovix;
internal static class ObjectMorphing
{
    internal static bool Supported(AnnotationKind kind)=>kind is AnnotationKind.Rectangle or AnnotationKind.RoundedRectangle or AnnotationKind.Ellipse or AnnotationKind.Triangle or AnnotationKind.Diamond or AnnotationKind.Trapezoid or AnnotationKind.Pentagon or AnnotationKind.Hexagon or AnnotationKind.Star or AnnotationKind.Callout or AnnotationKind.Arrow or AnnotationKind.Line or AnnotationKind.Text or AnnotationKind.Highlight or AnnotationKind.Step or AnnotationKind.Freehand;
    internal static bool CanConvert(Annotation a,AnnotationKind target)=>Supported(a.Kind)&&Supported(target)&&a.Kind!=target&&!a.Locked&&a.Visible&&a.Mockup==null&&a.PixelPng==null&&a.StartAnchor==null&&a.EndAnchor==null&&target!=AnnotationKind.Freehand;
    internal static bool Convert(Annotation a,AnnotationKind target)=>ConvertWithRecall(a,target,null,false);
    internal static bool ConvertWithRecall(Annotation a,AnnotationKind target,Annotation? recalled,bool explicitStyle){
        if(!CanConvert(a,target))return false;
        double left=a.Left,top=a.Top,w=Math.Max(2,a.Width),h=Math.Max(2,a.Height),cx=left+a.Width/2,cy=top+a.Height/2;
        var control = a.Control is {} point ? new AnnotationPoint((point.X-left)/w,(point.Y-top)/h) : (AnnotationPoint?)null;
        a.MorphStyleMemory ??= [];
        a.MorphStyleMemory[a.Kind]=Annotation.CaptureMorphStyle(a);
        var targetStyle=a.MorphStyleMemory.GetValueOrDefault(target);
        a.MorphProperties ??= [];
        a.MorphProperties[a.Kind] = new(a.Rotation,a.Route,control,a.X1>a.X2,a.Y1>a.Y2,a.CalloutBodyPivot,a.TextFrame);
        var memory = a.MorphProperties.GetValueOrDefault(target);
        if(a.Kind==AnnotationKind.Callout)a.MorphCalloutPointers=a.CalloutPointers().Select(p=>new AnnotationPoint((p.X-left)/w,(p.Y-top)/h)).ToList();
        a.ExtraCalloutPointers=null;a.Points=[];a.Control=null;a.Route=ConnectorRoute.Straight;a.StartAnchor=null;a.EndAnchor=null;a.TextFrame=false;
        if(target==AnnotationKind.Callout){w=Math.Max(36,w);h=Math.Max(36,h);}
        a.X1=cx-w/2;a.X2=cx+w/2;a.Y1=cy-h/2;a.Y2=cy+h/2;
        a.Kind=target;
        if(targetStyle!=null)Annotation.ApplyMorphStyle(targetStyle,a);
        // A global tool style is formatting only: never import another object's text,
        // sequence number, coordinates, pointers, ID, or per-object history.
        if(recalled!=null&&(explicitStyle||targetStyle==null))ToolRecall.ApplyFormatting(recalled,a);
        if(target is AnnotationKind.Arrow or AnnotationKind.Line){a.Y1=cy+h/2;a.Y2=cy-h/2;a.Rotation=0;}
        if(target==AnnotationKind.Callout){var points=a.MorphCalloutPointers?.Select(p=>new AnnotationPoint(a.Left+p.X*w,a.Top+p.Y*h)).ToList()??[new(cx+w*.35,cy+h*.85)];if(points.Count==0)points.Add(new(cx+w*.35,cy+h*.85));a.TailX=points[0].X;a.TailY=points[0].Y;a.ExtraCalloutPointers=points.Count>1?points.Skip(1).ToList():null;}
        if(target==AnnotationKind.Text){a.TextFrame=memory?.TextFrame??recalled?.TextFrame??true;a.TextWidth=w;}
        if(memory is {} prior)
        {
            a.Rotation=prior.Rotation;
            if(target is AnnotationKind.Arrow or AnnotationKind.Line)
            {
                if (a.X1>a.X2 != prior.ReverseX) (a.X1,a.X2)=(a.X2,a.X1);
                if (a.Y1>a.Y2 != prior.ReverseY) (a.Y1,a.Y2)=(a.Y2,a.Y1);
                a.Route=prior.Route;
                if(prior.Control is {} relative) a.Control=new(a.Left+relative.X*w,a.Top+relative.Y*h);
            }
            if(target==AnnotationKind.Callout) a.CalloutBodyPivot=prior.CalloutBodyPivot;
        }else if(recalled!=null&&ShapeStudio.IsLine(target))a.Route=recalled.Route;
        if(explicitStyle&&recalled!=null&&ShapeStudio.IsLine(target)){a.Route=recalled.Route;a.Control=null;}
        return true;
    }
}
