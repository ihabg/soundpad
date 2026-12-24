using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SoundPad.App.Audio;
using SoundPad.App.Models;
using SoundPad.App.Services;

namespace SoundPad.App;

// Auto push-to-talk, voice ducking and even loudness.
public partial class MainWindow
{
    // Replaced by checks that must not press real keys.
    private Func<PushToTalkService> _createPushToTalk = () => new PushToTalkService();

    private PushToTalkService? _pushToTalk;
    private VoiceDucker?       _voiceDucker;
    private bool               _restoringVoice;
    private bool               _capturingTalkKey;
    private int                _loudnessEpoch;
    private bool               _loudnessScanning;
    private readonly HashSet<Guid> _loudnessFailed = new();

    private void RestoreVoiceSettings()
    {
        _restoringVoice = true;
        PushToTalkSwitch.IsChecked   = _settings.PushToTalkEnabled;
        DuckingSwitch.IsChecked      = _settings.VoiceDuckingEnabled;
        DuckingAmountSlider.Value      = Math.Clamp(_settings.VoiceDuckingAmount, 0, 100);
        DuckingSensitivitySlider.Value = Math.Clamp(_settings.VoiceDuckingSensitivity, 0, 100);
        EvenLoudnessSwitch.IsChecked = _settings.EvenLoudness;
        _restoringVoice = false;
        RefreshVoiceUI();
        ApplyVoiceDucking();
        QueueLoudnessScan();
    }

    private void RefreshVoiceUI()
    {
        PushToTalkKeyText.Text = _capturingTalkKey ? "Press your talk key or mouse button… (Esc to cancel)"
            : _settings.PushToTalkKey == 0 ? "No talk key chosen" : $"Talk key: {_settings.PushToTalkKeyName}";
        DuckingOptions.IsEnabled    = _settings.VoiceDuckingEnabled;
        DuckingAmountLabel.Text      = $"{_settings.VoiceDuckingAmount}%";
        DuckingSensitivityLabel.Text = $"{_settings.VoiceDuckingSensitivity}%";
    }

    // ---- Auto push-to-talk

