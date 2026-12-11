using Captovix;
using System.IO;
using System.Threading;
internal static class Program
{
    [STAThread] static int Main(){var root=Path.Combine(Path.GetTempPath(),"Captovix-175-check-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);try{
        int n=0;void Check(bool v,string name){if(!v)throw new Exception(name);Console.WriteLine("PASS "+name);n++;}
        string path=Path.Combine(root,"test.bin");var bytes=Enumerable.Range(0,2300000).Select(i=>(byte)(i%251)).ToArray();File.WriteAllBytes(path,bytes);
        var receipt=MediaTrash.Stage(root,"[]",[path],true);Check(!File.Exists(path)&&receipt.Entries[0].Sha256?.Length==64&&File.ReadAllBytes(receipt.Entries[0].Stored).SequenceEqual(bytes),"Verified copy transport (forced on same volume)");
        // Crash window after verified destination publication but before removing original.
        File.Copy(receipt.Entries[0].Stored,path);MediaTrash.RollbackFiles(receipt,"delete");MediaTrash.FinishRollback(receipt);Check(File.ReadAllBytes(path).SequenceEqual(bytes)&&!MediaTrash.HasPending(root),"Recover duplicate verified copies");
        receipt=MediaTrash.Stage(root,"[]",[path],true);MediaTrash.CommitDelete(receipt);MediaTrash.StageRestore(receipt);MediaTrash.CommitRestore(receipt);Check(File.ReadAllBytes(path).SequenceEqual(bytes),"Verified restore roundtrip");
        using(var cancel=new CancellationTokenSource()){try{MediaTrash.Stage(root,"[]",[path],true,cancel.Token,_=>cancel.Cancel());throw new Exception("Expected cancel");}catch(OperationCanceledException){}Check(File.ReadAllBytes(path).SequenceEqual(bytes)&&!MediaTrash.HasPending(root),"Cancelled transfer keeps source and clears journal");}
        receipt=MediaTrash.Stage(root,"[]",[path],true);MediaTrash.CommitDelete(receipt);File.WriteAllText(receipt.Entries[0].Stored,"corrupt");try{MediaTrash.StageRestore(receipt);throw new Exception("Expected invalid checksum");}catch(IOException){}Check(!File.Exists(path)&&File.ReadAllText(receipt.Entries[0].Stored)=="corrupt","Refuse damaged restore without deleting remaining copy");
        var a=new Annotation{Kind=AnnotationKind.Rectangle,X1=10,Y1=10,X2=90,Y2=60,Color="#EF495B",Stroke=5};var b=new Annotation{Kind=AnnotationKind.Ellipse,X1=100,Y1=120,X2=180,Y2=170,Color="#008B92"};Check(SmartAnnotationOperations.ApplyStyle(a,b)&&b.Kind==AnnotationKind.Ellipse&&b.X1==100&&b.Color==a.Color&&b.Stroke==5,"Format painter preserves geometry and kind");
        var mask=new Annotation{Kind=AnnotationKind.Cover,X1=2,Y1=3,X2=20,Y2=30};Check(!SmartAnnotationOperations.ApplyStyle(a,mask),"Format painter cannot modify privacy layers");
        var doc=new EditorDocument{OriginalWidth=200,OriginalHeight=200,Annotations=[a,b]};var json=SmartAnnotationOperations.CreateTemplate(doc,[a.Id,b.Id]);var packet=SmartAnnotationOperations.ValidateTemplate(json);Check(packet.Objects.Count==2,"Reusable vector template validated");
        doc.Annotations.Add(mask);try{SmartAnnotationOperations.CreateTemplate(doc,[mask.Id]);throw new Exception("Expected blocked privacy template");}catch(InvalidDataException){}Check(true,"Reject privacy template");
        var item=new MediaItem{Created=DateTimeOffset.Now,Title="Example"};Check(item.LibraryDay.StartsWith("Hôm nay")&&item.LibraryTitle=="Example","Local time grouping preserves custom title");
        Console.WriteLine($"{n} checks passed. Actual cross-volume and WPF UI acceptance still required.");return 0;
    }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}finally{try{Directory.Delete(root,true);}catch{}}}
}
