using Captovix;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading;
using System.Windows.Threading;
internal static class Program
{
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS: "+name);}
    const BindingFlags Flags=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    [STAThread]static int Main(){try{
        // STA alone does not install a synchronization context for a console test.
        // The actual Editor selection, autosave and media paths await background work.
        var dispatcher=Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        var app=new App();app.InitializeComponent();app.ShutdownMode=ShutdownMode.OnExplicitShutdown;var asm=typeof(Annotation).Assembly;
        app.DispatcherUnhandledException+=(_,e)=>Console.Error.WriteLine("WPF DISPATCHER EXCEPTION: "+e.Exception);
        AppDomain.CurrentDomain.UnhandledException+=(_,e)=>Console.Error.WriteLine("UNHANDLED EXCEPTION: "+e.ExceptionObject);
        Check(dispatcher.CheckAccess()&&Thread.CurrentThread.GetApartmentState()==ApartmentState.STA&&SynchronizationContext.Current is DispatcherSynchronizationContext,"WPF STA dispatcher context installed before window construction");
        var morph=asm.GetType("Captovix.ObjectMorphing",true)!.GetMethod("Convert",Flags)!;
        bool Convert(Annotation a,AnnotationKind k)=>(bool)morph.Invoke(null,[a,k])!;
        var a=new Annotation{Kind=AnnotationKind.Callout,X1=20,Y1=20,X2=200,Y2=100,Color="#EF4444",Stroke=5,FillEnabled=true,FillColor="#FFFFFF",CalloutStyle=CalloutStyle.Pill,Text="Kiểm tra",TailX=210,TailY=130,ExtraCalloutPointers=[new(30,140)]};
        string id=a.Id;Check(Convert(a,AnnotationKind.Rectangle)&&a.Kind==AnnotationKind.Rectangle&&a.Id==id&&a.Width==180&&a.Height==80&&a.Color=="#EF4444"&&a.Stroke==5&&a.FillColor=="#FFFFFF","Morph preserves source style, identity and bounds");
        Check(a.ExtraCalloutPointers==null&&a.MorphCalloutPointers?.Count==2,"Dormant pointers removed from non-callout geometry");a.Color="#EF4444";a.FillColor="#EF4444";a.StrokeEnabled=false;a.Translate(10,10);
        Check(Convert(a,AnnotationKind.Callout)&&a.Text=="Kiểm tra"&&a.Color=="#EF4444"&&a.FillColor=="#FFFFFF"&&a.StrokeEnabled&&a.CalloutStyle==CalloutStyle.Pill&&a.ExtraCalloutPointers?.Count==1&&Math.Abs(a.TailX-220)<.001,"Round trip restores exact callout style and relative pointers");
        Check(Convert(a,AnnotationKind.Rectangle)&&a.Color=="#EF4444"&&a.FillColor=="#EF4444"&&!a.StrokeEnabled,"Revisited rectangle restores its own style");
        a.X2+=40;a.Y2+=20;
        Check(Convert(a,AnnotationKind.Callout)&&a.Width==220&&a.Height==100&&a.Color=="#EF4444"&&a.CalloutStyle==CalloutStyle.Pill,"Round trip preserves current resized body");
        var session=new EditorSession(new EditorDocument{OriginalWidth=600,OriginalHeight=400,Annotations=[a]});
        session.Change(d=>Convert(d.Annotations[0],AnnotationKind.Rectangle));
        session.Change(d=>d.Annotations[0].Color="#26986B");
        session.Change(d=>Convert(d.Annotations[0],AnnotationKind.Callout));
        Check(session.Document.Annotations[0].Color=="#EF4444","Callout independent of changed rectangle");
        session.Undo();Check(session.Document.Annotations[0].Kind==AnnotationKind.Rectangle&&session.Document.Annotations[0].Color=="#26986B","Undo restores previous style and kind");
        session.Redo();Check(session.Document.Annotations[0].Kind==AnnotationKind.Callout&&session.Document.Annotations[0].Color=="#EF4444","Redo restores callout");
        session.Change(d=>Convert(d.Annotations[0],AnnotationKind.Rectangle));Check(session.Document.Annotations[0].Color=="#26986B","History retains the rectangle style memory");
        var independent=new Annotation{Kind=AnnotationKind.Callout,CalloutStyle=CalloutStyle.Pill,Color="#123456",X2=120,Y2=80};
        Convert(independent,AnnotationKind.Rectangle);Convert(independent,AnnotationKind.Callout);
        Check(independent.Color=="#123456","Memory is isolated by object");
        var memoryProperty=typeof(Annotation).GetProperty("MorphStyleMemory",Flags)!;
        var persisted=EditorDocument.Deserialize(session.Document.Serialize()).Annotations[0];
        Check(memoryProperty.GetValue(persisted)==null,"Style memory is not serialized into document files");
        var copied=session.Document.Annotations[0].Copy();Convert(copied,AnnotationKind.Callout);
        Check(copied.Color=="#EF4444"&&session.Document.Annotations[0].Kind==AnnotationKind.Rectangle,"Copied memory is independent");
        a.Locked=true;Check(!Convert(a,AnnotationKind.Rectangle),"Locked object excluded");a.Locked=false;a.Kind=AnnotationKind.Cover;Check(!Convert(a,AnnotationKind.Rectangle),"Privacy redaction excluded");
        var arrow=new Annotation{Kind=AnnotationKind.Arrow,X1=200,Y1=90,X2=50,Y2=20,Route=ConnectorRoute.Curve,Control=new(100,110)};
        Check(Convert(arrow,AnnotationKind.Ellipse),"Arrow can morph into a shape");
        var arrowCopy=System.Text.Json.JsonSerializer.Deserialize<Annotation>(System.Text.Json.JsonSerializer.Serialize(arrow))!;
        arrowCopy.Translate(10,5);
        Check(Convert(arrowCopy,AnnotationKind.Arrow)&&arrowCopy.Route==ConnectorRoute.Curve&&arrowCopy.X1>arrowCopy.X2
            &&arrowCopy.Y1>arrowCopy.Y2&&arrowCopy.Control is {} control&&Math.Abs(control.X-110)<.01&&Math.Abs(control.Y-115)<.01,
            "Arrow routing, endpoint direction and relative control survive document round-trip");
        var root=new StackPanel{Margin=new Thickness(12)};var key=new TextBox{Text="Ctrl + Alt + PrintScreen",IsReadOnly=true};var combo=new ComboBox{ItemsSource=new[]{"Display 1 · 1920×1080 · 125%"},SelectedIndex=0};var url=new TextBox{Text="https://example.invalid/releases/long-path",TextWrapping=TextWrapping.Wrap,MinHeight=56};root.Children.Add(key);root.Children.Add(combo);root.Children.Add(url);
        var normalize=asm.GetType("Captovix.ProfessionalControls",true)!.GetMethod("NormalizeSettings",Flags)!;normalize.Invoke(null,[root]);var w=new Window{Width=480,Height=300,Content=root,ShowInTaskbar=false};w.Show();w.UpdateLayout();key.ApplyTemplate();key.UpdateLayout();
        var caret=key.GetRectFromCharacterIndex(4);Check(key.ActualHeight>=36&&caret.Height>=8&&caret.Bottom<=key.ActualHeight+1,"Hotkey text has visible line-height in actual WPF layout");Check(url.ActualHeight>=56&&combo.ActualHeight>=36,"Wrapped fields retain larger minimum and combo is readable");w.Close();
        var bar=new QuickTrimBar{Height=47};bar.Measure(new Size(360,47));bar.Arrange(new Rect(0,0,360,47));bar.UpdateLayout();Check(bar.ActualWidth==360,"Trim range has measured width");
        var budget=asm.GetType("Captovix.StudioPosterBudget",true)!.GetMethod("Size",Flags)!;
        (int Width,int Height) Budget(double width,double height)=>((int,int))budget.Invoke(null,[width,height])!;
        Check(Budget(3840,2160)==(1920,1080)&&Budget(0,0)==(1280,720)&&Budget(1200,600)==(1200,600),"Poster budget is bounded and follows preview size");
        var main=new MainWindow();var media=(ListBox)main.FindName("MediaList");var panel=media.ItemsPanel;var containerStyle=media.ItemContainerStyle;
        var apply=typeof(MainWindow).GetMethod("ApplyLibraryLayout",Flags)!;
        var exit=typeof(MainWindow).GetMethod("ExitVideoStudio",Flags)!;
        var studioField=typeof(MainWindow).GetField("_videoStudio",Flags)!;
        var exitingField=typeof(MainWindow).GetField("_videoStudioExiting",Flags)!;
        for(int i=0;i<20;i++){studioField.SetValue(main,true);exit.Invoke(main,null);apply.Invoke(main,null);}
        Check(ReferenceEquals(panel,media.ItemsPanel)&&ReferenceEquals(containerStyle,media.ItemContainerStyle),"Twenty idle Studio exits do not rebuild the library virtualization templates");
        Check(!(bool)studioField.GetValue(main)!&&!(bool)exitingField.GetValue(main)!,"Studio exit guard resets after repeated idle exits");
        // Nested WPF windows/dispatcher frames must not leave the console host with
        // a null context. Keep the same owner for the entire real-media scenario.
        dispatcher.VerifyAccess();
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        StudioRecallRegression.Run(main);
        main.Close();
        Console.WriteLine("Quick Video Editor / Settings / Morphing candidate checks passed. Real video playback, all pages and physical DPI still require acceptance.");return 0;
    }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
