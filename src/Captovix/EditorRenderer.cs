using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Captovix;
public static partial class EditorRenderer
{
    public static Brush Ink(string color)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
    public static Rect LocalBounds(Annotation a)
    {
        if(ConnectorStudio.IsPath(a)){var box=ConnectorStudio.Bounds(a);return new(box.X,box.Y,box.Width,box.Height);}
        if(ShapeStudio.IsLine(a.Kind))return new(a.Left,a.Top,a.Width,a.Height);
        if(a.Kind==AnnotationKind.Callout){if(a.CalloutBodyPivot)return new Rect(a.Left,a.Top,Math.Max(36,a.Width),Math.Max(36,a.Height));return Rect.Union(CalloutGeometry(a).Bounds,TextInkBounds(a));}
        if(a.Kind==AnnotationKind.Freehand)return new(a.Left-a.Stroke/2,a.Top-a.Stroke/2,Math.Max(1,a.Width)+a.Stroke,Math.Max(1,a.Height)+a.Stroke);
        if(a.Kind==AnnotationKind.Text){if(a.TextFrame&&a.Width>=2&&a.Height>=2)return new(a.Left,a.Top,a.Width,a.Height);var b=TextInkBounds(a);if(a.FillEnabled)b.Inflate(TextStudio.Padding(a),TextStudio.Padding(a));return b;}
        if(a.Kind==AnnotationKind.Step)return StepGeometry(a).Bounds;
        return new(a.Left,a.Top,Math.Max(1,a.Width),Math.Max(1,a.Height));
    }
    public static AnnotationBox Box(Annotation a){var b=Bounds(a);return ObjectControl.SelectionBounds(new(b.X,b.Y,b.Width,b.Height));}
    public static void Draw(DrawingContext dc,BitmapSource source,EditorDocument doc,IReadOnlySet<string>? draftIds=null,string? editingTextId=null)
        => DrawScene(dc, source, doc, draftIds, editingTextId, null, 1);

    internal static void DrawMorph(DrawingContext dc, BitmapSource source, EditorDocument doc, Annotation before, double blend)
        => DrawScene(dc, source, doc, null, null, before, blend);

