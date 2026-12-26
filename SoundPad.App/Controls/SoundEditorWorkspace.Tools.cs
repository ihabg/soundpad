using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using SoundPad.App.Audio;

namespace SoundPad.App.Controls;

// Mute and solo, fade handles, selecting several clips, and loop preview.
public partial class SoundEditorWorkspace
{
    // -- Mute and solo --------------------------------------------------------

    private StackPanel BuildTrackSwitches(int index)
    {
        Button Make(string text, string tip, bool on, string brush, Action<MixTrack> toggle)
        {
            var button = new Button
            {
                Content = text, ToolTip = tip, Width = 26, Height = 24, MinWidth = 0, MinHeight = 0,
                Padding = new Thickness(0), Margin = new Thickness(0, 6, 4, 0), FontSize = 11, FontWeight = FontWeights.Bold,
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center
            };
            if (on)
            {
                button.Background = (Brush)FindResource(brush);
                button.Foreground = (Brush)FindResource("ComicInkBrush");
            }
            System.Windows.Automation.AutomationProperties.SetName(button, tip);
            button.Click += (_, _) => ToggleTrack(index, toggle);
            return button;
        }

        var track = _tracks[index];
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Make("M", "Mute this track", track.Muted, "ComicYellowBrush", t => t.Muted = !t.Muted));
        row.Children.Add(Make("S", "Solo: play only this track", track.Solo, "ComicCyanBrush", t => t.Solo = !t.Solo));
        return row;
    }

    private void ToggleTrack(int index, Action<MixTrack> toggle)
    {
        if (index >= _tracks.Count) return;
        PushUndo();
        toggle(_tracks[index]);
        RebuildTimeline();
        RestartRunningPreview();
    }

    private bool HasAudibleTrack()
    {
        if (_tracks.Any(t => t.Clips.Count > 0 && MixTrack.IsAudible(t, _tracks))) return true;
        StatusText.Text = "All clips are on muted tracks. Turn off Mute or Solo first.";
        return false;
    }

    private string SilentTracksNote()
    {
        int silent = _tracks.Count(t => t.Clips.Count > 0 && !MixTrack.IsAudible(t, _tracks));
        return silent == 0 ? "" : silent == 1 ? " 1 silent track was left out." : $" {silent} silent tracks were left out.";
    }

    private void RestartRunningPreview()
    {
        if (StopButton.IsEnabled) StartPreview();
    }

    // -- Fades ----------------------------------------------------------------

    private double _dragOriginalFade;

    private Border BuildFadeHandle(int trackIndex, MixClip clip, double blockWidth, bool fadeIn)
    {
        double seconds = Math.Min(fadeIn ? clip.FadeInSeconds : clip.FadeOutSeconds, GetClipEffectiveDuration(clip) / 2);
        double inset   = Math.Clamp(seconds * _pixelsPerSecond - 7, EdgeHandleWidth, Math.Max(EdgeHandleWidth, blockWidth / 2 - 16));
        return new Border
        {
            Width = 14, Height = 14, CornerRadius = new CornerRadius(7),
            Background          = (Brush)FindResource("ComicYellowBrush"),
            BorderBrush         = (Brush)FindResource("ComicInkBrush"),
            BorderThickness     = new Thickness(2),
            HorizontalAlignment = fadeIn ? HorizontalAlignment.Left : HorizontalAlignment.Right,
            VerticalAlignment   = VerticalAlignment.Top,
            Margin              = fadeIn ? new Thickness(inset, 1, 0, 0) : new Thickness(0, 1, inset, 0),
            Cursor              = Cursors.Hand,
            ToolTip             = fadeIn ? "Drag right to fade in" : "Drag left to fade out",
            Tag                 = new ClipHitInfo(trackIndex, clip.Id, fadeIn ? DragZone.FadeIn : DragZone.FadeOut)
        };
    }

    private void DragFadeTo(MixClip clip, bool fadeIn, double seconds)
    {
        seconds = Math.Clamp(seconds, 0, GetClipEffectiveDuration(clip) / 2);
        if (seconds < 0.02) seconds = 0;
        if (fadeIn) clip.FadeInSeconds = seconds; else clip.FadeOutSeconds = seconds;

        if (_clipBlocks.Remove(clip.Id, out var block)) TimelineCanvas.Children.Remove(block);
        DrawClipBlock(_dragTrackIndex, clip);
        RefreshSelectedClipPanel();
        StatusText.Text = $"{(fadeIn ? "Fade in" : "Fade out")}: {seconds:0.00}s";
    }

    // -- Selection ------------------------------------------------------------

    // Clips selected besides _selectedClipId. They only count while that clip is still the selected one.
    private readonly HashSet<Guid> _alsoSelected = new();
    private Guid _alsoSelectedWith;

    private Dictionary<Guid, double>? _groupStarts;
    private double _groupMinDelta, _groupMaxDelta;

    private Point?     _marqueeStart;
    private Rectangle? _marquee;
    private List<Guid> _marqueeKept = new();

    private List<Guid> SelectedIds()
    {
        if (_selectedClipId == Guid.Empty) return [];
        if (_alsoSelected.Count == 0 || _alsoSelectedWith != _selectedClipId)
            return FindClipInAllTracks(_selectedClipId).Clip is null ? [] : [_selectedClipId];
        return _tracks.SelectMany(t => t.Clips).Select(c => c.Id)
            .Where(id => id == _selectedClipId || _alsoSelected.Contains(id)).ToList();
    }

    private int SelectedCount => SelectedIds().Count;

    private bool IsSelected(Guid id) => id != Guid.Empty
        && (id == _selectedClipId || (_alsoSelectedWith == _selectedClipId && _alsoSelected.Contains(id)));

    private List<(int Track, MixClip Clip)> SelectedClips()
        => SelectedIds().Select(id => FindClipInAllTracks(id)).Where(f => f.Clip is not null).Select(f => (f.TrackIndex, f.Clip!)).ToList();

    private void SetSelection(IEnumerable<Guid> ids, Guid main)
    {
        var others = ids.Where(id => id != main).ToList();
        _alsoSelected.Clear();
        _alsoSelected.UnionWith(others);
        _selectedClipId = _alsoSelectedWith = main;
    }

    private void ToggleSelected(Guid id)
    {
        var ids = SelectedIds();
        if (!ids.Remove(id)) ids.Add(id);
        SetSelection(ids, ids.Contains(id) ? id : ids.LastOrDefault());
    }

    private void SelectAllClips()
    {
        var ids = _tracks.SelectMany(t => t.Clips).Select(c => c.Id).ToList();
        SetSelection(ids, ids.FirstOrDefault());
        RebuildTimeline();
    }

    private void BeginMarquee(Point position, bool keepSelection)
    {
        _marqueeKept  = keepSelection ? SelectedIds() : [];
        _marqueeStart = position;
        SetSelection(_marqueeKept, _marqueeKept.FirstOrDefault());
        RebuildTimeline();
        _marquee = new Rectangle
        {
            Stroke = (Brush)FindResource("ComicCyanBrush"), StrokeThickness = 1.5, StrokeDashArray = [4, 3],
            Fill = new SolidColorBrush(Color.FromArgb(40, 105, 228, 222)), IsHitTestVisible = false
        };
        Panel.SetZIndex(_marquee, 800);
        TimelineCanvas.Children.Add(_marquee);
    }

    private void MarqueeTo(Point position)
    {
        if (_marqueeStart is not { } start || _marquee is null) return;
        var area = new Rect(start, position);
        Canvas.SetLeft(_marquee, area.X);
        Canvas.SetTop(_marquee, area.Y);
        _marquee.Width  = area.Width;
        _marquee.Height = area.Height;
    }

    private void FinishMarquee()
    {
        if (_marqueeStart is not { } start || _marquee is not { } marquee) return;
        _marqueeStart = null;
        _marquee      = null;
        TimelineCanvas.Children.Remove(marquee);
        if (!(marquee.Width > 3 || marquee.Height > 3)) return;

        var area = new Rect(Canvas.GetLeft(marquee), Canvas.GetTop(marquee), marquee.Width, marquee.Height);
        var ids  = new List<Guid>(_marqueeKept);
        for (int i = 0; i < _tracks.Count; i++)
            foreach (var clip in _tracks[i].Clips)
                if (area.IntersectsWith(new Rect(clip.StartOffsetSeconds * _pixelsPerSecond, TrackGap + i * (TrackHeight + TrackGap),
                        GetClipEffectiveDuration(clip) * _pixelsPerSecond, TrackHeight)) && !ids.Contains(clip.Id))
                    ids.Add(clip.Id);
        SetSelection(ids, ids.FirstOrDefault());
        RebuildTimeline();
        if (ids.Count > 1) StatusText.Text = $"{ids.Count} clips selected.";
    }

    // Remembers where the selected clips are and how far they can move before touching another clip.
    private void CaptureGroup()
    {
        var selected   = SelectedClips();
        _groupStarts   = selected.ToDictionary(s => s.Clip.Id, s => s.Clip.StartOffsetSeconds);
        _groupMinDelta = -selected.Min(s => s.Clip.StartOffsetSeconds);
        _groupMaxDelta = double.MaxValue;
        foreach (var (track, clip) in selected)
        {
            double start = clip.StartOffsetSeconds, end = start + GetClipEffectiveDuration(clip);
            foreach (var other in _tracks[track].Clips.Where(c => !_groupStarts.ContainsKey(c.Id)))
            {
                double otherStart = other.StartOffsetSeconds, otherEnd = otherStart + GetClipEffectiveDuration(other);
                if (otherEnd <= start + 0.001)    _groupMinDelta = Math.Max(_groupMinDelta, Math.Min(0, otherEnd - start));
                else if (otherStart >= end - 0.001) _groupMaxDelta = Math.Min(_groupMaxDelta, Math.Max(0, otherStart - end));
            }
        }
    }

    private void MoveGroupBy(double delta)
    {
        if (_groupStarts is null) return;
        delta = Math.Clamp(delta, _groupMinDelta, _groupMaxDelta);
        foreach (var clip in _tracks.SelectMany(t => t.Clips))
            if (_groupStarts.TryGetValue(clip.Id, out double start))
                clip.StartOffsetSeconds = Math.Max(0, start + delta);
    }

    private static MixClip CloneClip(MixClip clip) => new()
    {
        SoundItemId           = clip.SoundItemId,
        StartOffsetSeconds    = clip.StartOffsetSeconds,
        LocalTrimStartSeconds = clip.LocalTrimStartSeconds,
        LocalTrimEndSeconds   = clip.LocalTrimEndSeconds,
        Volume                = clip.Volume,
        FadeInSeconds         = clip.FadeInSeconds,
        FadeOutSeconds        = clip.FadeOutSeconds,
        Effects               = clip.Effects is null ? null : new(clip.Effects),
    };

    // Adds clips at or after a time, keeping their spacing, where all of them fit. Returns the start used.
    private double PlaceClips(List<(int Track, MixClip Clip)> clips, double desiredStart)
    {
        double origin = clips.Min(c => c.Clip.StartOffsetSeconds);
        double start  = Math.Max(0, desiredStart);
        for (bool moved = true; moved;)
        {
            moved = false;
            foreach (var (track, clip) in clips)
            {
                double wanted = start + clip.StartOffsetSeconds - origin;
                double free   = FindFreeStart(track, wanted, GetClipEffectiveDuration(clip));
                if (free <= wanted + 0.0001) continue;
                start += free - wanted;
                moved  = true;
            }
        }
        foreach (var (track, clip) in clips)
        {
            clip.StartOffsetSeconds = FindFreeStart(track, start + clip.StartOffsetSeconds - origin, GetClipEffectiveDuration(clip));
            _tracks[track].Clips.Add(clip);
        }
        SetSelection(clips.Select(c => c.Clip.Id), clips[0].Clip.Id);
        RebuildTimeline();
        return start;
    }

    // -- Loop and following the playhead --------------------------------------

    private bool _loopEnabled;
    private (double From, double To)? _loopMark; // Marked on the ruler; without it the selection loops.
    private double? _loopMarkStart;
    private bool _playheadWasVisible = true;

    private void Loop_Click(object sender, RoutedEventArgs e) => ToggleLoop();

    private void ToggleLoop()
    {
        SetLoop(!_loopEnabled);
        RestartRunningPreview();
        if (!StopButton.IsEnabled)
            StatusText.Text = !_loopEnabled ? "Loop is off."
                : _loopMark is not null ? "Loop is on for the marked part."
                : "Loop is on for the selected clips, or the whole mix. Shift+drag on the ruler to mark a part.";
    }

    private void SetLoop(bool on)
    {
        _loopEnabled = on;
        LoopButton.Appearance = on ? Wpf.Ui.Controls.ControlAppearance.Primary : Wpf.Ui.Controls.ControlAppearance.Secondary;
        DrawLoopRange();
    }

    private void ClearLoop()
    {
        _loopMark = null;
        SetLoop(false);
    }

    private (double From, double To) GetLoopRange(double mixLength)
    {
        double from = 0, to = mixLength;
        if (_loopMark is { } mark) (from, to) = mark;
        else if (SelectedClips() is { Count: > 0 } selected)
        {
            from = selected.Min(s => s.Clip.StartOffsetSeconds);
            to   = selected.Max(s => s.Clip.StartOffsetSeconds + GetClipEffectiveDuration(s.Clip));
        }
        to = Math.Min(to, mixLength);
        return to - from >= 0.1 ? (from, to) : (0, mixLength);
    }

    private void BeginLoopMark(double x) => _loopMarkStart = SnapPosition(Math.Max(0, x / _pixelsPerSecond));

    private void MarkLoopTo(double x)
    {
        if (_loopMarkStart is not { } start) return;
        double end = SnapPosition(Math.Max(0, x / _pixelsPerSecond));
        _loopMark = Math.Abs(end - start) < 0.1 ? null : (Math.Min(start, end), Math.Max(start, end));
        DrawLoopRange();
    }

    private void FinishLoopMark()
    {
        if (_loopMarkStart is not { } start) return;
        _loopMarkStart = null;
        // Shift+click without dragging removes the mark.
        bool marked = _loopMark is { } mark && (mark.From == start || mark.To == start);
        if (!marked) _loopMark = null;
        SetLoop(marked || _loopEnabled);
        RestartRunningPreview();
        if (!StopButton.IsEnabled)
            StatusText.Text = marked ? $"Loop marked from {PanelFormatTime(_loopMark!.Value.From)} to {PanelFormatTime(_loopMark.Value.To)}. Press Space to play it."
                : "Loop mark removed.";
    }

    private void DrawLoopRange()
    {
        foreach (var canvas in new[] { RulerCanvas, TimelineCanvas })
        {
            foreach (var old in canvas.Children.OfType<Rectangle>().Where(r => r.Tag is "loop").ToList()) canvas.Children.Remove(old);
            if (_loopMark is not { } mark) continue;
            var area = new Rectangle
            {
                Width  = (mark.To - mark.From) * _pixelsPerSecond,
                Height = canvas.Height, Tag = "loop", IsHitTestVisible = false,
                Fill   = new SolidColorBrush(Color.FromArgb((byte)((canvas == RulerCanvas ? 110 : 28) / (_loopEnabled ? 1 : 2)), 105, 228, 222))
            };
            Canvas.SetLeft(area, mark.From * _pixelsPerSecond);
            Panel.SetZIndex(area, 300);
            canvas.Children.Add(area);
        }
    }

    // Turns the page when the playhead leaves the view. Scrolling away by hand is respected.
    private void FollowPlayhead()
    {
        double width = TimelineScrollViewer.ViewportWidth;
        if (width <= 0 || _isDragging || _marqueeStart is not null) return;
        double x = _playheadSeconds * _pixelsPerSecond, offset = TimelineScrollViewer.HorizontalOffset;
        bool visible = x >= offset && x <= offset + width;
        if (!visible && _playheadWasVisible)
        {
            TimelineScrollViewer.ScrollToHorizontalOffset(Math.Max(0, x - width * 0.1));
            return;
        }
        _playheadWasVisible = visible;
    }
}
