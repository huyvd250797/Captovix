using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace Captovix;

public sealed partial class EditorSurface
{
    private DispatcherTimer? _morphTimer;
    private (Annotation Before, Annotation Result, long Start)? _morphPreview;

    internal void StartMorphPreview(Annotation before)
    {
        StopMorphPreview();
        if (!SystemParameters.ClientAreaAnimation || !IsLoaded || Selected is not {} result || !IsVisible) return;
        _morphPreview = (before, result, Stopwatch.GetTimestamp());
        _morphTimer = new DispatcherTimer(DispatcherPriority.Render, Dispatcher) { Interval = TimeSpan.FromMilliseconds(16) };
        _morphTimer.Tick += MorphPreviewTick;
        _morphTimer.Start();
        InvalidateVisual();
    }

    private void MorphPreviewTick(object? sender, EventArgs args)
    {
        if (CurrentMorph() == null) StopMorphPreview();
        InvalidateVisual();
    }

    private (Annotation Before, double Blend)? CurrentMorph()
    {
        if (_morphPreview is not {} preview || Dragging || !IsVisible || !IsLoaded || !ReferenceEquals(Selected, preview.Result))
            return null;
        double progress = Stopwatch.GetElapsedTime(preview.Start).TotalMilliseconds / 150;
        return progress >= 1 ? null : (preview.Before, progress * progress * (3 - 2 * progress));
    }

    private void StopMorphPreview()
    {
        _morphPreview = null;
        if (_morphTimer == null) return;
        _morphTimer.Stop();
        _morphTimer.Tick -= MorphPreviewTick;
        _morphTimer = null;
    }
}
