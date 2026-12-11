using Captovix;
using System.Windows;
using System.Windows.Media.Imaging;
internal static class Program
{
    static void Check(bool condition,string message){if(!condition)throw new Exception(message);Console.WriteLine("PASS "+message);}
    static Annotation Shape(AnnotationKind kind=AnnotationKind.Rectangle)=>new(){Kind=kind,X1=10,Y1=10,X2=60,Y2=50,Color="#EF495B"};
    [STAThread]static int Main(){try{
        Check(AdaptiveEditorOperations.Matches("Đổi tên đối tượng rename","doi tuong"),"Vietnamese search without diacritics");
        Check(AdaptiveEditorOperations.Matches("Ảnh vừa khung fit canvas","fit canvas")&&!AdaptiveEditorOperations.Matches("Ảnh vừa khung","unknown"),"Command aliases and no match");
        var d=new EditorDocument{OriginalWidth=200,OriginalHeight=120};var session=new EditorSession(d);var a=Shape();var b=Shape(AnnotationKind.Callout);b.TailX=75;b.TailY=80;
        session.Change(x=>x.Annotations.Add(a));session.Change(x=>x.Annotations.Add(b));session.Change(x=>x.Annotations[0].Color="#258CFF");
        Check(session.HistoryPosition==3&&session.HistoryLabels.Count==4,"Existing history exposes all retained states");
        int changed=0;session.Changed+=()=>changed++;session.JumpHistory(1);Check(session.Document.Annotations.Count==1&&session.Document.Annotations[0].Color=="#EF495B"&&changed==1,"Jump backward, one change event");
        session.JumpHistory(3);Check(session.Document.Annotations.Count==2&&session.Document.Annotations[0].Color=="#258CFF"&&changed==2,"Jump forward to exact state");
        session.Undo();session.Change(x=>x.Annotations[0].Color="#26986B");Check(!session.CanRedo&&session.HistoryLabels.Count==session.HistoryPosition+1,"Branch clears redo");
        var order=new EditorDocument{OriginalWidth=200,OriginalHeight=120,Annotations=[a.Copy(),b.Copy(),Shape(AnnotationKind.Cover)]};var ids=order.Annotations.Select(x=>x.Id).ToArray();
        Check(AdaptiveEditorOperations.ReorderSibling(order,[ids[0]],[ids[1]],null,true)&&order.Annotations[1].Id==ids[0],"Drag reorder within same tier");
        Check(!AdaptiveEditorOperations.ReorderSibling(order,[ids[0]],[ids[2]],null,true),"Reject crossing redaction tier");
        order.Annotations[1].Locked=true;Check(!AdaptiveEditorOperations.ReorderSibling(order,[ids[0]],[ids[1]],null,false),"Locked layer cannot be reordered");order.Annotations[1].Locked=false;
        order.Annotations[2].Visible=false;Check(AdaptiveEditorOperations.HiddenPrivacy(order),"Hidden privacy detected");order.Annotations[2].Visible=true;
        var grid=AdaptiveEditorOperations.GridSnap(new(11,11,30,20),new(7,8),20,4,false,7,8);Check(grid.X==9&&grid.Y==9&&grid.GuideX==20&&grid.GuideY==20,"Grid snap in output pixels");
        var guide=AdaptiveEditorOperations.GridSnap(new(11,11,30,20),new(7,8,18,null),20,4,true,7,0);Check(guide.X==7&&guide.GuideX==18&&guide.Y==8,"Existing guide and axis lock take precedence");
        var pixels=Enumerable.Repeat((byte)255,200*120*4).ToArray();var image=ImageTransfer.Bitmap(200,120,pixels);var surface=new EditorSurface();surface.Load(image,new EditorSession(order));var before=ImageTransfer.Bgra(surface.Flatten());surface.SetAdaptiveGuides(true,true);surface.Measure(new Size(250,170));surface.Arrange(new Rect(0,0,250,170));surface.UpdateLayout();Check(before.SequenceEqual(ImageTransfer.Bgra(surface.Flatten())),"Grid and rulers do not appear in exported pixels");
        var map=new EditorMiniMap();map.SetView(new Size(200,120),new Rect(40,20,80,60));map.Measure(new Size(144,80));map.Arrange(new Rect(0,0,144,80));var bmp=new RenderTargetBitmap(144,80,96,96,System.Windows.Media.PixelFormats.Pbgra32);bmp.Render(map);Check(bmp.PixelWidth==144,"Geometry-only minimap renders");
        Console.WriteLine("Adaptive Editor candidate checks passed. Physical DPI, drag and keyboard acceptance still required.");return 0;
    }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
