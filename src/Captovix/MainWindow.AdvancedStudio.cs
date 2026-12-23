using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace Captovix;

public partial class MainWindow
{
    private sealed record StudioLayout(double Sources=220,double Inspector=320,double Timeline=300,
        bool ShowSources=true,bool ShowInspector=true,bool ShowTimeline=true);
    private StudioLayout _studioLayout=new();
    private bool _studioLayoutMounted,_studioSyncClips;
    private VideoRange[]? _studioShownClips;
    private VideoInput[]? _studioShownInputs;
    private VideoMarkTrack[]? _studioShownLayers;
    private int _studioTransitionNumber;
    private VideoMarkTrack? _studioAnimationTrack;
    private bool StudioFilmEnabled=>_videoStudio&&_studioLayoutMounted&&_studioLayout.ShowTimeline&&StudioFilmToggle.IsChecked==true;
    private string StudioLayoutPath=>Path.Combine(App.DataRoot,"video-studio-layout.json");

    private void MountStudioLayout()
    {
        if(_studioLayoutMounted)return;
        try{
            if(File.Exists(StudioLayoutPath))
                _studioLayout=JsonSerializer.Deserialize<StudioLayout>(File.ReadAllText(StudioLayoutPath))??new();
        }catch(Exception error){App.Log(error);_studioLayout=new();}
        _studioLayoutMounted=true;
        SizeChanged+=StudioWindow_SizeChanged;
        VideoTools.Children.Remove(VideoStudioCommands);
        VideoTools.Children.Remove(VideoStudioTimeline);
        StudioTimelineGrid.Children.Add(VideoStudioCommands);
        StudioTimelineGrid.Children.Add(VideoStudioTimeline);
        Grid.SetRow(VideoStudioCommands,0);
        Grid.SetRow(VideoStudioTimeline,1);
        foreach(var button in new[]{VideoOpenProjectButton,VideoSaveProjectButton,VideoRelinkButton}){
            VideoTimelineProjectRow.Children.Remove(button);StudioHeaderProjectActions.Children.Add(button);
        }
        VideoStudioCommands.Children.Remove(VideoExportButton);StudioHeaderProjectActions.Children.Add(VideoExportButton);
        StudioHeader.Visibility=Visibility.Visible;
        foreach(var element in new FrameworkElement[]{StudioDuplicateButton,StudioTrimInButton,StudioTrimOutButton,StudioTimelineTitle})
            element.Visibility=Visibility.Visible;
        VideoViewerExportButton.Visibility=Visibility.Collapsed;
        VideoThumbnailButton.Visibility=Visibility.Collapsed;
        VideoTools.Opacity=1;VideoTools.IsHitTestVisible=true;
        VideoStripScroll.MaxHeight=double.PositiveInfinity;
        VideoStrip.Advanced=true;
        StudioFilmToggle.Visibility=Visibility.Visible;
        SelectStudioInspector("video");
        ApplyStudioLayout();
    }

    private void UnmountStudioLayout()
    {
        if(!_studioLayoutMounted)return;
        SaveStudioLayout();
        _studioLayoutMounted=false;
        SizeChanged-=StudioWindow_SizeChanged;
        _studioShownClips=null;_studioShownInputs=null;_studioShownLayers=null;_studioAnimationTrack=null;_studioTransitionNumber=0;
        _studioSyncLayers=true;try{StudioLayerList.ItemsSource=null;}finally{_studioSyncLayers=false;}
        _studioSyncClips=true;
        try{StudioClipList.ItemsSource=null;}finally{_studioSyncClips=false;}
        StudioHeader.Visibility=StudioSourcesPane.Visibility=StudioTimelineDock.Visibility=Visibility.Collapsed;
        int index=1;
        foreach(var button in new[]{VideoOpenProjectButton,VideoSaveProjectButton,VideoRelinkButton}){
            StudioHeaderProjectActions.Children.Remove(button);VideoTimelineProjectRow.Children.Insert(index++,button);
        }
        StudioHeaderProjectActions.Children.Remove(VideoExportButton);VideoStudioCommands.Children.Add(VideoExportButton);
        StudioTimelineGrid.Children.Remove(VideoStudioCommands);
        StudioTimelineGrid.Children.Remove(VideoStudioTimeline);
        Grid.SetRow(VideoStudioCommands,0);Grid.SetRow(VideoStudioTimeline,0);
        VideoTools.Children.Insert(3,VideoStudioCommands);
        VideoTools.Children.Insert(4,VideoStudioTimeline);
        foreach(var element in new FrameworkElement[]{StudioDuplicateButton,StudioTrimInButton,StudioTrimOutButton,StudioTimelineTitle})
            element.Visibility=Visibility.Collapsed;
        VideoViewerExportButton.Visibility=VideoThumbnailButton.Visibility=VideoViewerTime.Visibility=Visibility.Visible;
        VideoStrip.Advanced=false;
        StudioFilmToggle.Visibility=Visibility.Collapsed;
        VideoStripScroll.MaxHeight=238;
    }

