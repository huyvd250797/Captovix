using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
namespace Captovix;

// Geometry-only map: avoids a second image render and never samples raw pixels.
public sealed class EditorMiniMap : FrameworkElement
{
    private Size _extent;
    private Rect _visible;
    private ImageSource? _thumbnail;
    public void SetThumbnail(ImageSource? image){if(ReferenceEquals(_thumbnail,image))return;_thumbnail=image;InvalidateVisual();}
    public event Action<double,double>? Navigate;
    public EditorMiniMap(){Focusable=false;ClipToBounds=true;Cursor=Cursors.Hand;}
    public void SetView(Size extent,Rect visible){if(_extent==extent&&_visible==visible)return;_extent=extent;_visible=visible;InvalidateVisual();}
    private Rect MapBounds(){if(_extent.Width<=0||_extent.Height<=0||ActualWidth<=4||ActualHeight<=4)return Rect.Empty;double s=Math.Min((ActualWidth-4)/_extent.Width,(ActualHeight-4)/_extent.Height);return new((ActualWidth-_extent.Width*s)/2,(ActualHeight-_extent.Height*s)/2,_extent.Width*s,_extent.Height*s);}
    protected override void OnRender(DrawingContext dc){base.OnRender(dc);dc.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));var b=MapBounds();if(b.IsEmpty)return;dc.DrawRectangle(Brushes.SlateGray,new Pen(Brushes.LightSlateGray,1),b);if(_thumbnail!=null)dc.DrawImage(_thumbnail,b);var v=Rect.Intersect(_visible,new Rect(_extent));if(!v.IsEmpty){var rect=new Rect(b.X+v.X/_extent.Width*b.Width,b.Y+v.Y/_extent.Height*b.Height,v.Width/_extent.Width*b.Width,v.Height/_extent.Height*b.Height);dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(65,49,155,255)),new Pen(Brushes.DeepSkyBlue,1.5),rect);}}
    private void Move(Point p){var b=MapBounds();if(b.IsEmpty)return;Navigate?.Invoke(Math.Clamp((p.X-b.X)/b.Width,0,1),Math.Clamp((p.Y-b.Y)/b.Height,0,1));}
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){base.OnMouseLeftButtonDown(e);CaptureMouse();Move(e.GetPosition(this));e.Handled=true;}
    protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(IsMouseCaptured&&e.LeftButton==MouseButtonState.Pressed)Move(e.GetPosition(this));}
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){base.OnMouseLeftButtonUp(e);if(IsMouseCaptured){ReleaseMouseCapture();e.Handled=true;}}
}
public sealed partial class EditorSurface
{
    public bool AdaptiveGridVisible {get;private set;}
    public bool AdaptiveRulerVisible {get;private set;}
    public void SetAdaptiveGuides(bool grid,bool ruler){AdaptiveGridVisible=grid;AdaptiveRulerVisible=ruler;InvalidateVisual();}
    private void DrawAdaptiveGridAndRuler(DrawingContext dc,ImageLayout layout)
    {
        if(!AdaptiveGridVisible&&!AdaptiveRulerVisible)return;
        double w=layout.Width*Zoom,h=layout.Height*Zoom;if(w<=0||h<=0)return;
        // Coarsen visual lines at low zoom; logical snap still uses 20 output pixels.
        double grid=20;while(grid*Zoom<12||layout.Width/grid+layout.Height/grid>500)grid*=2;
        var pen=new Pen(new SolidColorBrush(Color.FromArgb(100,100,150,190)),.7);var bounds=new Rect(WorkspacePad,WorkspacePad,w,h);
        dc.PushClip(new RectangleGeometry(bounds));
        if(AdaptiveGridVisible){for(double x=grid;x<layout.Width;x+=grid)dc.DrawLine(pen,new(WorkspacePad+x*Zoom,WorkspacePad),new(WorkspacePad+x*Zoom,WorkspacePad+h));for(double y=grid;y<layout.Height;y+=grid)dc.DrawLine(pen,new(WorkspacePad,WorkspacePad+y*Zoom),new(WorkspacePad+w,WorkspacePad+y*Zoom));}
        dc.Pop();
        if(AdaptiveRulerVisible){double step=20;while(step*Zoom<55||layout.Width/step+layout.Height/step>300)step*=2;
            var labelBrush=TryFindResource("Text") as Brush??Brushes.White;var rulerBrush=TryFindResource("Surface") as Brush??Brushes.DimGray;
            dc.DrawRectangle(rulerBrush,null,new Rect(WorkspacePad,0,w,WorkspacePad));dc.DrawRectangle(rulerBrush,null,new Rect(0,WorkspacePad,WorkspacePad,h));
            var tick=new Pen(labelBrush,.7);double dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
            for(double x=0;x<layout.Width;x+=step){double px=WorkspacePad+x*Zoom;dc.DrawLine(tick,new(px,WorkspacePad-5),new(px,WorkspacePad));dc.DrawText(new FormattedText(x.ToString("0"),System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),10,labelBrush,dpi),new(px+2,2));}
            for(double y=0;y<layout.Height;y+=step){double py=WorkspacePad+y*Zoom;dc.DrawLine(tick,new(WorkspacePad-5,py),new(WorkspacePad,py));dc.PushTransform(new RotateTransform(-90,10,py));dc.DrawText(new FormattedText(y.ToString("0"),System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),10,labelBrush,dpi),new(10,py));dc.Pop();}
        }
    }
}
