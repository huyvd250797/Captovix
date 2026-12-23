using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Captovix;

public partial class MainWindow
{
    private (int Clip, TimeSpan End)? _quickTrimPlayback;
    private CancellationTokenSource? _quickFrameStep, _quickSnapshotWork;
    private (string Path, VideoSourceIdentity? Identity, TimeSpan From, TimeSpan To, TimeSpan[] Frames)? _quickFrameIndex;

    private bool ReadQuickTrim(out TimeSpan from, out TimeSpan to)
    {
        from = to = TimeSpan.Zero;
        return _timeline is {} timeline && _quickIn != null && _quickOut != null
            && QuickTime(_quickIn.Text, out from) && QuickTime(_quickOut.Text, out to)
            && from >= timeline.Selected.Start && to <= timeline.Selected.End && from < to;
    }

    private void PlayQuickTrim()
    {
        if (_timeline is not {} timeline || !ReadQuickTrim(out var from, out var to))
        {
            SetStatus("Chọn điểm đầu và điểm cuối hợp lệ để phát thử.");
            return;
        }
        var clip = timeline.Selected;
        var index = timeline.Project.SelectedClip;
        PauseVideoForEditing();
        SeekVideoProject(timeline.Offset(index) + clip.Timing.Playback(from - clip.Start));
        _quickTrimPlayback = (index, to);
        _videoTimer.Interval = TimeSpan.FromMilliseconds(16);
        ToggleVideoPlayback_Click(this, new());
    }

    private void ClearQuickTrimPreview()
    {
        if (_quickTrimPlayback == null) return;
        _quickTrimPlayback = null;
        _videoTimer.Interval = TimeSpan.FromMilliseconds(45);
    }

    private bool FinishQuickTrimPreview(VideoTimeline timeline, TimeSpan sourcePosition)
    {
        if (_quickTrimPlayback is not {} preview || timeline.Project.SelectedClip != preview.Clip || sourcePosition < preview.End)
            return false;
        ClearQuickTrimPreview();
        var clip = timeline.Selected;
        // Stay inside the selected clip even when the selection ends exactly at a cut.
        var local = clip.Timing.Playback(preview.End - clip.Start);
        var end = timeline.Offset(preview.Clip) + TimeSpan.FromTicks(Math.Max(0, local.Ticks - 1));
        SeekVideoProject(end);
        return true;
    }

    private async Task StepQuickFrameAsync(int direction)
    {
        if (_timeline is not {} timeline || !VideoCanEdit) return;
        PauseVideoForEditing();
        var project = timeline.Project;
        var (index, at) = timeline.Map(project.Position);
        var clip = project.Clips[index];
        var input = project.Input(clip.SourceIndex);
        if (at >= clip.End) at = LastVideoFrame(clip);
        _quickFrameStep?.Cancel();
        using var work = new CancellationTokenSource(TimeSpan.FromSeconds(18));
        _quickFrameStep = work;
        try
        {
            if (!SourceMatches(input.Path, input.Identity)) throw new IOException("Nguồn video đã thay đổi.");
            var cached = _quickFrameIndex;
            if (cached is not {} found || found.Path != input.Path || found.Identity != input.Identity ||
                (at - found.From < TimeSpan.FromSeconds(1) && found.From > TimeSpan.Zero) ||
                (found.To - at < TimeSpan.FromSeconds(1) && found.To < input.Duration))
            {
                var from = at > TimeSpan.FromSeconds(8) ? at - TimeSpan.FromSeconds(8) : TimeSpan.Zero;
                var to = at + TimeSpan.FromSeconds(8);
                if (to > input.Duration) to = input.Duration;
                var frames = await VideoFrameNavigation.ReadAsync(input.Path, from, to, work.Token);
                work.Token.ThrowIfCancellationRequested();
                cached = _quickFrameIndex = (input.Path, input.Identity, from, to, frames);
            }
            if (!_quickVideo || !VideoCanEdit || !ReferenceEquals(_timeline, timeline) ||
                !ReferenceEquals(timeline.Project, project)) return;
            if (VideoFrameNavigation.Neighbor(cached.Value.Frames, at, clip.Start, clip.End, direction) is {} next)
                SeekVideoProject(timeline.Offset(index) + clip.Timing.Playback(next - clip.Start));
            else if (index + direction >= 0 && index + direction < project.Clips.Length)
            {
                int neighbor = index + direction;
                var adjacent = project.Clips[neighbor];
                if (direction > 0) SeekVideoProject(timeline.Offset(neighbor));
                else SeekVideoProject(timeline.Offset(neighbor) + adjacent.MovingDuration - TimeSpan.FromTicks(1));
            }
            else SetStatus("Đã đến biên timeline.");
        }
        catch (OperationCanceledException) when (work.IsCancellationRequested) { }
        catch (Exception error) { App.Log(error); SetStatus("Chưa đọc được mốc khung hình: " + error.Message); }
        finally { if (ReferenceEquals(_quickFrameStep, work)) _quickFrameStep = null; }
    }

