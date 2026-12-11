using Captovix;
using System.Windows;
using System.IO;
internal static class Program
{
    static void Check(bool condition,string label){if(!condition)throw new Exception(label);Console.WriteLine("PASS "+label);}
    [STAThread]static int Main(){try{
        var options=System.Text.Json.JsonSerializer.Deserialize<CaptureWorkflowSettings>("{}")!;
        Check(!options.QuickCapture.Enabled,"Existing settings default Quick Capture OFF");CaptureWorkflowStore.Validate(options);
        options.QuickCapture.Enabled=true;options.QuickCapture.Order.Reverse();options.QuickCapture.Hidden.Add("Pin");var clone=options.Clone();CaptureWorkflowStore.Validate(clone);Check(clone.QuickCapture.Enabled&&clone.QuickCapture.Order[0]=="Pin"&&clone.QuickCapture.Hidden.Contains("Pin"),"Options and tool order survive serialization");
        var screen=new PixelRect(-1920,0,1920,1080);var region=new PixelRect(-1800,150,800,500);var fallback=QuickCaptureLayout.Toolbar(screen,region,700,80,0,0);foreach(var position in new[]{"Top","Bottom","Right","Auto"}){var t=QuickCaptureLayout.Preferred(screen,region,fallback,position);Check(t.Intersect(screen)==t,"Toolbar stays on negative-origin monitor: "+position);}
        var d=new DisplayInfo(@"\\.\DISPLAY1",new(0,0,1920,1080),true,120,120);Check(d.ToString()=="Display 1 · 1920 × 1080 · 125% · Chính"&&d.Label==d.ToString(),"Selected display friendly label");
        var image=ImageTransfer.Bitmap(200,120,Enumerable.Repeat((byte)255,200*120*4).ToArray());
        var doc=new EditorDocument{OriginalWidth=200,OriginalHeight=120};var session=new EditorSession(doc);
        foreach(var tool in QuickCaptureOptions.Tools.Where(t=>t!="Color"&&t!="Measure"&&t!="Ocr"&&t!="Pin")){
            var a=QuickCaptureDraft.Create(tool,new Point(20,20),new Point(90,70),"#EF495B",4,"Test",[new(20,20),new(90,70)],1);Check(a!=null,"Create "+tool);var single=new EditorDocument{OriginalWidth=200,OriginalHeight=120,Annotations=[a!]};single.Validate(200,120,"");var rendered=EditorRenderer.Render(image,single);Check(rendered.PixelWidth==200&&rendered.PixelHeight==120,"Render "+tool+" without resizing");}
        var cover=QuickCaptureDraft.Create("Cover",new(10,10),new(60,60),"#EF495B",4,"",[],1)!;
        session.Change(x=>x.Annotations.Add(cover));var pixels=ImageTransfer.Bgra(EditorRenderer.Render(image,session.Document));int at=(30*200+30)*4;Check(pixels[at]==0&&pixels[at+1]==0&&pixels[at+2]==0&&pixels[at+3]==255,"Opaque privacy cover renders black");
        session.Undo();Check(session.Document.Annotations.Count==0,"Undo removes editable cover");session.Redo();Check(session.Document.Annotations.Count==1,"Redo restores cover");
        var restored=EditorDocument.Deserialize(session.Document.Serialize());restored.Validate(200,120,"");Check(restored.Annotations.Single().Kind==AnnotationKind.Cover,"Editable annotation survives document roundtrip");
        Console.WriteLine("Quick Capture candidate checks passed; physical overlay and multi-monitor tests still required.");return 0;
    }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
