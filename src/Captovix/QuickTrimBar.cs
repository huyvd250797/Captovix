using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
namespace Captovix;
// Source-time range editor. Deliberately only changes the draft, never the underlying file.
public sealed class QuickTrimBar : FrameworkElement
{
    private double _min,_max=1,_start,_end=1;private int _drag;
    internal event Action<double,double>? RangeChanged;
    internal void SetRange(double min,double max,double start,double end){_min=min;_max=Math.Max(min+.001,max);_start=Math.Clamp(start,_min,_max);_end=Math.Clamp(end,_start,_max);InvalidateVisual();}
    private double X(double value)=>10+Math.Max(1,ActualWidth-20)*(value-_min)/(_max-_min);
    private Brush Brush(string key)=>TryFindResource(key) as Brush??Brushes.Gray;
    protected override void OnRender(DrawingContext dc){base.OnRender(dc);if(ActualWidth<22)return;double a=X(_start),b=X(_end),w=ActualWidth-20;dc.DrawRoundedRectangle(Brush("Workspace"),null,new Rect(10,9,w,29),5,5);dc.DrawRoundedRectangle(Brush("Soft"),new Pen(Brush("AccentText"),1.5),new Rect(a,9,Math.Max(0,b-a),29),4,4);dc.DrawRoundedRectangle(Brush("AccentText"),null,new Rect(a-4,5,8,37),3,3);dc.DrawRoundedRectangle(Brush("AccentText"),null,new Rect(b-4,5,8,37),3,3);dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,ActualWidth,ActualHeight));}
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){var x=e.GetPosition(this).X;_drag=Math.Abs(x-X(_start))<=Math.Abs(x-X(_end))?1:2;CaptureMouse();Update(x);e.Handled=true;}
    protected override void OnMouseMove(MouseEventArgs e){Cursor=Cursors.SizeWE;if(_drag!=0&&IsMouseCaptured)Update(e.GetPosition(this).X);}
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){if(_drag==0)return;Update(e.GetPosition(this).X);_drag=0;ReleaseMouseCapture();e.Handled=true;}
    protected override void OnLostMouseCapture(MouseEventArgs e){_drag=0;base.OnLostMouseCapture(e);}
    private void Update(double x){var value=_min+(_max-_min)*Math.Clamp((x-10)/Math.Max(1,ActualWidth-20),0,1);if(_drag==1)_start=Math.Min(value,_end);else _end=Math.Max(value,_start);InvalidateVisual();RangeChanged?.Invoke(_start,_end);}
}
