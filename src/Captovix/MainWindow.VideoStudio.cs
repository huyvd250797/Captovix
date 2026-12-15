using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Captovix;

public partial class MainWindow
{
    private bool _videoStudio;
    private bool _videoStudioExiting;
    private (WindowStyle Style,ResizeMode Resize,WindowState State,Rect Bounds)? _videoStudioWindow;
    private (Visibility Visibility,GridLength Width,double Minimum)? _videoInspectorBefore;

    private void UpdateVideoWorkspace()
    {
        bool video=_videoItem!=null;
        bool studio=video&&_videoStudio;
        if(!video||studio)ResetQuickVideo();
        bool quick=video&&_quickVideo&&!studio;
        QuickVideoButton.Visibility=video&&!studio?Visibility.Visible:Visibility.Collapsed;
        QuickVideoButton.Content=quick?"Thoát chỉnh sửa nhanh":"Chỉnh sửa nhanh";
        QuickVideoPanel.Visibility=quick?Visibility.Visible:Visibility.Collapsed;
        VideoMusicButton.Visibility=studio?Visibility.Visible:Visibility.Collapsed;
        ImageInspectorHeading.Visibility=video?Visibility.Collapsed:Visibility.Visible;
        VideoTools.Visibility=video?Visibility.Visible:Visibility.Collapsed;
        VideoMarkTools.Visibility=VideoInspector.Visibility=studio?Visibility.Visible:Visibility.Collapsed;
        VideoStudioTimeline.Visibility=VideoStudioCommands.Visibility=studio||quick?Visibility.Visible:Visibility.Collapsed;
        VideoAddClipButton.Visibility=VideoSplitButton.Visibility=VideoDeleteClipButton.Visibility=
            VideoExportButton.Visibility=studio?Visibility.Visible:Visibility.Collapsed;
        VideoStripScroll.MaxHeight=quick?146:238;
        VideoStudioBack.Visibility=studio?Visibility.Visible:Visibility.Collapsed;
        VideoStudioButton.Visibility=studio?Visibility.Collapsed:Visibility.Visible;
        VideoViewerSeek.Visibility=studio||quick?Visibility.Collapsed:Visibility.Visible;
        MainChrome.Visibility=CaptureActions.Visibility=LibraryPane.Visibility=studio?Visibility.Collapsed:Visibility.Visible;
        if(video){
            _videoInspectorBefore??=(InspectorPane.Visibility,InspectorColumn.Width,InspectorColumn.MinWidth);
            InspectorPane.Visibility=studio?Visibility.Visible:Visibility.Collapsed;
            InspectorColumn.MinWidth=studio?210:0;
            InspectorColumn.Width=studio?new GridLength(Math.Max(260,_inspectorWidth)):new GridLength(0);
            MainInspectorSplitter.Visibility=studio?Visibility.Visible:Visibility.Collapsed;
        }else if(_videoInspectorBefore is {} previous){
            _videoInspectorBefore=null;
            InspectorPane.Visibility=previous.Visibility;
            InspectorColumn.MinWidth=previous.Minimum;
            InspectorColumn.Width=previous.Width;
            MainInspectorSplitter.Visibility=Visibility.Visible;
        }
        if(studio){
            LibraryColumn.MinWidth=0;
            LibraryColumn.Width=new(0);
            FilmstripRow.MinHeight=0;
            FilmstripRow.Height=new(0);
            FilmstripSplitter.Visibility=LibrarySplitter.Visibility=Visibility.Collapsed;
            Grid.SetColumn(EditorPane,0);
            Grid.SetColumnSpan(EditorPane,3);
        }else ApplyLibraryLayout();
        UpdateVideoMarks();
    }

    private void VideoStudio_Click(object sender,RoutedEventArgs e)
    {
        if(_videoStudio){ExitVideoStudio();return;}
        if(!RequireLicense())return;
        EnterVideoStudio();
    }

    private void EnterVideoStudio()
    {
        if(!VideoCanEdit||_videoFullscreen!=null||_videoStudio||_videoStudioExiting)return;
        PauseVideoForEditing();
        _videoStudio=true;
        _videoPosterFailed=false;
        if(_videoDecoderSuspended)OpenVideoMedia();
        else CancelVideoPoster();
        var bounds=RestoreBounds;
        _videoStudioWindow=(WindowStyle,ResizeMode,WindowState,bounds);
        WindowState=WindowState.Normal;
        WindowStyle=WindowStyle.None;
        ResizeMode=ResizeMode.NoResize;
        WindowState=WindowState.Maximized;
        UpdateVideoWorkspace();
        RefreshVideoControls();
        RequestVideoAudio();
        VideoStudioBack.Focus();
    }