    private void PushToTalkSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (_restoringVoice) return;
        _settings.PushToTalkEnabled = PushToTalkSwitch.IsChecked == true;
        SaveSettings();
        UpdatePushToTalk();
        if (_settings.PushToTalkEnabled && _settings.PushToTalkKey == 0) StartTalkKeyCapture();
    }

    private void SetTalkKey_Click(object sender, RoutedEventArgs e) => StartTalkKeyCapture();

    private void StartTalkKeyCapture()
    {
        if (_capturingTalkKey) return;
        _capturingTalkKey = true;
        PreviewKeyDown   += CaptureTalkKey_KeyDown;
        PreviewMouseDown += CaptureTalkKey_MouseDown;
        Focus();
        RefreshVoiceUI();
    }

    private void EndTalkKeyCapture()
    {
        _capturingTalkKey = false;
        PreviewKeyDown   -= CaptureTalkKey_KeyDown;
        PreviewMouseDown -= CaptureTalkKey_MouseDown;
        RefreshVoiceUI();
    }

    private void CaptureTalkKey_KeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape) { EndTalkKeyCapture(); return; }
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            StatusText.Text = "Ctrl, Alt, Shift and Win would interfere with SoundPad's shortcuts. Choose another talk key.";
            return;
        }
        SetTalkKey(KeyInterop.VirtualKeyFromKey(key), key.ToString());
    }

    private void CaptureTalkKey_MouseDown(object sender, MouseButtonEventArgs e)
    {
        switch (e.ChangedButton)
        {
            case MouseButton.Middle:   e.Handled = true; SetTalkKey(0x04, "Middle mouse button"); break;
            case MouseButton.XButton1: e.Handled = true; SetTalkKey(0x05, "Mouse back button"); break;
            case MouseButton.XButton2: e.Handled = true; SetTalkKey(0x06, "Mouse forward button"); break;
            default: EndTalkKeyCapture(); break; // a normal click elsewhere cancels
        }
    }

    private void SetTalkKey(int key, string name)
    {
        if (key == 0) return;
        _settings.PushToTalkKey     = key;
        _settings.PushToTalkKeyName = name;
        SaveSettings();
        EndTalkKeyCapture();
        StatusText.Text = $"Talk key set: {name}";
    }

    private void UpdatePushToTalk()
    {
        int key = _settings.PushToTalkEnabled ? _settings.PushToTalkKey : 0;
        if (key == 0 && _pushToTalk is null) return;
        bool talking = _activePlaybacks.Values.Any(list => list.Any(p =>
            p.VirtualHandle is { IsFinished: false } handle && !handle.SourceProvider.Paused));
        (_pushToTalk ??= _createPushToTalk()).Update(talking, key);
    }

    // ---- Voice ducking

    private void DuckingSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (_restoringVoice) return;
        _settings.VoiceDuckingEnabled = DuckingSwitch.IsChecked == true;
        SaveSettings();
        RefreshVoiceUI();
        ApplyVoiceDucking();
        if (_settings.VoiceDuckingEnabled && _micPassthrough is null)
            StatusText.Text = "Voice ducking starts working when microphone passthrough is on.";
    }

    private void DuckingSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_restoringVoice || !IsInitialized) return;
        _settings.VoiceDuckingAmount      = (int)Math.Round(DuckingAmountSlider.Value);
        _settings.VoiceDuckingSensitivity = (int)Math.Round(DuckingSensitivitySlider.Value);
        RefreshVoiceUI();
        ApplyVoiceDucking();
        SaveSettingsSoon();
    }

    // Attaches to the running microphone passthrough, or detaches completely.
    private void ApplyVoiceDucking()
    {
        if (!_settings.VoiceDuckingEnabled || _micPassthrough is null)
        {
            if (_micPassthrough is not null) _micPassthrough.AudioCaptured = null;
            _voiceDucker = null;
            SetDuckingGain(1f);
            return;
        }
        _voiceDucker ??= new VoiceDucker(gain => { if (_voiceDucker is not null) SetDuckingGain(gain); });
        _voiceDucker.DuckedGain  = ConvertUiVolumeToGain(1f - Math.Clamp(_settings.VoiceDuckingAmount, 0, 100) / 100f);
        _voiceDucker.ThresholdDb = -20 - 0.4 * Math.Clamp(_settings.VoiceDuckingSensitivity, 0, 100);
        _micPassthrough.AudioCaptured = _voiceDucker.Process;
    }

    private void SetDuckingGain(float gain)
    {
        if (_monitorEngine is { } monitor)       monitor.DuckingGain = gain;
        if (_virtualEngine is { } virtualOutput) virtualOutput.DuckingGain = gain;
    }

    // ---- Even loudness

    private void EvenLoudnessSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (_restoringVoice) return;
        _settings.EvenLoudness = EvenLoudnessSwitch.IsChecked == true;
        SaveSettings();
        QueueLoudnessScan();
    }

    private float LoudnessGain(SoundItem item)
        => _settings.EvenLoudness && item.LoudnessDb is { } loudness && item.LoudnessPeak is { } peak
            ? LoudnessMeter.GainFor(loudness, peak) : 1f;

    private void ForgetLoudness(SoundItem item)
    {
        _loudnessEpoch++;
        _loudnessFailed.Remove(item.Id);
        item.LoudnessDb = item.LoudnessPeak = null;
    }

    private (CachedSound Sound, List<(int S, int E)> Segments)? LoudnessSource(SoundItem item)
    {
        if (!_cachedSounds.TryGetValue(item.Id, out var sound)) return null;
        if (!EffectProcessor.HasEffects(item)) return (sound, GetSegments(sound, item));
        // Sounds with effects are measured after their first render, as they are heard.
        return _processedSounds.TryGetValue(item.Id, out var processed) ? (processed, [(0, processed.TotalSamples)]) : null;
    }

    // Measures sounds that were never measured, one at a time on a lowest-priority thread.
    private async void QueueLoudnessScan()
    {
        if (!_settings.EvenLoudness || _loudnessScanning) return;
        _loudnessScanning = true;
        bool measured = false;
        try
        {
            while (_settings.EvenLoudness && !_isExiting)
            {
                SoundItem? item = null;
                (CachedSound Sound, List<(int S, int E)> Segments)? source = null;
                foreach (var candidate in _library)
                {
                    if (candidate.LoudnessDb is not null || _loudnessFailed.Contains(candidate.Id)) continue;
                    source = LoudnessSource(candidate);
                    if (source is null) continue;
                    item = candidate;
                    break;
                }
                if (item is null) break;

                int epoch = _loudnessEpoch;
                var (sound, segments) = source!.Value;
                try
                {
                    var (loudness, peak) = await RunInBackground(() => LoudnessMeter.Measure(sound, segments));
                    if (epoch != _loudnessEpoch) continue; // edited meanwhile, so measure again
                    item.LoudnessDb   = Math.Round(loudness, 2);
                    item.LoudnessPeak = Math.Round(peak, 4);
                    measured = true;
                }
                catch (Exception ex)
                {
                    _loudnessFailed.Add(item.Id);
                    AppLogger.Warn("Loudness", $"Could not measure '{item.DisplayName}'", ex);
                }
            }
        }
        finally { _loudnessScanning = false; }
        if (measured) TrySaveDecks();
    }

    private static Task<T> RunInBackground<T>(Func<T> work)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        new Thread(() =>
        {
            try { result.SetResult(work()); }
            catch (Exception ex) { result.SetException(ex); }
        }) { IsBackground = true, Priority = ThreadPriority.Lowest, Name = "Loudness" }.Start();
        return result.Task;
    }
}
