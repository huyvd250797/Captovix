using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;

namespace Captovix;

public partial class MainWindow
{
    private readonly record struct FilmstripKey(string Path, VideoSourceIdentity? Identity, long Modified, TimeSpan At);
    private readonly Dictionary<FilmstripKey, BitmapSource> _quickFilmCache = [];
    private CancellationTokenSource? _quickFilmWork, _quickHoverWork;
    private Popup? _quickFramePopup;
    private const int FilmCacheLimit = 160;

    private void ResetQuickFilmstrip()
    {
        _quickFilmWork?.Cancel();
        _quickFilmWork = null;
        CloseQuickHover();
        _quickFilmCache.Clear();
    }

    private void CloseQuickHover()
    {
        _quickHoverWork?.Cancel();
        _quickHoverWork = null;
        if (_quickFramePopup != null) _quickFramePopup.IsOpen = false;
    }

    private void QuickFilmScroll()
    {
        if (!_quickVideo&&!StudioFilmEnabled) return;
        CloseQuickHover();
        RefreshQuickFilmstrip();
    }

    private async void RefreshQuickFilmstrip()
    {
        if ((!_quickVideo&&!StudioFilmEnabled) || _timeline is not {} timeline) return;
        _quickFilmWork?.Cancel();
        using var work = new CancellationTokenSource();
        _quickFilmWork = work;
        var project = timeline.Project;
        var markers = (_videoItem?.RecordingCues ?? []).OfType<RecordingCue>()
            .Where(cue => cue.Kind == "marker" && cue.Milliseconds >= 0 && cue.Milliseconds < project.SourceDuration.TotalMilliseconds)
            .Select(cue => new VideoCue(0, TimeSpan.FromMilliseconds(cue.Milliseconds), "marker"));
        VideoStrip.SetQuickMarkers(VideoCuePlan.Create(project.Clips,
            project.Cues.Where(cue => cue.Kind == "marker").Concat(markers).Distinct()).Select(cue => cue.Start).ToArray());
        var frames = new Dictionary<(int Clip, int Tile), BitmapSource>();
        if (VideoStrip.QuickFrames == null) VideoStrip.SetQuickFrames(frames);
        try
        {
            await Task.Delay(95, work.Token);
            var verified = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var sample in VideoStrip.VisibleFilmSamples(project).Take(_videoStudio?12:36))
            {
                work.Token.ThrowIfCancellationRequested();
                var clip = project.Clips[sample.Index];
                if (!QuickSourceFrameAllowed(project, clip)) continue;
                var input = project.Input(clip.SourceIndex);
                if (!verified.TryGetValue(input.Path, out bool valid))
                    verified[input.Path] = valid = SourceMatches(input.Path, input.Identity);
                if (!valid) continue;
                var key = new FilmstripKey(input.Path, input.Identity, File.GetLastWriteTimeUtc(input.Path).Ticks, sample.At);
                if (!_quickFilmCache.TryGetValue(key, out var frame))
                {
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(work.Token);
                    limit.CancelAfter(TimeSpan.FromSeconds(6));
                    try { frame = await ReadQuickBitmapAsync(input.Path, sample.At, 160, 90, limit.Token); }
                    catch (OperationCanceledException) when (!work.IsCancellationRequested) { continue; }
                    catch (IOException error) { App.Log(error); continue; }
                    work.Token.ThrowIfCancellationRequested();
                    if (_quickFilmCache.Count >= FilmCacheLimit) _quickFilmCache.Remove(_quickFilmCache.Keys.First());
                    _quickFilmCache[key] = frame;
                }
                frames[(clip.Number, sample.Tile)] = frame;
                VideoStrip.SetQuickFrames(new(frames));
            }
            work.Token.ThrowIfCancellationRequested();
            VideoStrip.SetQuickFrames(frames);
        }
        catch (OperationCanceledException) when (work.IsCancellationRequested) { }
        catch (Exception error) { App.Log(error); }
        finally { if (ReferenceEquals(_quickFilmWork, work)) _quickFilmWork = null; }
    }

    private async void QuickHoverFrame(TimeSpan position, Point anchor)
    {
        CloseQuickHover();
        if (!_quickVideo || !VideoCanEdit || _playing || _timeline is not {} timeline) return;
        var project = timeline.Project;
        var (index, at) = timeline.Map(position);
        var clip = project.Clips[index];
        if (!QuickSourceFrameAllowed(project, clip) || at >= clip.End) return;
        using var work = new CancellationTokenSource(TimeSpan.FromSeconds(7));
        _quickHoverWork = work;
        try
        {
            await Task.Delay(240, work.Token);
            var input = project.Input(clip.SourceIndex);
            if (!SourceMatches(input.Path, input.Identity)) return;
            var frame = await ReadQuickBitmapAsync(input.Path, at, 256, 144, work.Token);
            work.Token.ThrowIfCancellationRequested();
            if (!_quickVideo || !VideoCanEdit || _playing || !ReferenceEquals(project, timeline.Project)) return;
            var panel = new StackPanel();
            panel.Children.Add(new Image { Source = frame, MaxWidth = 240, MaxHeight = 135 });
            var time = new TextBlock { Text = VideoTimecode.Format(position), Margin = new Thickness(0, 5, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center, FontFamily = new System.Windows.Media.FontFamily("Consolas") };
            time.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            panel.Children.Add(time);
            var card = new Border { Child = panel, Padding = new Thickness(6), CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1) };
            card.SetResourceReference(Border.BackgroundProperty, "Surface");
            card.SetResourceReference(Border.BorderBrushProperty, "Line");
            _quickFramePopup ??= new Popup { PlacementTarget = VideoStripScroll, Placement = PlacementMode.Top,
                IsHitTestVisible = false, AllowsTransparency = true };
            _quickFramePopup.Child = card;
            var location = VideoStrip.TranslatePoint(anchor, VideoStripScroll);
            _quickFramePopup.PlacementRectangle = new Rect(Math.Max(0, location.X - 100), 0, 1, 1);
            _quickFramePopup.IsOpen = true;
        }
        catch (OperationCanceledException) when (work.IsCancellationRequested) { }
        catch (Exception error) { App.Log(error); }
        finally { if (ReferenceEquals(_quickHoverWork, work)) _quickHoverWork = null; }
    }

    private static async Task<BitmapSource> ReadQuickBitmapAsync(string path, TimeSpan at, int width, int height, CancellationToken token)
    {
        var bytes = await ReadVideoFrameAsync(path, at, width, height, token);
        BitmapSource? frame=null;
        await StaImageWorker.Run(()=>{token.ThrowIfCancellationRequested();frame=DecodePoster(bytes);});
        token.ThrowIfCancellationRequested();
        return frame!;
    }
}
