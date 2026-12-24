using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using SoundPad.App.Audio;
using Wpf.Ui.Controls;

namespace SoundPad.App;

public partial class MainWindow
{
    private ActivePlayback? _nowPlaying;
    private ActivePlayback? _seeking; // the sound whose position is being chosen with the mouse
    private bool _seekWasPaused;
    private int  _nowPlayingTick;

    // Called whenever sounds start, stop, pause or finish.
    private void OnPlaybackChanged()
    {
        if (_nowPlaying is null || !IsStillActive(_nowPlaying))
        {
            _nowPlaying = _activePlaybacks.Values.SelectMany(p => p).LastOrDefault();
        }
        if (_seeking is not null && !IsStillActive(_seeking)) _seeking = null;
        UpdatePushToTalk();
        RefreshNowPlaying();
    }

    private bool IsStillActive(ActivePlayback playback)
        => _activePlaybacks.TryGetValue(playback.SoundId, out var list) && list.Contains(playback);

    private static CachedSoundSampleProvider? SourceOf(ActivePlayback? playback)
        => (playback?.MonitorHandle ?? playback?.VirtualHandle)?.SourceProvider;

    // The playback monitor ticks ten times a second; redraw less often, and never while hidden.
    private void TickNowPlaying()
    {
        if (++_nowPlayingTick % 2 == 0) RefreshNowPlaying();
    }

    private void RefreshNowPlaying()
    {
        if (!IsVisible || WindowState == WindowState.Minimized) return;
        // Keep showing the sound being moved, even if another one starts meanwhile.
        var shown = _seeking ?? _nowPlaying;
        if (SourceOf(shown) is not { } source)
        {
            NowPlayingPanel.Visibility = Visibility.Collapsed;
            return;
        }
        int others = _activePlaybacks.Values.Sum(p => p.Count) - 1;
        NowPlayingName.Text = others > 0 ? $"{shown!.Name}  (+{others} more)" : shown!.Name;
        bool paused = _seeking is not null ? _seekWasPaused : source.Paused;
        var symbol = paused ? SymbolRegular.Play20 : SymbolRegular.Pause20;
        if (NowPlayingPauseIcon.Symbol != symbol)
        {
            NowPlayingPauseIcon.Symbol = symbol;
            NowPlayingPauseButton.ToolTip = paused ? "Resume" : "Pause";
        }
        NowPlayingSlider.Maximum = Math.Max(1, source.Length);
        if (_seeking is null) NowPlayingSlider.Value = source.Position;
        ShowNowPlayingTime();
        NowPlayingPanel.Visibility = Visibility.Visible;
    }

    private void ShowNowPlayingTime()
        => NowPlayingTime.Text = $"{FormatPosition((int)NowPlayingSlider.Value)} / {FormatPosition((int)NowPlayingSlider.Maximum)}";

    private static string FormatPosition(int samples)
    {
        var time = TimeSpan.FromSeconds(samples / (double)(CachedSound.TargetFormat.SampleRate * CachedSound.TargetFormat.Channels));
        return $"{(int)time.TotalMinutes}:{time.Seconds:00}";
    }

    private void NowPlayingPause_Click(object sender, RoutedEventArgs e)
    {
        if (SourceOf(_nowPlaying) is not { } source) return;
        bool pause = !source.Paused;
        int position = source.Position;
        foreach (var provider in SourcesOf(_nowPlaying))
        {
            provider.Paused = pause;
            // Both outputs resume from the same place, even though their buffers differ.
            if (!pause) provider.Seek(position);
        }
        EnsurePlaybackMonitor();
        OnPlaybackChanged();
    }

    private void NowPlayingStop_Click(object sender, RoutedEventArgs e)
    {
        if (_nowPlaying is not null) StopSoundById(_nowPlaying.SoundId);
    }

    // ---- Seeking: the sound is silent while the position is chosen, then continues from
    // there. A sound that was already paused stays paused at the new position.

    private void NowPlayingSlider_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!BeginSeek()) return;
        var track = NowPlayingSlider.Template?.FindName("PART_Track", NowPlayingSlider) as Track;
        if (track?.Thumb?.IsMouseOver == true) return; // the handle drags itself
        // Clicked on the bar: jump there and follow the mouse until it is released.
        e.Handled = true;
        NowPlayingSlider.CaptureMouse();
        MoveSeekTo(e.GetPosition(NowPlayingSlider).X);
    }

    private void NowPlayingSlider_MouseMove(object sender, MouseEventArgs e)
    {
        if (_seeking is not null && NowPlayingSlider.IsMouseCaptured) MoveSeekTo(e.GetPosition(NowPlayingSlider).X);
    }

    // x is relative to the slider. Track.ValueFromPoint is not used: it measures from where
    // the handle was last drawn, so a second mouse event before the redraw moves too far.
    private void MoveSeekTo(double x)
    {
        if (NowPlayingSlider.Template?.FindName("PART_Track", NowPlayingSlider) is not Track track) return;
        double handle = track.Thumb?.ActualWidth ?? 0, range = track.ActualWidth - handle;
        if (range <= 0) return;
        double left = track.TranslatePoint(new Point(), NowPlayingSlider).X + handle / 2;
        NowPlayingSlider.Value = Math.Clamp((x - left) / range, 0, 1) * NowPlayingSlider.Maximum;
    }

    private void NowPlayingSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_seeking is not null) ShowNowPlayingTime();
    }

    private void NowPlayingSlider_MouseUp(object sender, MouseButtonEventArgs e)
    {
        EndSeek();
        if (NowPlayingSlider.IsMouseCaptured) NowPlayingSlider.ReleaseMouseCapture();
    }

    private void NowPlayingSlider_LostMouseCapture(object sender, MouseEventArgs e) => EndSeek();

    private bool BeginSeek()
    {
        if (SourceOf(_nowPlaying) is not { } source) return false;
        if (_seeking is not null) return true;
        _seekWasPaused = source.Paused;
        _seeking = _nowPlaying;
        foreach (var provider in SourcesOf(_seeking)) provider.Paused = true;
        return true;
    }

    private void EndSeek()
    {
        if (_seeking is not { } playback) return;
        _seeking = null;
        foreach (var provider in SourcesOf(playback))
        {
            provider.Seek((int)NowPlayingSlider.Value);
            provider.Paused = _seekWasPaused;
        }
        EnsurePlaybackMonitor();
        OnPlaybackChanged();
    }

    private static IEnumerable<CachedSoundSampleProvider> SourcesOf(ActivePlayback? playback)
    {
        if (playback?.MonitorHandle is { } monitor) yield return monitor.SourceProvider;
        if (playback?.VirtualHandle is { } virtualHandle) yield return virtualHandle.SourceProvider;
    }

    // With everything paused there is nothing to follow, so the timer can rest.
    private bool AllPlaybacksPaused()
        => _activePlaybacks.Values.All(list => list.All(p => SourceOf(p)?.Paused == true));
}