    private async Task TakeQuickSnapshotAsync(string action)
    {
        if (_timeline is not {} timeline || _quickSnapshotWork != null) return;
        PauseVideoForEditing();
        var project = timeline.Project;
        var (index, at) = timeline.Map(project.Position);
        var clip = project.Clips[index];
        if (at >= clip.End) at = LastVideoFrame(clip);
        var input = project.Input(clip.SourceIndex);
        using var cancel = new CancellationTokenSource();
        _quickSnapshotWork = cancel;
        string? work = null;
        try
        {
            if (!SourceMatches(input.Path, input.Identity)) throw new IOException("Nguồn video đã thay đổi.");
            var path = input.Path;
            if (!QuickSourceFrameAllowed(project, clip))
            {
                work = Path.Combine(Path.GetTempPath(), "Captovix-snapshot-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(work);
                path = Path.Combine(work, "render.mp4");
                var offset = VideoStudioRules.HasTransitions(project)?TimeSpan.Zero:timeline.Offset(index);
                at = project.Position - offset;
                var snapshotDuration=VideoStudioRules.HasTransitions(project)?project.Duration:clip.Duration;
                var last = snapshotDuration - TimeSpan.FromMilliseconds(Math.Min(80, snapshotDuration.TotalMilliseconds / 2));
                if (at > last) at = last;
                SetStatus("Đang dựng khung hình cùng hiệu ứng của đoạn đã chọn…");
                await VideoTrimExport.ExportAsync(project, path, VideoStudioRules.HasTransitions(project)?project.Clips:[clip], offset, new Progress<double>(), cancel.Token);
            }
            using var decode = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
            decode.CancelAfter(TimeSpan.FromSeconds(25));
            var bytes = await ReadVideoFrameAsync(path, at, 8192, 8192, decode.Token);
            if ((!_quickVideo&&!_videoStudio) || !VideoCanEdit || !RequireLicense() || !ReferenceEquals(_timeline, timeline) ||
                !ReferenceEquals(project, timeline.Project)) return;
            using var stream = new MemoryStream(bytes);
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            if (action == "copy")
            {
                ImageTransfer.Copy(frame);
                SetStatus("Đã sao chép khung hình.");
            }
            else if (action == "library")
            {
                var libraryPath = _store.NewPath(false);
                var item = new MediaItem { FilePath = libraryPath, Title = "Khung hình · " + Path.GetFileNameWithoutExtension(input.Path),
                    Width = frame.PixelWidth, Height = frame.PixelHeight, Source = "Quick Video Editor · " + VideoTimecode.Format(project.Position) };
                ImageTransfer.Save(frame, libraryPath);
                try { _store.Add(item); }
                catch { if (!_store.Items.Contains(item)) File.Delete(libraryPath); throw; }
                SetStatus("Đã thêm khung hình vào thư viện.");
            }
            else
            {
                var save = new Microsoft.Win32.SaveFileDialog { Filter = "PNG|*.png", FileName = "Captovix-frame.png" };
                if (save.ShowDialog(this) != true) return;
                if (_store.Items.Any(item => SamePath(item.FilePath, save.FileName)) ||
                    project.Inputs.Any(item => SamePath(item.Path, save.FileName)))
                    throw new IOException("Chọn tên mới để giữ tệp gốc.");
                ImageTransfer.Save(frame, save.FileName);
                SetStatus("Đã lưu khung hình PNG.");
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        catch (Exception error) { App.Log(error); SetStatus(error.Message); }
        finally
        {
            if (ReferenceEquals(_quickSnapshotWork, cancel)) _quickSnapshotWork = null;
            if (work != null)
                try { Directory.Delete(work, true); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { App.Log(error); }
        }
    }

    private static bool QuickSourceFrameAllowed(VideoProject project, VideoRange clip) =>
        project.Tracks.All(t=>!t.Visible) && !VideoStudioRules.HasTransitions(project) && project.Cameras.Count == 0 &&
        (!project.ShowCues || project.Cues.All(cue => cue.Kind == "marker")) &&
        project.Canvas == VideoCanvasLayout.Default && (clip.Layout == null || clip.Layout == VideoClipLayout.Default) &&
        (clip.Motion == null || clip.Motion == VideoMotion.Default);
}