    private static double StudioDimension(double value,double min,double max,double fallback)
        =>double.IsFinite(value)?Math.Clamp(value,min,max):fallback;

    private void ApplyStudioLayout()
    {
        if(!_studioLayoutMounted)return;
        var s=_studioLayout;
        double left=StudioDimension(s.Sources,150,400,220),right=StudioDimension(s.Inspector,210,520,320);
        double available=ActualWidth>0?ActualWidth:Width;
        // Retain a usable preview even when preferences came from a larger display.
        if(s.ShowSources&&s.ShowInspector&&left+right>available-340){
            left=Math.Max(150,Math.Min(left,available-right-340));
            right=Math.Max(210,Math.Min(right,available-left-340));
        }
        double availableHeight=ActualHeight>0?ActualHeight:Height;
        double maxTimeline=Math.Clamp(availableHeight-390,120,650);
        double timeline=StudioDimension(s.Timeline,120,maxTimeline,Math.Min(300,maxTimeline));
        LibraryColumn.MinWidth=s.ShowSources?150:0;LibraryColumn.MaxWidth=s.ShowSources?400:0;
        LibraryColumn.Width=new GridLength(s.ShowSources?left:0);
        StudioSourcesPane.Visibility=LibrarySplitter.Visibility=s.ShowSources?Visibility.Visible:Visibility.Collapsed;
        Grid.SetColumn(EditorPane,s.ShowSources?2:0);
        Grid.SetColumnSpan(EditorPane,s.ShowSources?1:3);
        InspectorPane.Visibility=MainInspectorSplitter.Visibility=s.ShowInspector?Visibility.Visible:Visibility.Collapsed;
        InspectorColumn.MinWidth=s.ShowInspector?210:0;InspectorColumn.MaxWidth=520;
        InspectorColumn.Width=new GridLength(s.ShowInspector?right:0);
        FilmstripRow.MinHeight=s.ShowTimeline?120:0;FilmstripRow.MaxHeight=s.ShowTimeline?maxTimeline:0;
        FilmstripRow.Height=new GridLength(s.ShowTimeline?timeline:0);
        StudioTimelineDock.Visibility=FilmstripSplitter.Visibility=s.ShowTimeline?Visibility.Visible:Visibility.Collapsed;
        VideoViewerSeek.Visibility=VideoViewerTime.Visibility=s.ShowTimeline?Visibility.Collapsed:Visibility.Visible;
        if(!StudioFilmEnabled){ResetQuickFilmstrip();VideoStrip.SetQuickFrames(null);}
        else if(VideoStrip.QuickFrames==null)RefreshQuickFilmstrip();
    }

    private void StudioWindow_SizeChanged(object sender,SizeChangedEventArgs e){if(_studioLayoutMounted)ApplyStudioLayout();}

    private void SaveStudioLayout()
    {
        try{MediaStore.AtomicWrite(StudioLayoutPath,JsonSerializer.Serialize(_studioLayout));}
        catch(Exception error){App.Log(error);SetStatus("Chưa lưu được bố cục Studio: "+error.Message);}
    }