    private static void DrawScene(DrawingContext dc, BitmapSource source, EditorDocument doc,
        IReadOnlySet<string>? draftIds, string? editingTextId, Annotation? before, double blend)
    {
        source=RasterPixels.Source(source,doc);var view=doc.Viewport;
        dc.PushClip(new RectangleGeometry(SourceCanvas(doc)));dc.PushClip(new RectangleGeometry(new Rect(view.X,view.Y,view.Width,view.Height)));
        dc.DrawImage(source,new Rect(0,0,doc.OriginalWidth,doc.OriginalHeight));
        dc.Pop();dc.Pop();if(doc.Appearance.DrawOutsideImage)DrawOverlays(dc,source,doc,draftIds,editingTextId,before,blend);else{dc.PushClip(new RectangleGeometry(SourceCanvas(doc)));dc.PushClip(new RectangleGeometry(new Rect(view.X,view.Y,view.Width,view.Height)));DrawOverlays(dc,source,doc,draftIds,editingTextId,before,blend);dc.Pop();dc.Pop();}
    }
    private static void DrawOverlays(DrawingContext dc,BitmapSource source,EditorDocument doc,
        IReadOnlySet<string>? draftIds=null,string? editingTextId=null,Annotation? before=null,double blend=1)
    {
        dc.PushClip(new RectangleGeometry(new Rect(doc.Viewport.X,doc.Viewport.Y,doc.Viewport.Width,doc.Viewport.Height)));DrawRecoveries(dc,doc);dc.Pop();ConnectorStudio.Resolve(doc);var sourceClip=new RectangleGeometry(SourceCanvas(doc));sourceClip.Freeze();
        if(doc.Recoveries.Count>0&&doc.Annotations.Any(a=>a.Visible&&(a.IsRedaction||a.Kind==AnnotationKind.Magnifier)))source=RecoveredSampling(source,doc);
        source=RasterSampling(source,doc);var sampling=FocusStudio.Sampling(doc);
        dc.PushClip(sourceClip);DrawSpotlights(dc,doc);dc.Pop();
        DrawingGroup? protectedSource=doc.Annotations.Any(a=>a.Visible&&a.Kind==AnnotationKind.Magnifier)?ProtectedSource(source,doc,draftIds,sampling):null;
        foreach(var a in doc.Annotations.Where(a=>a.Visible&&!a.IsRedaction&&a.Kind!=AnnotationKind.Spotlight)){
            if (before != null && a.Id == before.Id)
            {
                dc.PushOpacity(1 - blend);
                DrawAnnotation(dc, CaptionPaint(before,doc));
                dc.Pop();
                dc.PushOpacity(blend);
                DrawAnnotation(dc, CaptionPaint(a,doc));
                dc.Pop();
                continue;
            }
            if(a.Kind==AnnotationKind.Magnifier){dc.PushClip(sourceClip);dc.PushOpacity(a.ObjectOpacity/100);DrawMagnifier(dc,protectedSource!,a);dc.Pop();dc.Pop();}else if(a.Mockup is {RasterBacking:true} or {PreserveRaster:true}&&a.Id!=editingTextId){dc.PushOpacity(a.ObjectOpacity/100);DrawRasterMockup(dc,a,doc);dc.Pop();}else{dc.PushOpacity(a.ObjectOpacity/100);DrawMockupPatch(dc,a);dc.Pop();DrawAnnotation(dc,CaptionPaint(a,doc),a.Id==editingTextId);}
        }
        // Masks cover all annotations. Solid covers always dominate overlapping filters.
        foreach(var a in doc.Annotations.Where(a=>a.Visible&&a.IsRedaction).OrderBy(a=>a.Kind==AnnotationKind.Cover))
            {dc.PushClip(sourceClip);dc.PushOpacity(a.ObjectOpacity/100);RedactionRenderer.Draw(dc,source,a,draftIds?.Contains(a.Id)==true,sampling);dc.Pop();dc.Pop();}
    }
    private static void DrawLocalAnnotation(DrawingContext dc,Annotation a,bool suppressText=false)
    {
        if(a.Mockup!=null){DrawMockup(dc,a,suppressText);return;}
        if(ConnectorStudio.IsPath(a)){DrawConnector(dc,a);return;}
        if(ShapeStudio.IsClosed(a.Kind)||ShapeStudio.IsLine(a.Kind)){DrawStrokeShape(dc,a);return;}
        var brush=ShapeStudio.HasStroke(a.Kind)?ShapeInk(a.Color,a.StrokeOpacity):Ink(a.Color);var pen=new Pen(brush,a.Stroke){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
        if(a.Kind==AnnotationKind.Freehand){if(!a.StrokeEnabled||a.StrokeOpacity<=0)return;pen=ShapePen(a);}
        var p1=new Point(a.X1,a.Y1);var p2=new Point(a.X2,a.Y2);var rect=new Rect(a.Left,a.Top,Math.Max(1,a.Width),Math.Max(1,a.Height));
        switch(a.Kind){
            case AnnotationKind.ImageLayer:DrawImageLayer(dc,a,rect);break;
            case AnnotationKind.Freehand:
                if(a.Points.Count==1){dc.DrawEllipse(brush,null,new(a.Points[0].X,a.Points[0].Y),a.Stroke/2,a.Stroke/2);break;}
                if(a.Points.Count>1){var path=new StreamGeometry();using(var ctx=path.Open()){ctx.BeginFigure(new(a.Points[0].X,a.Points[0].Y),false,false);ctx.PolyLineTo(a.Points.Skip(1).Select(p=>new Point(p.X,p.Y)).ToArray(),true,false);}path.Freeze();dc.DrawGeometry(null,pen,path);}break;
            case AnnotationKind.Callout:
                DrawCachedCallout(dc,a,suppressText);break;
            case AnnotationKind.Highlight:
                dc.DrawGeometry(ShapeInk(a.Color,a.FocusOpacity),null,RegionGeometry(a));break;
            case AnnotationKind.Text:DrawStyledText(dc,a,suppressText);break;
            case AnnotationKind.Step:
                bool customStep=a.StepStrokeColor!=null||a.StepFillVisible!=null;
                dc.DrawGeometry(!customStep?brush:a.StepFillVisible==false?null:ShapeInk(a.Color,a.FillOpacity),!customStep?new Pen(Brushes.White,Math.Max(1,a.Stroke/2)):a.StrokeEnabled?new Pen(a.StepStrokeColor==null?Brushes.White:ShapeInk(a.StepStrokeColor,a.StrokeOpacity),Math.Max(1,a.Stroke/2)):null,StepGeometry(a));
                if(!suppressText){var number=TextLayout(a,TextStudio.StepLabel(a));dc.DrawText(number,new(p1.X-number.WidthIncludingTrailingWhitespace/2,p1.Y-number.Height/2));}break;
        }
    }
    [System.ThreadStatic] private static System.Runtime.CompilerServices.ConditionalWeakTable<Annotation,CalloutGeometryEntry>? _calloutGeometries;
    private sealed class CalloutGeometryEntry
    {
        public (double Width,double Height,double TailX,double TailY,CalloutStyle Style,double Radius,string Extra) Key;
        public Geometry? Local,World;
        public Point Origin;
    }
    private static CalloutGeometryEntry CachedCalloutGeometry(Annotation a)
    {
        var entry=(_calloutGeometries??=new()).GetOrCreateValue(a);
        var key=(CacheCoordinate(a.Width),CacheCoordinate(a.Height),CacheCoordinate(a.TailX-a.Left),
            CacheCoordinate(a.TailY-a.Top),a.CalloutStyle,a.CornerRadius,ExtraPointerKey(a));
        if(entry.Local==null||entry.Key!=key){
            var local=a.Copy();
            local.Translate(-a.Left,-a.Top);
            entry.Local=BuildCalloutGeometry(local);
            entry.Local.Freeze();
            entry.World=null;
            entry.Key=key;
        }
        return entry;
    }
    public static Geometry CalloutGeometry(Annotation a)
    {
        var entry=CachedCalloutGeometry(a);
        var origin=new Point(a.Left,a.Top);
        if(entry.World==null||entry.Origin!=origin){
            var world=entry.Local!.Clone();
            world.Transform=new TranslateTransform(origin.X,origin.Y);
            world.Freeze();
            entry.World=world;
            entry.Origin=origin;
        }
        return entry.World;
    }
    private static string ExtraPointerKey(Annotation a)=>a.ExtraCalloutPointers==null?string.Empty:string.Join(";",a.ExtraCalloutPointers.Select(p=>FormattableString.Invariant($"{CacheCoordinate(p.X-a.Left):R},{CacheCoordinate(p.Y-a.Top):R}")));
    private static Geometry BuildCalloutGeometry(Annotation a)
    {
        var shape=BuildSingleCalloutGeometry(a);
        if(!a.HasCalloutPointers||a.ExtraCalloutPointers==null)return shape;
        var pointer=a.Copy();pointer.ExtraCalloutPointers=null;
        foreach(var tip in a.ExtraCalloutPointers){pointer.TailX=tip.X;pointer.TailY=tip.Y;shape=Geometry.Combine(shape,BuildSingleCalloutGeometry(pointer),GeometryCombineMode.Union,null);}
        return shape;
    }
    private static Geometry BuildSingleCalloutGeometry(Annotation a)
    {
        if(a.CalloutStyle!=CalloutStyle.Speech)return StyledCalloutGeometry(a);
        var b=new Rect(a.Left,a.Top,Math.Max(36,a.Width),Math.Max(36,a.Height));var tail=new Point(a.TailX,a.TailY);
        var vertices=new List<Point>{b.TopLeft};int edge=-1;
        if(!b.Contains(tail)){var dx=(tail.X-(b.Left+b.Width/2))/(b.Width/2);var dy=(tail.Y-(b.Top+b.Height/2))/(b.Height/2);edge=Math.Abs(dx)>Math.Abs(dy)?dx>0?1:3:dy>0?2:0;}
        double cx=Math.Clamp(tail.X,b.Left+12,b.Right-12),cy=Math.Clamp(tail.Y,b.Top+12,b.Bottom-12);
        if(edge==0)vertices.AddRange([new(cx-8,b.Top),tail,new(cx+8,b.Top)]);vertices.Add(b.TopRight);
        if(edge==1)vertices.AddRange([new(b.Right,cy-8),tail,new(b.Right,cy+8)]);vertices.Add(b.BottomRight);
        if(edge==2)vertices.AddRange([new(cx+8,b.Bottom),tail,new(cx-8,b.Bottom)]);vertices.Add(b.BottomLeft);
        if(edge==3)vertices.AddRange([new(b.Left,cy+8),tail,new(b.Left,cy-8)]);
        var g=new StreamGeometry();using(var c=g.Open()){c.BeginFigure(vertices[0],true,true);c.PolyLineTo(vertices.Skip(1).ToArray(),true,false);}g.Freeze();return g;
    }
    private static double Distance(Point p,Point start,Point end)
    {
        var delta=end-start;if(delta.LengthSquared<.001)return(p-start).Length;
        return(p-(start+delta*Math.Clamp(Vector.Multiply(p-start,delta)/delta.LengthSquared,0,1))).Length;
    }
    public static Rect OutputClip(ImageLayout l,ImageAppearance style)=>style.DrawOutsideImage?new Rect(0,0,l.Width,l.Height):RectOf(l.Canvas);
    private static Rect SourceCanvas(EditorDocument doc){var l=new ImageLayout(doc.Viewport,doc.Appearance);var b=ObjectPrecision.Map(new(l.Canvas.X,l.Canvas.Y,l.Canvas.Width,l.Canvas.Height),l,true);return new(b.X,b.Y,b.Width,b.Height);}
    public static Matrix LayoutMatrix(ImageLayout l,double zoom=1)=>new(l.A*zoom,l.B*zoom,l.C*zoom,l.D*zoom,l.Tx*zoom,l.Ty*zoom);
    public static Rect RectOf(ImageRect r)=>new(r.X,r.Y,r.Width,r.Height);
    public static void DrawFrame(DrawingContext dc,ImageLayout layout,ImageAppearance style)
    {
        var frame=RectOf(layout.Frame);
        if(style.Shadow&&style.ShadowOpacity>0){
            const int layers=20;var ink=new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(Math.Round(255d*style.ShadowOpacity/100/layers),1,255),0,0,0));ink.Freeze();
            for(int i=layers;i>=1;i--){var r=frame;r.Offset(style.ShadowX,style.ShadowY);r.Inflate(style.ShadowBlur*i/(double)layers,style.ShadowBlur*i/(double)layers);dc.DrawRectangle(ink,null,r);}
        }
        if(!style.Transparent)dc.DrawRectangle(Ink(style.BackgroundColor),null,frame);
        if(style.BorderWidth>0){var r=frame;double b=style.BorderWidth;r.Inflate(-b/2,-b/2);dc.DrawRectangle(null,new Pen(Ink(style.BorderColor),b),r);}
    }
    public static void Compose(DrawingContext dc,BitmapSource source,EditorDocument doc)
    {
        var l=new ImageLayout(doc.Viewport,doc.Appearance);DrawFrame(dc,l,doc.Appearance);
        dc.PushClip(new RectangleGeometry(OutputClip(l,doc.Appearance)));dc.PushTransform(new MatrixTransform(LayoutMatrix(l)));Draw(dc,source,doc);dc.Pop();dc.Pop();
    }
    public static BitmapSource Render(BitmapSource source,EditorDocument doc,int maxWidth=0)
    {
        var watch=System.Diagnostics.Stopwatch.StartNew();var result=RenderCore(source,doc,maxWidth);RenderMetrics.Add(new(result.PixelWidth,result.PixelHeight,doc.Annotations.Count,watch.Elapsed.TotalMilliseconds,Environment.CurrentManagedThreadId));return result;
    }
    private static BitmapSource RenderCore(BitmapSource source,EditorDocument doc,int maxWidth)
    {
        if(source.PixelWidth!=doc.OriginalWidth||source.PixelHeight!=doc.OriginalHeight)throw new InvalidOperationException("Kích thước ảnh gốc không khớp tài liệu; không tự scale nguồn.");
        var layout=new ImageLayout(doc.Viewport,doc.Appearance);
        if(maxWidth==0&&ImageFidelity.CanCopyPixels(layout))return RenderExact(source,doc,layout);
        double scale=maxWidth>0?Math.Min(1,(double)maxWidth/layout.Width):1;
        int width=Math.Max(1,(int)Math.Round(layout.Width*scale)),height=Math.Max(1,(int)Math.Round(layout.Height*scale));
        var visual=new DrawingVisual();RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.HighQuality);
        using(var dc=visual.RenderOpen()){dc.PushTransform(new ScaleTransform(scale,scale));Compose(dc,source,doc);dc.Pop();}
        var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);bitmap.Freeze();return bitmap;
    }
    private static BitmapSource RenderExact(BitmapSource source,EditorDocument doc,ImageLayout layout)
    {
        // Keep untouched source pixels out of WPF's premultiplied resampling path.
        byte[]? frame=null;var style=doc.Appearance;
        if(!style.Transparent||style.BorderWidth>0||style.Shadow){var visual=new DrawingVisual();using(var dc=visual.RenderOpen())DrawFrame(dc,layout,style);var rendered=new RenderTargetBitmap(layout.Width,layout.Height,96,96,PixelFormats.Pbgra32);rendered.Render(visual);frame=ImageTransfer.Bgra(rendered);}
        source=RasterPixels.Source(source,doc);
        var view=doc.Viewport;
        bool direct=frame==null&&layout.A==1&&layout.B==0&&layout.C==0&&layout.D==1
            && layout.Width==view.Width&&layout.Height==view.Height
            && layout.Canvas==new ImageRect(0,0,view.Width,view.Height)
            && layout.ToOutput(view.X,view.Y)==new ImagePoint(0,0);
        bool hasOverlay=doc.Annotations.Count>0||doc.Recoveries.Count>0;
        BitmapSource? cropped=null;
        if(direct){
            var bgra=ImageTransfer.AsBgra(source);
            cropped=view==new PixelRect(0,0,source.PixelWidth,source.PixelHeight)
                ? bgra : new CroppedBitmap(bgra,new Int32Rect(view.X,view.Y,view.Width,view.Height));
            if(!hasOverlay){
                if(Math.Abs(cropped.DpiX-96)>=.001||Math.Abs(cropped.DpiY-96)>=.001)return ImageTransfer.Detach(cropped);
                if(!cropped.IsFrozen)cropped.Freeze();
                return cropped;
            }
        }
        var pixels=cropped!=null?ImageTransfer.Bgra(cropped):ImageFidelity.CopyPixels(ImageTransfer.Bgra(source),source.PixelWidth,source.PixelHeight,view,layout,frame);
        if(hasOverlay){
            var overlay=new DrawingVisual();using(var dc=overlay.RenderOpen()){
                dc.PushClip(new RectangleGeometry(OutputClip(layout,doc.Appearance)));dc.PushTransform(new MatrixTransform(LayoutMatrix(layout)));
                if(!doc.Appearance.DrawOutsideImage)dc.PushClip(new RectangleGeometry(new Rect(doc.Viewport.X,doc.Viewport.Y,doc.Viewport.Width,doc.Viewport.Height)));DrawOverlays(dc,source,doc);if(!doc.Appearance.DrawOutsideImage)dc.Pop();dc.Pop();dc.Pop();
            }
            var bitmap=new RenderTargetBitmap(layout.Width,layout.Height,96,96,PixelFormats.Pbgra32);
            bitmap.Render(overlay);
            int stride=checked(layout.Width*4),stripe=Math.Min(layout.Height,ImageTransfer.StripeRows(stride));
            var bytes=new byte[checked(stride*stripe)];
            for(int y=0;y<layout.Height;y+=stripe){
                int rows=Math.Min(stripe,layout.Height-y);
                bitmap.CopyPixels(new Int32Rect(0,y,layout.Width,rows),bytes,stride,0);
                ImageFidelity.OverlayPremultiplied(pixels.AsSpan(y*stride,rows*stride),bytes.AsSpan(0,rows*stride));
            }
        }
        return ImageTransfer.Bitmap(layout.Width,layout.Height,pixels);
    }
    private static bool HitLocal(Annotation a,Point p,double tolerance)
    {
        if(ConnectorStudio.IsPath(a))return HitConnector(a,p,tolerance);
        if(ShapeStudio.IsClosed(a.Kind)||ShapeStudio.IsLine(a.Kind))return HitStrokeShape(a,p,tolerance);
        if(a.Kind==AnnotationKind.Freehand){for(int i=0;i<a.Points.Count;i++){var v=a.Points[i];var u=a.Points[Math.Max(0,i-1)];if(Distance(p,new(u.X,u.Y),new(v.X,v.Y))<=tolerance+a.Stroke/2)return true;}return false;}
        if(FocusStudio.Supports(a.Kind))return RegionGeometry(a).FillContains(p)||RegionGeometry(a).StrokeContains(new Pen(Brushes.Black,tolerance*2),p);
        if(a.Kind==AnnotationKind.Callout)return CalloutGeometry(a).FillContains(p)||CalloutGeometry(a).StrokeContains(new Pen(Brushes.Black,tolerance*2+a.Stroke),p);
        var bounds=LocalBounds(a);bounds.Inflate(tolerance,tolerance);return bounds.Contains(p);
    }
}