    private void ExitVideoStudio()
    {
        if(!_videoStudio||_exportInProgress||_videoStudioExiting)return;
        using var measurement=PerformanceTimings.Measure("video.studio.exit");
        if(!_videoDetaching&&!CommitVideoInlineText())return;
        _videoStudioExiting=true;
        try{
        _videoSeekWork?.Abort();_videoSeekWork=null;_queuedVideoSeek=null;
        _viewerIdle.Stop();
        PauseVideoForEditing();
        _videoStudio=false;
        ResetQuickVideo();
        ClearVideoAudio();
        VideoStrip.Show(null,null);
        VideoFavoriteTiles.Children.Clear();
        VideoCalloutTiles.Children.Clear();
        _videoFavoriteKey=_videoCalloutGalleryKey=null;
        _videoShownFavorites=null;
        _videoMotionShownClip=null;
        _previousVideoTracks=null;
        ClearVideoVisuals();
        ReleaseCameraPreview();

        SetVideoTool(null);
        _selectedVideoTrack=null;
        if(_videoStudioWindow is {} saved){
            WindowState=WindowState.Normal;
            WindowStyle=saved.Style;
            ResizeMode=saved.Resize;
            if(!saved.Bounds.IsEmpty&&saved.Bounds.Width>0&&saved.Bounds.Height>0){
                Left=saved.Bounds.Left;Top=saved.Bounds.Top;Width=saved.Bounds.Width;Height=saved.Bounds.Height;
            }
            WindowState=saved.State;
        }
        _videoStudioWindow=null;
        UpdateVideoWorkspace();
        }finally{_videoStudioExiting=false;}
        if(_videoDetaching)return;
        // Release native media synchronously, then render an optional idle poster.
        // Failure or cancellation of the poster cannot keep either decoder open.
        if(_timeline!=null)SuspendVideoDecoder();else{ReleaseVideoDecoderForIdle();RefreshVideoControls();}
        _videoTimer.Interval=TimeSpan.FromMilliseconds(250);
        if(!_videoProjectDirty)_videoTimer.Stop();
    }

    private void InitializeVideoTools()
    {
        InitializeCameraPreview();
        Panel.SetZIndex(_cueLayer,5);
        VideoOverlay.Children.Add(_cueLayer);
        VideoInkFont.DropDownOpened+=(_,_)=>{
            VideoInkFont.ItemsSource??=System.Windows.Media.Fonts.SystemFontFamilies.Select(font=>font.Source).Order().ToArray();
        };
        void Icon(Button button,string key,string label,bool toolbar=true){
            button.Content=AppIcons.Content(key,label);
            if(toolbar)button.SetResourceReference(StyleProperty,"ToolbarButton");
        }
        Icon(VideoStudioBack,"Back","Quay lại");
        Icon(VideoStudioButton,"StudioVideo","Vào Studio");
        Icon(VideoThumbnailButton,"Thumbnail","Ảnh Thư viện");
        Icon(VideoAddClipButton,"Add","Thêm clip");
        Icon(VideoSplitButton,"SplitVideo","Split");
        Icon(VideoDeleteClipButton,"Trash","Xóa đoạn");
        Icon(VideoUndoButton,"Undo","Hoàn tác");
        Icon(VideoRedoButton,"Redo","Làm lại");
        Icon(VideoExportClipButton,"Save","Xuất đoạn");
        Icon(VideoExportButton,"Export","Xuất MP4",false);
        Icon(VideoMusicButton,"MusicVideo","Nhạc nền");
        Icon(VideoOpenProjectButton,"FolderLocation","Mở dự án");
        Icon(VideoSaveProjectButton,"Save","Lưu dự án");
        Icon(VideoRelinkButton,"FolderLocation","Liên kết nguồn");
        Icon(VideoCancelExportButton,"Close","Hủy xuất");
        Icon(VideoMotionApply,"Settings","Áp dụng cho đoạn");
        Icon(VideoMotionAdd,"KeyframeVideo","Lưu keyframe");
        Icon(VideoMotionRemove,"Trash","Xóa keyframe");
        foreach(var button in VideoMarkTools.Children.OfType<Button>()){
            var key=(string)button.Tag;
            button.Content=AppIcons.Content(key,EditorToolLabel(key));
            button.SetResourceReference(StyleProperty,"ToolbarButton");
        }
    }

    private static string EditorToolLabel(string key)=>key switch{
        "Select"=>"Chọn","Shape"=>"Khung","Callout"=>"Callout","Arrow"=>"Mũi tên",
        "Text"=>"Chữ","Title"=>"Tiêu đề","Step"=>"Bước","Blur"=>"Làm mờ","Highlight"=>"Highlight","Spotlight"=>"Spotlight",
        "Magnifier"=>"Phóng đại","Freehand"=>"Vẽ tự do","Crop"=>"Crop","PixelRectangle"=>"Chọn vùng","PixelEllipse"=>"Ellipse","PixelLasso"=>"Lasso",_=>key
    };
}