    private void SaveStudioResize(object sender)
    {
        if(!_studioLayoutMounted)return;
        _studioLayout=_studioLayout with{
            Sources=sender==LibrarySplitter?LibraryColumn.ActualWidth:_studioLayout.Sources,
            Inspector=sender==MainInspectorSplitter?InspectorColumn.ActualWidth:_studioLayout.Inspector,
            Timeline=sender==FilmstripSplitter?FilmstripRow.ActualHeight:_studioLayout.Timeline};
        SaveStudioLayout();
    }

    private void StudioLayout_Click(object sender,RoutedEventArgs e)
    {
        if(!_videoStudio||sender is not Button{Tag:string key})return;
        _studioLayout=key switch{
            "sources"=>_studioLayout with{ShowSources=!_studioLayout.ShowSources},
            "inspector"=>_studioLayout with{ShowInspector=!_studioLayout.ShowInspector},
            "timeline"=>_studioLayout with{ShowTimeline=!_studioLayout.ShowTimeline},
            _=>new()};
        ApplyStudioLayout();SaveStudioLayout();
    }

    private void StudioInspector_Click(object sender,RoutedEventArgs e)
    {
        if(sender is Button{Tag:string page})SelectStudioInspector(page);
    }

    private void SelectStudioInspector(string page)
    {
        if(!_videoStudio||StudioInspectorTabs==null)return;
        Visibility Show(string key)=>page==key?Visibility.Visible:Visibility.Collapsed;
        StudioVideoPanel.Visibility=StudioCanvasPanel.Visibility=Show("video");
        StudioMarksPanel.Visibility=StudioTrackPanel.Visibility=Show("marks");
        StudioEffectsPanel.Visibility=Show("effects");
        StudioAudioPanel.Visibility=Show("audio");
        foreach(var button in StudioInspectorTabs.Children.OfType<Button>())
            button.SetResourceReference(Control.BackgroundProperty,(string?)button.Tag==page?"Soft":"Surface");
    }

    private void SyncStudioClips(VideoProject project)
    {
        if(!_studioLayoutMounted)return;
        SyncStudioLayers(project);
        _studioSyncClips=true;
        try{
            var inputs=project.AdditionalSources;
            if(!ReferenceEquals(_studioShownClips,project.Clips)||!ReferenceEquals(_studioShownInputs,inputs)){
                _studioShownClips=project.Clips;_studioShownInputs=inputs;
                StudioClipList.ItemsSource=project.Clips.Select(c=>$"Đoạn {c.Number}  ·  {VideoTimecode.Format(c.Duration,false)}\n{Path.GetFileName(project.Input(c.SourceIndex).Path)}").ToArray();
                StudioSourceCount.Text=$"{project.Clips.Length} clip · {project.Inputs.Count()} nguồn";
                if(StudioFilmEnabled){VideoStrip.SetQuickFrames(new());RefreshQuickFilmstrip();}
            }
            if(StudioClipList.SelectedIndex!=project.SelectedClip)StudioClipList.SelectedIndex=project.SelectedClip;
        }finally{_studioSyncClips=false;}
        if(_studioTransitionNumber!=project.Clips[project.SelectedClip].Number){
            _studioTransitionNumber=project.Clips[project.SelectedClip].Number;
            StudioTransition.SelectedIndex=Array.IndexOf(new[]{"cut","fade","slideleft","wipeleft"},project.Clips[project.SelectedClip].Transition);
            StudioTransitionSeconds.Text=Number(project.Clips[project.SelectedClip].TransitionSeconds);
        }
        if(_playing)VideoStrip.RevealPlayhead();
    }

    private void StudioFilmToggle_Click(object sender,RoutedEventArgs e)
    {
        if(StudioFilmEnabled)RefreshQuickFilmstrip();
        else{ResetQuickFilmstrip();VideoStrip.SetQuickFrames(null);}
    }

    private void StudioClip_Changed(object sender,SelectionChangedEventArgs e)
    {
        if(_studioSyncClips||!_videoStudio||!VideoCanEdit||StudioClipList.SelectedIndex<0)return;
        PauseVideoForEditing();
        SelectStudioInspector("video");
        SelectVideoClip(StudioClipList.SelectedIndex);
    }
}
