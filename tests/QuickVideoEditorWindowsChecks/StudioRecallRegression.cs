using Captovix;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal static class StudioRecallRegression
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
    private static void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS: "+label);}
    private static void Stage(string label){Console.WriteLine("STAGE: "+label);Console.Out.Flush();}
    private static void WaitFor(Dispatcher dispatcher,Func<bool> ready,string label,int seconds=20)
    {
        dispatcher.VerifyAccess();
        Stage(label);
        var watch=Stopwatch.StartNew();
        while(!ready()){
            if(watch.Elapsed.TotalSeconds>seconds)throw new TimeoutException(label);
            // Pump the actual window's dispatcher, never a dispatcher created on
            // a worker by accident. Await continuations must return to this STA.
            var frame=new DispatcherFrame();dispatcher.BeginInvoke(()=>frame.Continue=false,DispatcherPriority.Background);
            Dispatcher.PushFrame(frame);dispatcher.VerifyAccess();Thread.Sleep(10);
        }
        Console.WriteLine("READY: "+label);
    }
    internal static void Run(MainWindow window)
    {
        var dispatcher=window.Dispatcher;
        dispatcher.VerifyAccess();
        Check(SynchronizationContext.Current is DispatcherSynchronizationContext,"Real media fixture runs with a WPF dispatcher synchronization context");
        // A worker continuation must come back to the window owner, not just
        // happen to run on some STA. Exercise this before asynchronous selection.
        var ownerThread=Environment.CurrentManagedThreadId;
        async Task VerifyContinuation(){await Task.Run(()=>Thread.Sleep(10));dispatcher.VerifyAccess();Check(Environment.CurrentManagedThreadId==ownerThread,"Async continuation returns to window owner");}
        var continuation=VerifyContinuation();
        WaitFor(dispatcher,()=>continuation.IsCompleted,"Verify actual dispatcher continuation");
        continuation.GetAwaiter().GetResult();
        Stage("Create real image and MP4 fixtures");
        var type=typeof(MainWindow);var asm=typeof(Annotation).Assembly;
        object? Invoke(string name,params object?[] args)=>type.GetMethod(name,Flags)!.Invoke(window,args);
        object? Field(string name)=>type.GetField(name,Flags)!.GetValue(window);
        bool Flag(string name)=>(bool)Field(name)!;
        var root=Path.Combine(App.DataRoot,"studio-recall-fixture");Directory.CreateDirectory(root);
        var imagePath=Path.Combine(root,"image.png");var videoPath=Path.Combine(root,"video.mp4");
        var bitmap=BitmapSource.Create(640,400,96,96,PixelFormats.Bgra32,null,Enumerable.Repeat((byte)255,640*400*4).ToArray(),640*4);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var file=File.Create(imagePath))encoder.Save(file);
        var ffmpeg=(string?)asm.GetType("Captovix.VideoTrimExport",true)!.GetMethod("FindFfmpeg",Flags)!.Invoke(null,null);
        if(string.IsNullOrWhiteSpace(ffmpeg))throw new FileNotFoundException("Required real Studio regression fixture: FFmpeg not found in application output or PATH.");
        var start=new ProcessStartInfo(ffmpeg){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
        foreach(var arg in new[]{"-nostdin","-hide_banner","-loglevel","error","-y","-f","lavfi","-i","testsrc2=size=320x180:rate=30:duration=4","-f","lavfi","-i","sine=frequency=440:sample_rate=48000:duration=4","-c:v","libx264","-pix_fmt","yuv420p","-threads","1","-c:a","aac","-shortest",videoPath})start.ArgumentList.Add(arg);
        using(var process=Process.Start(start)??throw new IOException("Could not generate Studio fixture")){
            var error=process.StandardError.ReadToEndAsync();if(!process.WaitForExit(30000)){process.Kill(true);throw new TimeoutException("FFmpeg fixture timeout");}
            if(process.ExitCode!=0)throw new IOException(error.GetAwaiter().GetResult());
        }
        // Real camera sidecar opens a second native player, not a fake state flag.
        var cameraPath=videoPath+".camera.mp4";File.Copy(videoPath,cameraPath,true);
        var cameraType=asm.GetType("Captovix.VideoCamera",true)!;
        var camera=cameraType.GetMethod("Imported",Flags)!.Invoke(null,[cameraPath,TimeSpan.FromSeconds(4),TimeSpan.Zero])!;
        File.WriteAllText(videoPath+".camera.json",System.Text.Json.JsonSerializer.Serialize(camera,cameraType));
        var image=new MediaItem{Title="Recall fixture",FilePath=imagePath,Width=640,Height=400};
        var video=new MediaItem{Title="Studio fixture",FilePath=videoPath,IsVideo=true,Width=320,Height=180,Seconds=4};
        var media=(ListBox)window.FindName("MediaList");var surface=(EditorSurface)window.FindName("Surface");
        Stage("Show and initialize real editor window");
        window.Show();window.UpdateLayout();
        dispatcher.VerifyAccess();
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        // Only the test fixture's in-memory mutation authorization is enabled. The
        // production license checks and button entry points are unchanged.
        EditorSession.AuthorizeMutation=()=>true;
        Stage("Select real image in MediaList");
        media.ItemsSource=new[]{image,video};media.SelectedItem=image;
        WaitFor(dispatcher,()=>surface.Session!=null&&ReferenceEquals(Field("_activeItem"),image),"Open real image fixture");
        Stage("Run actual tool selection and style recall commands");
        var session=surface.Session!;
        var frameAnnotation=new Annotation{Kind=AnnotationKind.Rectangle,X1=20,Y1=20,X2=200,Y2=100,FillEnabled=true,StrokeEnabled=false,FillColor="#EF4444",Color="#EF4444"};
        var callout=new Annotation{Kind=AnnotationKind.Callout,X1=240,Y1=120,X2=440,Y2=220,FillEnabled=true,StrokeEnabled=true,FillColor="#FFFFFF",Color="#EF4444",CalloutStyle=CalloutStyle.Pill,Text="Original callout",TailX=440,TailY=240};
        session.Change(d=>d.Annotations.AddRange([frameAnnotation,callout]));
        surface.SelectIds([frameAnnotation.Id],frameAnnotation.Id);session.Change(d=>d.Annotations.Single(x=>x.Id==frameAnnotation.Id).Stroke=5);
        surface.SelectIds([callout.Id],callout.Id);session.Change(d=>d.Annotations.Single(x=>x.Id==callout.Id).Stroke=4);
        // The exact common path reached by toolbar/hotkeys after license validation.
        Invoke("SelectUserTool",EditorTool.Shape);
        Check(surface.Selected is {Kind:AnnotationKind.Rectangle,StrokeEnabled:false,FillEnabled:true,FillColor:"#EF4444"}&&surface.Selected.Id==callout.Id&&surface.Selected.Width==200,"First morph recalls previously used rectangle format from a different object");
        session.Change(d=>d.Annotations.Single(x=>x.Id==callout.Id).FillColor="#26986B");
        Invoke("SelectUserTool",EditorTool.Callout);
        Check(surface.Selected is {Kind:AnnotationKind.Callout,CalloutStyle:CalloutStyle.Pill,FillColor:"#FFFFFF",Color:"#EF4444",StrokeEnabled:true,Text:"Original callout"}&&surface.Selected.Id==callout.Id,"Toolbar path restores exact pill, white fill, red border and object text");
        Invoke("SelectUserTool",EditorTool.Shape);
        Check(surface.Selected is {Kind:AnnotationKind.Rectangle,FillColor:"#26986B",StrokeEnabled:false},"Toolbar round-trip remembers independently edited rectangle");
        var explicitStyle=new Annotation{Kind=AnnotationKind.Callout,CalloutStyle=CalloutStyle.Ellipse,Color="#258CFF",FillColor="#FFFFFF",Stroke=3,FillEnabled=true};
        Invoke("ChooseStyle",explicitStyle);
        Check(surface.Selected is {Kind:AnnotationKind.Callout,CalloutStyle:CalloutStyle.Ellipse,Color:"#258CFF",Text:"Original callout"}&&surface.Selected.Id==callout.Id,"Explicit style tile follows the same selection-preserving path");
        surface.SelectIds([frameAnnotation.Id],frameAnnotation.Id);Invoke("SelectUserTool",EditorTool.Callout);
        Check(surface.Selected is {Kind:AnnotationKind.Callout,CalloutStyle:CalloutStyle.Ellipse,Color:"#258CFF",Text:""}&&surface.Selected.Id==frameAnnotation.Id,"Cross-object last-used style never copies another object's text");
        surface.SelectIds([]);Invoke("SelectUserTool",EditorTool.Shape);
        Check(session.Document.Annotations.Count==2&&surface.Selected==null,"Unselected tool switch leaves both existing objects unchanged");
        Stage("Morphing off preserves object and independently recalls drawing style");
        var workflow=(CaptureWorkflowSettings)Field("_workflow")!;
        var toggle=(CheckBox)window.FindName("MorphingToggle");
        Check(new CaptureWorkflowSettings().SmartObjectMorphing,"New user defaults to morphing enabled");
        toggle.IsChecked=false;
        Check(!((CaptureWorkflowSettings)Field("_workflow")!).SmartObjectMorphing,"Toggle immediately updates editor behavior");
        Check(!CaptureWorkflowStore.Load(App.DataRoot,out _).SmartObjectMorphing,"Disabled preference survives store reload");
        surface.SelectIds([callout.Id],callout.Id);string unchanged=session.Document.Serialize();
        Invoke("SelectUserTool",EditorTool.Shape);
        Check(session.Document.Serialize()==unchanged&&surface.Selected==null,"Morphing off selects drawing tool without changing any object");
        Invoke("SelectUserTool",EditorTool.Callout);
        Check(session.Document.Serialize()==unchanged,"Drawing tool roundtrip while disabled adds no document edits");
        var drawingStyle=(Annotation)Invoke("StudioTarget")!;
        Check(drawingStyle.Kind==AnnotationKind.Callout&&drawingStyle.CalloutStyle==CalloutStyle.Ellipse&&drawingStyle.Color=="#258CFF","Morphing off still restores exact last-used callout variant and color");
        toggle.IsChecked=true;
        Check(((CaptureWorkflowSettings)Field("_workflow")!).SmartObjectMorphing&&CaptureWorkflowStore.Load(App.DataRoot,out _).SmartObjectMorphing,"Enabled preference persists and applies without restart");
        Stage("Switch from edited image to real video; await editor save");
        media.SelectedItem=video;
        WaitFor(dispatcher,()=>ReferenceEquals(Field("_videoItem"),video)&&Field("_timeline")!=null&&(Flag("_videoReady")||Flag("_videoDecoderSuspended")),"Actual H.264 source opened");
        var player=(MediaElement)window.FindName("VideoPreview");var cameraPlayer=(MediaElement)window.FindName("CameraPreview");
        var poster=(Image)window.FindName("VideoPausedFrame");
        var verified=(HashSet<string>)Field("_verifiedVideoSources")!;
        void Enter(){Stage("Enter Studio");Invoke("EnterVideoStudio");WaitFor(dispatcher,()=>Flag("_videoStudio")&&Flag("_videoReady")&&player.Source!=null&&Flag("_cameraOpened")&&cameraPlayer.Source!=null,"Actual Studio main and camera media opened");}
        void Exit(){Stage("Exit Studio and check native decoder release");Invoke("ExitVideoStudio");Check(!Flag("_videoStudio")&&Flag("_videoDecoderSuspended")&&!Flag("_videoReady")&&player.Source==null&&cameraPlayer.Source==null,"Studio exit releases real native video and camera before poster completion");}
        Enter();
        var timelineDock=(Grid)window.FindName("StudioTimelineGrid");
        var timelinePanel=(FrameworkElement)window.FindName("VideoStudioTimeline");
        Check(ReferenceEquals(timelinePanel.Parent,timelineDock)&&Flag("_studioLayoutMounted"),"Studio mounts timeline in independent resizable panel");
        Invoke("StudioLayout_Click",new Button{Tag="timeline"},new RoutedEventArgs());
        Check(((FrameworkElement)window.FindName("StudioTimelineDock")).Visibility==Visibility.Collapsed,"Timeline panel can be hidden");
        Invoke("StudioLayout_Click",new Button{Tag="reset"},new RoutedEventArgs());
        Check(((FrameworkElement)window.FindName("StudioTimelineDock")).Visibility==Visibility.Visible,"Reset restores default timeline");
        Invoke("StartVideoPlayback");WaitFor(dispatcher,()=>Flag("_playing")&&player.Position>TimeSpan.FromMilliseconds(100),"Real Studio playback advances");
        Exit();
        Check(ReferenceEquals(timelinePanel.Parent,window.FindName("VideoTools"))&&!Flag("_studioLayoutMounted"),"Studio exit restores original viewer hierarchy");
        WaitFor(dispatcher,()=>Field("_videoPosterWork")==null,"Poster worker completed");
        Check(poster.Source!=null&&player.Source==null&&cameraPlayer.Source==null,"Successful poster leaves both native media sources closed");
        Enter();verified.Clear();Exit();WaitFor(dispatcher,()=>Field("_videoPosterWork")==null,"Unavailable verified poster path returned");
        Check(Flag("_videoPosterFailed")&&poster.Source==null&&player.Source==null&&cameraPlayer.Source==null,"Failed poster never reopens either decoder");
        Enter();Exit();WaitFor(dispatcher,()=>Field("_videoPosterWork")==null,"Re-entry poster completed");
        Check(poster.Source!=null&&player.Source==null&&cameraPlayer.Source==null,"Re-entering after failed preview and exiting recovers correctly");
        Stage("Select image after real Studio cycles");
        media.SelectedItem=image;WaitFor(dispatcher,()=>ReferenceEquals(Field("_activeItem"),image)&&surface.Session!=null,"Switch back to image after real Studio");
        Check(Field("_timeline")==null&&Field("_videoAudioCancellation")==null&&player.Source==null&&cameraPlayer.Source==null,"Image Editor has no active video project or decoder after Studio");
        Console.WriteLine("Real-video lifecycle assertions complete; GPU/CPU/FPS still need hardware benchmark.");
    }
}
