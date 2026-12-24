using Microsoft.Win32;
using NAudio.MediaFoundation;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using SoundPad.App.Audio;
using SoundPad.App.Dialogs;
using SoundPad.App.Hotkeys;
using SoundPad.App.Models;
using SoundPad.App.Services;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;
using ControlAppearance = Wpf.Ui.Controls.ControlAppearance;
using SymbolRegular = Wpf.Ui.Controls.SymbolRegular;
using UiBadge = Wpf.Ui.Controls.Badge;
using UiButton = Wpf.Ui.Controls.Button;
using UiCard = Wpf.Ui.Controls.Card;
using UiSymbolIcon = Wpf.Ui.Controls.SymbolIcon;

namespace SoundPad.App;

public partial class MainWindow : Wpf.Ui.Controls.FluentWindow
{
    
    
    
    private AudioPlaybackEngine? _monitorEngine;
    private AudioPlaybackEngine? _virtualEngine;

    
    
    
    
    
    private List<Deck>                             _decks        = new();
    private Deck                                   _activeDeck   = null!;
    private List<SoundItem>                        _library      => _activeDeck.Sounds;
    private readonly Dictionary<Guid, CachedSound> _cachedSounds      = new Dictionary<Guid, CachedSound>();
    private readonly Dictionary<Guid, CachedSound> _processedSounds   = new();
    private int                                     _effectRenderEpoch;

    
    private AppSettings _settings;
    private readonly Action? _saveSettingsOverride;
    private readonly Action? _saveDecksOverride;

    
    private HotkeyManager?        _hotkeys;
    private HotkeyService?        _hotkeyService;
    private MicPassthrough?       _micPassthrough;
    private WinForms.NotifyIcon?  _trayIcon;

    
    
    private bool _isExiting;

    
    
    private OffsetSampleProvider? _virtualTestToneProvider;

    
    private string? _lastReleaseUrl;

    
    private string?                  _lastUpdateTag;
    private string?                  _installerAssetUrl;
    private string?                  _installerAssetName;
    private string?                  _installerChecksumUrl;
    private CancellationTokenSource? _downloadCts;
    private bool                     _isDownloading;

    
    private sealed record RowControls(Action<bool> SetActive);

    private sealed class ActivePlayback
    {
        public Guid            SoundId       { get; init; }
        public string          Name          { get; init; } = "";
        public PlaybackHandle? MonitorHandle { get; init; }
        public PlaybackHandle? VirtualHandle { get; set; }

        public bool IsFinished =>
            (MonitorHandle is null || MonitorHandle.IsFinished) &&
            (VirtualHandle is null || VirtualHandle.IsFinished);
    }

    private readonly Dictionary<Guid, List<ActivePlayback>> _activePlaybacks = new();
    internal bool InterruptPreviousSounds => InterruptSoundsSwitch?.IsChecked ?? _settings.InterruptPreviousSounds;
    private readonly Dictionary<Guid, RowControls>    _rowControls     = new();
    private DispatcherTimer?                           _playbackMonitor;

    
    private DispatcherTimer? _deckSaveDebounceTimer;
    private DispatcherTimer? _searchDebounceTimer;

    
    private const  string  InternalReorderFormat = "SoundPadInternalReorder";
    private        Point   _dragStartPoint;
    private        bool    _dragReady;
    private        Guid    _dragSourceId   = Guid.Empty; 
    private        Guid    _pendingPlayId  = Guid.Empty; 
    private        Border? _dropIndicator;
    private        int     _dropIndicatorIndex = -1;     

    
    
    
    internal event Action<Guid, bool>? PlaybackStateChanged;
    internal event Action<Deck>?       ActiveDeckChanged;
    private  MiniWindow?               _miniWindow;

    
    
    private InstantReplayService? _instantReplay;
    private DispatcherTimer?      _irSignalTimer;
    
    private bool                  _irOperationPending;

    
    
    private readonly HashSet<Guid> _exportInProgress = new();

    
    
    
    public MainWindow()
    {
        StartupLogger.Log("Constructor begin");

        try
        {
            _settings = AppSettingsService.Load();
            StartupLogger.Log("Settings loaded");
        }
        catch (Exception ex)
        {
            StartupLogger.Log($"Settings load FAILED ({ex.GetType().Name}): {ex.Message} — using defaults");
            _settings = new AppSettings();
        }

        try
        {
            StartupLogger.Log("InitializeComponent begin");
            InitializeComponent();
            StartupLogger.Log("InitializeComponent done");
        }
        catch (Exception ex)
        {
            StartupLogger.Log($"InitializeComponent FAILED ({ex.GetType().Name}): {ex.Message}");
            StartupLogger.Log($"  Stack: {ex.StackTrace}");
            throw; 
        }

        RestoreWindowBounds();
        RefreshSoundboardLockUI();
        StartupLogger.Log("Constructor end");
    }

    // Allows playback integration checks to use isolated settings/storage and a
    // silent output, without changing the user's library or opening devices.
    internal MainWindow(AppSettings settings, Action saveSettings, Action saveDecks)
    {
        _settings = settings;
        _saveSettingsOverride = saveSettings;
        _saveDecksOverride = saveDecks;
        InitializeComponent();
    }

    private void RestoreWindowBounds()
    {
        if (_settings.WindowWidth is > 0 && _settings.WindowHeight is > 0)
        {
            Width  = _settings.WindowWidth.Value;
            Height = _settings.WindowHeight.Value;
        }

        if (_settings.WindowLeft is double left && _settings.WindowTop is double top && IsOnScreen(left, top))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = left;
            Top  = top;
        }
    }

    
    private static bool IsOnScreen(double left, double top)
    {
        double virtualLeft   = SystemParameters.VirtualScreenLeft;
        double virtualTop    = SystemParameters.VirtualScreenTop;
        double virtualRight  = virtualLeft + SystemParameters.VirtualScreenWidth;
        double virtualBottom = virtualTop  + SystemParameters.VirtualScreenHeight;

        return left >= virtualLeft && left < virtualRight
            && top  >= virtualTop  && top  < virtualBottom;
    }

    private void SaveSettings()
    {
        if (_saveSettingsOverride is not null) { _saveSettingsOverride(); return; }
        try
        {
            AppSettingsService.Save(_settings);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Settings", "Failed to save settings", ex);
            try { StatusText.Text = "⚠ Settings could not be saved"; } catch { }
        }
    }

    private void TrySaveDecks()
    {
        if (_saveDecksOverride is not null) { _saveDecksOverride(); return; }
        try
        {
            DeckService.Save(_decks);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Decks", "Failed to save decks", ex);
            try { StatusText.Text = "⚠ Deck data could not be saved"; } catch { }
        }
    }

    private void ScheduleDeckSave()
    {
        if (_deckSaveDebounceTimer is null)
        {
            _deckSaveDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _deckSaveDebounceTimer.Tick += (_, _) =>
            {
                _deckSaveDebounceTimer.Stop();
                TrySaveDecks();
            };
        }
        _deckSaveDebounceTimer.Stop();
        _deckSaveDebounceTimer.Start();
    }

    
    
    public void ShowFatalError(string message)
    {
        try { StatusText.Text = message; } catch { }
    }

    

    private void InitializeTrayIcon()
    {
        var appIcon = GetAppIcon();
        SetWindowIcon(appIcon);

        _trayIcon = new WinForms.NotifyIcon
        {
            Text    = "SoundPad",
            Icon    = appIcon,
            Visible = true
        };

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("Show SoundPad",    null, (_, _) => Dispatcher.Invoke(ShowFromTray));
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Stop All Sounds",  null, (_, _) => Dispatcher.Invoke(StopAllSounds));
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Exit",             null, (_, _) => Dispatcher.Invoke(ExitApp));

        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick     += (_, _) => Dispatcher.Invoke(ShowFromTray);
    }

    
    
    private static System.Drawing.Icon GetAppIcon()
    {
        var resourceIco = Path.Combine(AppContext.BaseDirectory, "Resources", "app.ico");
        if (File.Exists(resourceIco))
        {
            try { return new System.Drawing.Icon(resourceIco); }
            catch { }
        }

        try
        {
            var path = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(path))
            {
                var ico = System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (ico is not null) return ico;
            }
        }
        catch { }

        return System.Drawing.SystemIcons.Application;
    }

    
    private void SetWindowIcon(System.Drawing.Icon icon)
    {
        try
        {
            Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                icon.Handle,
                System.Windows.Int32Rect.Empty,
                System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
        }
        catch { }
    }

    private void ShowFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
        RefreshNowPlaying();
    }

    
    
    private void ExitApp()
    {
        _isExiting = true;
        Close();
    }

    private void Window_StateChanged(object sender, EventArgs e)
    {
        RefreshNowPlaying();
        if (WindowState == WindowState.Minimized && _settings.MinimizeToTray)
            Hide();
    }

    private void RestoreBehaviorSettings()
    {
        InterruptSoundsSwitch.Checked   -= InterruptSoundsSwitch_Checked;
        InterruptSoundsSwitch.Unchecked -= InterruptSoundsSwitch_Unchecked;
        InterruptSoundsSwitch.IsChecked  = _settings.InterruptPreviousSounds;
        InterruptSoundsSwitch.Checked   += InterruptSoundsSwitch_Checked;
        InterruptSoundsSwitch.Unchecked += InterruptSoundsSwitch_Unchecked;

        AutoUpdateSwitch.Checked   -= AutoUpdateSwitch_Checked;
        AutoUpdateSwitch.Unchecked -= AutoUpdateSwitch_Unchecked;
        AutoUpdateSwitch.IsChecked  = _settings.EnableAutoUpdateChecks;
        AutoUpdateSwitch.Checked   += AutoUpdateSwitch_Checked;
        AutoUpdateSwitch.Unchecked += AutoUpdateSwitch_Unchecked;

        MinimizeToTraySwitch.Checked   -= MinimizeToTraySwitch_Checked;
        MinimizeToTraySwitch.Unchecked -= MinimizeToTraySwitch_Unchecked;
        MinimizeToTraySwitch.IsChecked  = _settings.MinimizeToTray;
        MinimizeToTraySwitch.Checked   += MinimizeToTraySwitch_Checked;
        MinimizeToTraySwitch.Unchecked += MinimizeToTraySwitch_Unchecked;

        CloseToTraySwitch.Checked   -= CloseToTraySwitch_Checked;
        CloseToTraySwitch.Unchecked -= CloseToTraySwitch_Unchecked;
        CloseToTraySwitch.IsChecked  = _settings.CloseToTray;
        CloseToTraySwitch.Checked   += CloseToTraySwitch_Checked;
        CloseToTraySwitch.Unchecked += CloseToTraySwitch_Unchecked;

        
        
        bool actualStartup = ReadStartWithWindowsRegistryState();
        if (_settings.StartWithWindows != actualStartup)
        {
            _settings.StartWithWindows = actualStartup;
            SaveSettings();
        }

        
        
        StartWithWindowsSwitch.Checked   -= StartWithWindowsSwitch_Checked;
        StartWithWindowsSwitch.Unchecked -= StartWithWindowsSwitch_Unchecked;
        StartWithWindowsSwitch.IsChecked  = _settings.StartWithWindows;
        StartWithWindowsSwitch.Checked   += StartWithWindowsSwitch_Checked;
        StartWithWindowsSwitch.Unchecked += StartWithWindowsSwitch_Unchecked;
    }

    

    private void InterruptSoundsSwitch_Checked(object sender, RoutedEventArgs e)
    {
        SyncInterruptSoundsSetting();
    }

    private void InterruptSoundsSwitch_Unchecked(object sender, RoutedEventArgs e)
    {
        SyncInterruptSoundsSetting();
    }

    private void SyncInterruptSoundsSetting()
    {
        _settings.InterruptPreviousSounds = InterruptSoundsSwitch.IsChecked == true;
        SaveSettings();
        foreach (var id in _activePlaybacks.Keys) UpdateRowState(id, active: true);
    }

    private void AutoUpdateSwitch_Checked(object sender, RoutedEventArgs e)
    {
        _settings.EnableAutoUpdateChecks = true;
        SaveSettings();
    }

    private void AutoUpdateSwitch_Unchecked(object sender, RoutedEventArgs e)
    {
        _settings.EnableAutoUpdateChecks = false;
        SaveSettings();
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        StatusText.Text = "Checking for updates...";

        var result = await UpdateCheckService.CheckAsync(GetAppVersion());

        switch (result.Status)
        {
            case UpdateStatus.UpdateAvailable:
                _lastReleaseUrl = result.ReleaseUrl;
                StatusText.Text = $"Update available: {result.LatestTag}";
                ShowUpdateAvailableUI(result);
                break;
            case UpdateStatus.UpToDate:
                StatusText.Text = "SoundPad is up to date.";
                HideUpdateAvailablePanel();
                break;
            default:
                StatusText.Text = "Could not check for updates. Check your internet connection.";
                break;
        }

        if (!_isDownloading)
            CheckUpdatesButton.IsEnabled = true;
    }

    private void OpenReleases_Click(object sender, RoutedEventArgs e)
    {
        var url = _lastReleaseUrl ?? "https://github.com/ihabg/soundpad/releases";
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch { }
    }

    private async Task RunAutoUpdateCheckAsync()
    {
        StartupLogger.Log("Auto update check begin");
        try
        {
            var result = await UpdateCheckService.CheckAsync(GetAppVersion());

            
            _settings.LastUpdateCheckUtc = DateTime.UtcNow;
            SaveSettings();

            StartupLogger.Log($"Auto update check result: {result.Status}");

            if (result.Status == UpdateStatus.UpdateAvailable)
            {
                _lastReleaseUrl = result.ReleaseUrl;
                StatusText.Text = $"Update available: {result.LatestTag}";
                ShowUpdateAvailableUI(result);
            }
        }
        catch (Exception ex)
        {
            StartupLogger.Log($"Auto update check unexpected error: {ex.Message}");
        }
    }

    private void ShowUpdateAvailableUI(UpdateCheckResult result)
    {
        _lastUpdateTag       = result.LatestTag;
        _installerAssetUrl   = result.InstallerAssetUrl;
        _installerAssetName  = result.InstallerAssetName;
        _installerChecksumUrl = result.InstallerChecksumUrl;

        UpdateVersionText.Text = $"Version {result.LatestTag} is available";

        var title = result.ReleaseName;
        if (!string.IsNullOrWhiteSpace(title) &&
            !string.Equals(title, result.LatestTag, StringComparison.OrdinalIgnoreCase))
        {
            UpdateTitleText.Text       = title;
            UpdateTitleText.Visibility = Visibility.Visible;
        }
        else
        {
            UpdateTitleText.Visibility = Visibility.Collapsed;
        }

        var notes = TruncateNotes(result.ReleaseBody, 400);
        if (!string.IsNullOrWhiteSpace(notes))
        {
            UpdateBodyText.Text         = notes;
            UpdateBodyScroll.Visibility = Visibility.Visible;
        }
        else
        {
            UpdateBodyScroll.Visibility = Visibility.Collapsed;
        }

        if (!string.IsNullOrEmpty(_installerAssetUrl))
        {
            DownloadInstallButton.Visibility = Visibility.Visible;
            NoAssetText.Visibility           = Visibility.Collapsed;
        }
        else
        {
            DownloadInstallButton.Visibility = Visibility.Collapsed;
            NoAssetText.Visibility           = Visibility.Visible;
        }

        if (!_isDownloading)
            DownloadProgressPanel.Visibility = Visibility.Collapsed;
        UpdateAvailablePanel.Visibility = Visibility.Visible;
    }

    private void HideUpdateAvailablePanel()
    {
        _downloadCts?.Cancel();
        UpdateAvailablePanel.Visibility = Visibility.Collapsed;
    }

    private void LaterUpdate_Click(object sender, RoutedEventArgs e) => HideUpdateAvailablePanel();

    private async void DownloadInstall_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_installerAssetUrl))
            return;

        var fileName = !string.IsNullOrEmpty(_installerAssetName)
            ? _installerAssetName
            : $"SoundPad-Setup-{_lastUpdateTag?.TrimStart('v') ?? "latest"}.exe";

        _downloadCts?.Dispose();
        _downloadCts   = new CancellationTokenSource();
        _isDownloading = true;

        CheckUpdatesButton.IsEnabled     = false;
        DownloadInstallButton.IsEnabled  = false;
        LaterButton.IsEnabled            = false;
        DownloadProgressPanel.Visibility = Visibility.Visible;
        DownloadStatusText.Text          = "Starting download…";
        DownloadProgressBar.Value        = 0;
        DownloadProgressBar.IsIndeterminate = false;

        var progress = new Progress<(long Downloaded, long Total)>(UpdateDownloadProgress);

        string localPath;
        try
        {
            localPath = await UpdateDownloadService.DownloadAsync(
                _installerAssetUrl,
                _installerChecksumUrl,
                fileName,
                progress,
                _downloadCts.Token);
        }
        catch (OperationCanceledException)
        {
            _isDownloading = false;
            _downloadCts?.Dispose();
            _downloadCts = null;
            DownloadProgressPanel.Visibility = Visibility.Collapsed;
            DownloadInstallButton.IsEnabled  = true;
            LaterButton.IsEnabled            = true;
            CheckUpdatesButton.IsEnabled     = true;
            DownloadStatusText.Text          = "";
            return;
        }
        catch (Exception ex)
        {
            _isDownloading = false;
            _downloadCts?.Dispose();
            _downloadCts = null;
            DownloadProgressPanel.Visibility = Visibility.Collapsed;
            DownloadInstallButton.IsEnabled  = true;
            LaterButton.IsEnabled            = true;
            CheckUpdatesButton.IsEnabled     = true;
            MessageBox.Show(
                $"Download failed: {ex.Message}\n\nUse Open Release Page to download manually.",
                "Download Failed",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        DownloadStatusText.Text = "Download verified. Ready to install.";

        var confirm = MessageBox.Show(
            $"SoundPad will close and the installer will launch.\n\nInstall {_lastUpdateTag} now?",
            "Install Update",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
        {
            _isDownloading = false;
            _downloadCts?.Dispose();
            _downloadCts = null;
            DownloadProgressPanel.Visibility = Visibility.Collapsed;
            DownloadInstallButton.IsEnabled  = true;
            LaterButton.IsEnabled            = true;
            CheckUpdatesButton.IsEnabled     = true;
            return;
        }

        LaunchInstallerAndExit(localPath);
        
        _isDownloading = false;
        _downloadCts?.Dispose();
        _downloadCts = null;
        DownloadProgressPanel.Visibility = Visibility.Collapsed;
        DownloadInstallButton.IsEnabled  = true;
        LaterButton.IsEnabled            = true;
        CheckUpdatesButton.IsEnabled     = true;
    }

    private void CancelDownload_Click(object sender, RoutedEventArgs e) => _downloadCts?.Cancel();

    private void UpdateDownloadProgress((long Downloaded, long Total) t)
    {
        if (t.Total > 0)
        {
            DownloadProgressBar.IsIndeterminate = false;
            DownloadProgressBar.Value = (double)t.Downloaded / t.Total * 100.0;
            DownloadStatusText.Text   = $"Downloading… {FormatBytes(t.Downloaded)} / {FormatBytes(t.Total)}";
        }
        else
        {
            DownloadProgressBar.IsIndeterminate = true;
            DownloadStatusText.Text             = $"Downloading… {FormatBytes(t.Downloaded)}";
        }
    }

    private void LaunchInstallerAndExit(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Could not launch installer: {ex.Message}\n\nThe file is at:\n{path}",
                "Launch Failed",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return;
        }
        ExitApp();
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes >= 1_048_576)
            return $"{bytes / 1_048_576.0:F1} MB";
        if (bytes >= 1_024)
            return $"{bytes / 1_024.0:F0} KB";
        return $"{bytes} B";
    }

    private static string? TruncateNotes(string? body, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(body)) return null;
        body = body.Trim();
        return body.Length <= maxLen ? body : body[..maxLen] + "…";
    }

    private void MinimizeToTraySwitch_Checked(object sender, RoutedEventArgs e)
    {
        _settings.MinimizeToTray = true;
        SaveSettings();
    }

    private void MinimizeToTraySwitch_Unchecked(object sender, RoutedEventArgs e)
    {
        _settings.MinimizeToTray = false;
        SaveSettings();
    }

    private void CloseToTraySwitch_Checked(object sender, RoutedEventArgs e)
    {
        _settings.CloseToTray = true;
        SaveSettings();
    }

    private void CloseToTraySwitch_Unchecked(object sender, RoutedEventArgs e)
    {
        _settings.CloseToTray = false;
        SaveSettings();
    }

    private void StartWithWindowsSwitch_Checked(object sender, RoutedEventArgs e)
    {
        _settings.StartWithWindows = true;
        ApplyStartWithWindows(true);
        SaveSettings();
    }

    private void StartWithWindowsSwitch_Unchecked(object sender, RoutedEventArgs e)
    {
        _settings.StartWithWindows = false;
        ApplyStartWithWindows(false);
        SaveSettings();
    }

    

    private const string StartupRegistryPath  = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupRegistryValue = "SoundPad";

    private void ApplyStartWithWindows(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupRegistryPath, writable: true);
            if (key is null)
            {
                StatusText.Text = "Could not open startup registry key.";
                return;
            }

            if (enable)
            {
                var exePath = Environment.ProcessPath;
                if (string.IsNullOrEmpty(exePath))
                {
                    StatusText.Text = "Could not determine app path for startup entry.";
                    return;
                }
                key.SetValue(StartupRegistryValue, $"\"{exePath}\"");
                StatusText.Text = "SoundPad will start with Windows.";
            }
            else
            {
                key.DeleteValue(StartupRegistryValue, throwOnMissingValue: false);
                StatusText.Text = "Removed SoundPad from Windows startup.";
            }
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Startup setting failed: {ex.Message}";

            
            _settings.StartWithWindows = !enable;
            SaveSettings();
            StartWithWindowsSwitch.Checked   -= StartWithWindowsSwitch_Checked;
            StartWithWindowsSwitch.Unchecked -= StartWithWindowsSwitch_Unchecked;
            StartWithWindowsSwitch.IsChecked  = _settings.StartWithWindows;
            StartWithWindowsSwitch.Checked   += StartWithWindowsSwitch_Checked;
            StartWithWindowsSwitch.Unchecked += StartWithWindowsSwitch_Unchecked;
        }
    }

    private static bool ReadStartWithWindowsRegistryState()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupRegistryPath);
            return key?.GetValue(StartupRegistryValue) is not null;
        }
        catch { return false; }
    }

    
    
    
    
    
    private void SyncStartupRegistryPath()
    {
        if (!_settings.StartWithWindows) return;

        var exePath = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exePath)) return;

        var expected = $"\"{exePath}\"";

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupRegistryPath, writable: true);
            if (key is null) return;

            var current = key.GetValue(StartupRegistryValue) as string;
            if (string.Equals(current, expected, StringComparison.OrdinalIgnoreCase)) return;

            key.SetValue(StartupRegistryValue, expected);
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Could not update startup entry: {ex.Message}";
        }
    }

    

    
    
    private static bool IsVirtualAudioRouterDevice(string name) =>
        name.Contains("CABLE",       StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Voicemeeter", StringComparison.OrdinalIgnoreCase);

    private static string GetAppVersion()
    {
        var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        return v is null ? "1.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
    }

    
    
    
    private static int FindDeviceIndex<T>(IList<T> items, string? savedName, int? savedNumber,
                                           Func<T, string> nameOf, Func<T, int> numberOf)
    {
        if (!string.IsNullOrEmpty(savedName))
        {
            for (int i = 0; i < items.Count; i++)
                if (nameOf(items[i]) == savedName)
                    return i;
            // Device numbers shift when devices come and go, so the number alone
            // could silently pick a different device.
            return -1;
        }

        if (savedNumber is not null)
        {
            for (int i = 0; i < items.Count; i++)
                if (numberOf(items[i]) == savedNumber.Value)
                    return i;
        }

        return -1;
    }

    
    
    
    
    protected override void OnSourceInitialized(EventArgs e)
    {
        StartupLogger.Log("OnSourceInitialized begin");
        base.OnSourceInitialized(e);
        try
        {
            var helper = new System.Windows.Interop.WindowInteropHelper(this);
            var hwnd   = helper.Handle;
            StartupLogger.Log($"HWND = 0x{hwnd:X16} {(hwnd == IntPtr.Zero ? "— ZERO, hotkeys will fail" : "OK")}");

            var src = System.Windows.Interop.HwndSource.FromHwnd(hwnd);
            StartupLogger.Log($"HwndSource = {(src is null ? "NULL — hotkeys will fail" : "OK")}");

            _hotkeys = new HotkeyManager(this);
            StartupLogger.Log("HotkeyManager created");

            _hotkeyService = new HotkeyService(_hotkeys);
            _hotkeyService.HotkeyTriggered             += OnSoundHotkeyTriggered;
            _hotkeyService.StopAllHotkeyTriggered      += OnStopAllHotkeyTriggered;
            _hotkeyService.InstantReplayClipTriggered  += SaveInstantReplayClip;
            _hotkeyService.InstantReplayToggleTriggered += ToggleInstantReplay;
            _hotkeyService.SoundboardLockTriggered += ToggleSoundboardLock;
            _hotkeyService.RandomSoundTriggered += PlayRandomSound;
            StartupLogger.Log("HotkeyService ready");
        }
        catch (Exception ex)
        {
            _hotkeys       = null;
            _hotkeyService = null;
            StartupLogger.Log($"Hotkey init FAILED ({ex.GetType().Name}): {ex.Message}");
            StartupLogger.Log($"  Stack: {ex.StackTrace}");
        }
        StartupLogger.Log("OnSourceInitialized end");
    }

    private void OnSoundHotkeyTriggered(Guid soundId)
    {
        var item = _library.FirstOrDefault(x => x.Id == soundId);
        // The talk key pressed by SoundPad can complete a shortcut whose Ctrl or Alt is still held.
        if (item?.Hotkey is { } hotkey && _pushToTalk?.JustPressed(hotkey.Key) == true) return;
        if (item is not null)
            TriggerSound(item, (int)(item.Hotkey?.Key ?? 0));
    }

    private void OnStopAllHotkeyTriggered()
    {
        StopAllSounds();
        if (_settings.PushToTalkEnabled)
            _pushToTalk?.ReleaseAfterShortcut(_settings.PushToTalkKey, (int)(_settings.StopAllHotkey?.Key ?? 0));
    }

    
    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        StartupLogger.Log("MainWindow_Loaded begin");
        try
        {
            StartupLogger.Log("LoadLibrary begin");
            LoadLibrary();
            StartupLogger.Log("LoadLibrary done");

            
            SoundsPanel.PreviewMouseMove += SoundsPanel_PreviewMouseMove;
            GridPanel.PreviewMouseMove   += GridPanel_PreviewMouseMove;

            StartupLogger.Log("PopulateDeviceLists begin");
            PopulateDeviceLists();
            RestoreMasterVolumes();
            StartupLogger.Log("PopulateDeviceLists done");

            StartupLogger.Log("PopulateMicList begin");
            PopulateMicList();
            StartupLogger.Log("PopulateMicList done");

            StartupLogger.Log("RestoreMicPassthroughState begin");
            RestoreMicPassthroughState();
            StartDeviceWatcher();
            StartupLogger.Log("RestoreSelectedTab begin");
            RestoreSelectedTab();
            StartupLogger.Log("RestoreBehaviorSettings begin");
            RestoreBehaviorSettings();
            RestoreAudioPerformancePreset();
            RestoreVoiceSettings();
            RefreshRandomHotkeyDisplay();
            RestoreMidi();
            StartupLogger.Log("SyncStartupRegistryPath begin");
            SyncStartupRegistryPath();
            StartupLogger.Log("InitializeTrayIcon begin");
            InitializeTrayIcon();
            StartupLogger.Log("InitializeTrayIcon done");
            AboutVersionText.Text    = $"Version {GetAppVersion()}";
            AboutDataFolderText.Text = AppPaths.AppDataDir;

            StartupLogger.Log("MainWindow_Loaded end — queuing deferred hotkey registration");
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
            {
                StartupLogger.Log("Deferred hotkey registration begin");
                try
                {
                    ReregisterAllHotkeysAndReport("startup");
                    StartupLogger.Log("Deferred hotkey registration done");
                }
                catch (Exception ex)
                {
                    StartupLogger.Log($"Deferred hotkey registration FAILED ({ex.GetType().Name}): {ex.Message}");
                    StartupLogger.Log($"  Stack: {ex.StackTrace}");
                    try { StatusText.Text = $"Hotkey startup error: {ex.Message}"; } catch { }
                }

                RestoreInstantReplaySettings();
                InitializeRecordingWorkspace();
                EnsureSoundEditor();

                if (_settings.MiniOpenOnStartup)
                    OpenMiniMode();
            }));

            
            
            if (_settings.EnableAutoUpdateChecks)
            {
                var lastCheck = _settings.LastUpdateCheckUtc;
                if (lastCheck is null || (DateTime.UtcNow - lastCheck.Value).TotalHours >= 24)
                {
                    Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                        new Action(() => _ = RunAutoUpdateCheckAsync()));
                }
            }
        }
        catch (Exception ex)
        {
            StartupLogger.Log($"MainWindow_Loaded FAILED ({ex.GetType().Name}): {ex.Message}");
            StartupLogger.Log($"  Stack: {ex.StackTrace}");
            try { StatusText.Text = $"Startup error: {ex.Message}"; } catch { }
        }
        StartupLogger.Log("MainWindow_Loaded handler returning");
    }

    private void RestoreMicPassthroughState()
    {
        MicVolumeSlider.Value = Math.Clamp(_settings.MicVolume, 0, 100);
        MicVolumeLabel.Text   = $"{(int)MicVolumeSlider.Value}%";

        if (_settings.MicPassthroughEnabled)
            MicPassthroughCheckBox.IsChecked = true; 
    }

    private void RestoreSelectedTab()
    {
        if (_settings.NavigationVersion < 1)
        {
            if (_settings.SelectedTabIndex == 1) _settings.SelectedTabIndex = 2;
            _settings.NavigationVersion = 1;
        }
        if (_settings.NavigationVersion < 2)
        {
            if (_settings.SelectedTabIndex == 2) _settings.SelectedTabIndex = 3;
            _settings.NavigationVersion = 2;
        }
        if (_settings.SelectedTabIndex >= 0 && _settings.SelectedTabIndex < MainTabControl.Items.Count)
            MainTabControl.SelectedIndex = _settings.SelectedTabIndex;
    }

    private void MainTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MainTabControl.SelectedIndex < 0)
            return;

        if (e.Source != MainTabControl || !IsLoaded) return;
        if (SoundEditorTab.IsSelected) EnsureSoundEditor();
        else _soundEditor?.StopPlayback();
        if (SoundEditorTab.IsSelected) StopRecordingPreview();
        _settings.SelectedTabIndex = MainTabControl.SelectedIndex;
        SaveSettings();
    }

    
    
    

    
    
    private void LoadLibrary()
    {
        _decks      = DeckService.Load(_settings);
        _activeDeck = _decks.Find(d => d.Id == _settings.ActiveDeckId) ?? _decks[0];

        
        if (_library.Count == 0)
            SeedDefaultSounds();

        bool hotkeysMigrated = MigrateDefaultHotkeys();

        
        foreach (var item in _library.ToList())
        {
            if (!File.Exists(item.FilePath))
            {
                Debug.WriteLine($"[Library] Missing file: {item.FilePath}");
                continue;
            }

            try
            {
                _cachedSounds[item.Id] = new CachedSound(item.FilePath);
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Library", $"Could not load '{item.DisplayName}'", ex);
                Debug.WriteLine($"[Library] Could not load '{item.DisplayName}': {ex.Message}");
            }
        }

        if (hotkeysMigrated)
            TrySaveDecks();

        RebuildDeckBar();
        RefreshCategoryFilter();
        FilterSoundsPanel();
        ApplyLibraryViewButtons();
        ApplySortBoxSelection();
        RefreshStopAllHotkeyDisplay();

        int loaded = _cachedSounds.Count;
        StatusText.Text = loaded > 0
            ? $"Library: {loaded} sound(s) loaded"
            : "Library empty — click '+ Add Sound'";
    }

    
    
    
    
    
    
    
    private HotkeyRegistrationResult ReregisterAllHotkeysAndReport(string context)
    {
        int soundCount = _library.Count(x => x.Hotkey is not null);
        Debug.WriteLine($"[Hotkeys:{context}] Starting — {soundCount} sound hotkey(s), " +
                        $"Stop All: {_settings.StopAllHotkey?.DisplayText ?? "none"}, " +
                        $"IR Clip: {_settings.InstantReplayClipHotkey?.DisplayText ?? "none"}, " +
                        $"IR Toggle: {_settings.InstantReplayToggleHotkey?.DisplayText ?? "none"}");

        if (_hotkeyService is null)
        {
            Debug.WriteLine($"[Hotkeys:{context}] HotkeyService is null — registration skipped.");
            StatusText.Text = "Warning: global hotkeys unavailable (window initialization failed).";
            return new HotkeyRegistrationResult();
        }

        var result = _hotkeyService.ReregisterAll(
            _library,
            _settings.StopAllHotkey,
            _settings.InstantReplayClipHotkey,
            _settings.InstantReplayToggleHotkey,
            _settings.SoundboardLockHotkey,
            _settings.SoundboardLocked,
            _settings.RandomSoundHotkey);

        int total = (_settings.SoundboardLockHotkey is not null ? 1 : 0)
            + (_settings.SoundboardLocked ? 0 : soundCount
                + (_settings.StopAllHotkey is not null ? 1 : 0)
                + (_settings.InstantReplayClipHotkey is not null ? 1 : 0)
                + (_settings.RandomSoundHotkey is not null ? 1 : 0)
                + (_settings.InstantReplayToggleHotkey is not null ? 1 : 0));
        int failed = result.FailedSoundIds.Count
            + (result.StopAllFailed ? 1 : 0)
            + (result.InstantReplayClipFailed ? 1 : 0)
            + (result.InstantReplayToggleFailed ? 1 : 0)
            + (result.RandomSoundFailed ? 1 : 0)
            + (result.SoundboardLockFailed ? 1 : 0);
        Debug.WriteLine($"[Hotkeys:{context}] Registered {total - failed}/{total}, {failed} failed.");

        foreach (var failId in result.FailedSoundIds)
        {
            var name = _library.FirstOrDefault(x => x.Id == failId)?.DisplayName ?? failId.ToString("B");
            Debug.WriteLine($"[Hotkeys:{context}] FAILED sound \"{name}\" — Win32 RegisterHotKey returned false");
        }
        if (result.StopAllFailed)
            Debug.WriteLine($"[Hotkeys:{context}] FAILED Stop All hotkey — Win32 RegisterHotKey returned false");
        if (result.InstantReplayClipFailed)
            Debug.WriteLine($"[Hotkeys:{context}] FAILED Instant Replay clip hotkey");
        if (result.InstantReplayToggleFailed)
            Debug.WriteLine($"[Hotkeys:{context}] FAILED Instant Replay toggle hotkey");

        if (failed > 0)
        {
            var problems = new List<string>();
            if (result.SoundboardLockFailed) problems.Add("Soundboard lock shortcut");
            if (result.RandomSoundFailed) problems.Add("Random sound shortcut");
            if (result.FailedSoundIds.Count > 0)
                problems.Add($"{result.FailedSoundIds.Count} sound hotkey(s)");
            if (result.StopAllFailed)
                problems.Add("Stop All hotkey");
            if (result.InstantReplayClipFailed)
                problems.Add("Instant Replay clip hotkey");
            if (result.InstantReplayToggleFailed)
                problems.Add("Instant Replay toggle hotkey");
            StatusText.Text = $"Ready — could not register: {string.Join(", ", problems)}";
        }

        return result;
    }

    
    
    
    private bool MigrateDefaultHotkeys()
    {
        bool changed = false;

        for (int i = 0; i < _library.Count; i++)
        {
            var item = _library[i];
            if (item.HotkeyInitialized)
                continue;

            if (i < 4 && item.Hotkey is null)
                item.Hotkey = CreateDefaultHotkey(i);

            item.HotkeyInitialized = true;
            changed = true;
        }

        return changed;
    }

    private static HotkeyBinding CreateDefaultHotkey(int slotIndex)
    {
        uint vk = (uint)(0x31 + slotIndex); 
        return new HotkeyBinding
        {
            Modifiers   = (uint)(ModifierKeys.Control | ModifierKeys.Alt),
            Key         = vk,
            DisplayText = $"Ctrl+Alt+{slotIndex + 1}"
        };
    }

    
    private void SeedDefaultSounds()
    {
        var builtinDir = Path.Combine(AppContext.BaseDirectory, "Sounds");
        if (!Directory.Exists(builtinDir))
            return;

        var samples = new string[] { "sound1.mp3", "sound2.mp3", "sound3.mp3", "sound4.mp3" };
        foreach (var name in samples)
        {
            var src = Path.Combine(builtinDir, name);
            if (!File.Exists(src))
                continue;

            try
            {
                var dest = SoundLibraryService.ImportFile(src);
                _library.Add(new SoundItem
                {
                    DisplayName = Path.GetFileNameWithoutExtension(name),
                    FilePath    = dest,
                    Category    = "General",
                    Volume      = 1.0f,
                    CreatedAt   = DateTime.UtcNow
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Seed] Failed to import {name}: {ex.Message}");
            }
        }

        if (_library.Count > 0)
            TrySaveDecks();
    }

    

    private void RebuildDeckBar()
    {
        DeckChipsPanel.Children.Clear();

        foreach (var deck in _decks)
        {
            var capturedDeck = deck;
            var chip = new UiButton
            {
                Content    = deck.Name,
                Appearance = deck.Id == _activeDeck.Id
                    ? ControlAppearance.Primary
                    : ControlAppearance.Secondary,
                Margin  = new Thickness(0, 0, 4, 0),
                Padding = new Thickness(14, 4, 14, 4)
            };
            chip.Click += (_, _) => SwitchToDeck(capturedDeck);

            var renameItem = new MenuItem { Header = "Rename…" };
            renameItem.Click += (_, _) => RenameDeck(capturedDeck);

            var duplicateItem = new MenuItem { Header = "Duplicate" };
            duplicateItem.Click += (_, _) => DuplicateDeck(capturedDeck);

            var deleteItem = new MenuItem
            {
                Header     = "Delete",
                Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"]
            };
            deleteItem.Click += (_, _) => DeleteDeck(capturedDeck);

            var ctx = new ContextMenu();
            ctx.Items.Add(renameItem);
            ctx.Items.Add(duplicateItem);
            ctx.Items.Add(new Separator());
            ctx.Items.Add(deleteItem);
            chip.ContextMenu = ctx;

            DeckChipsPanel.Children.Add(chip);
        }
    }

    private void SwitchToDeck(Deck deck)
    {
        if (deck.Id == _activeDeck.Id) return;

        StopAllSounds();
        _cachedSounds.Clear();
        _processedSounds.Clear();
        _rowControls.Clear();

        _activeDeck            = deck;
        _settings.ActiveDeckId = deck.Id;
        SaveSettings();

        foreach (var item in _library.ToList())
        {
            if (!File.Exists(item.FilePath)) continue;
            try   { _cachedSounds[item.Id] = new CachedSound(item.FilePath); }
            catch (Exception ex)
            {
                AppLogger.Warn("Library", $"Could not load '{item.DisplayName}' on deck switch", ex);
                Debug.WriteLine($"[Deck] Could not load '{item.DisplayName}': {ex.Message}");
            }
        }

        ReregisterAllHotkeysAndReport("deck-switch");
        RebuildDeckBar();
        RefreshCategoryFilter();
        FilterSoundsPanel();
        StatusText.Text = $"Switched to: {deck.Name}";
        ActiveDeckChanged?.Invoke(_activeDeck);
    }

    private void AddDeck_Click(object sender, RoutedEventArgs e)
    {
        var existingNames = _decks.Select(d => d.Name).ToList();
        var dlg           = new Dialogs.DeckNameDialog(this, "", existingNames);
        if (dlg.ShowDialog() != true) return;

        var newDeck = new Deck { Name = dlg.ResultName };
        _decks.Add(newDeck);
        TrySaveDecks();
        SwitchToDeck(newDeck);
    }

    private void RenameDeck(Deck deck)
    {
        var existingNames = _decks.Where(d => d.Id != deck.Id).Select(d => d.Name).ToList();
        var dlg           = new Dialogs.DeckNameDialog(this, deck.Name, existingNames);
        if (dlg.ShowDialog() != true) return;

        deck.Name = dlg.ResultName;
        TrySaveDecks();
        RebuildDeckBar();
        StatusText.Text = $"Deck renamed to: {deck.Name}";
        if (deck.Id == _activeDeck.Id)
            ActiveDeckChanged?.Invoke(_activeDeck);
    }

    private void DuplicateDeck(Deck source)
    {
        var existingNames = _decks.Select(d => d.Name).ToList();
        var finalName     = source.Name + " (copy)";
        int n = 2;
        while (existingNames.Any(x => string.Equals(x, finalName, StringComparison.OrdinalIgnoreCase)))
            finalName = $"{source.Name} (copy {n++})";

        var copy = new Deck
        {
            Name             = finalName,
            CustomCategories = source.CustomCategories.ToList(),
            Sounds           = source.Sounds.Select(s => new SoundItem
            {
                Id                = Guid.NewGuid(), 
                DisplayName       = s.DisplayName,
                FilePath          = s.FilePath,
                Category          = s.Category,
                Volume            = s.Volume,
                Hotkey            = s.Hotkey,
                HotkeyInitialized = s.HotkeyInitialized,
                IsFavorite        = s.IsFavorite,
                LastPlayedAt      = s.LastPlayedAt,
                TrimStartSeconds  = s.TrimStartSeconds,
                TrimEndSeconds    = s.TrimEndSeconds,
                FadeInSeconds     = s.FadeInSeconds,
                FadeOutSeconds    = s.FadeOutSeconds,
                PadColor          = s.PadColor,
                PlayMode          = s.PlayMode,
                MidiNote          = s.MidiNote,
                Tags              = s.Tags?.ToList(),
                Segments          = s.Segments?.ToList(),
                ReverseAudio      = s.ReverseAudio,
                NormalizeAudio    = s.NormalizeAudio,
                PlaybackSpeed     = s.PlaybackSpeed,
                Effects           = s.Effects is null ? null : new(s.Effects),
                CreatedAt         = DateTime.UtcNow
            }).ToList()
        };

        _decks.Add(copy);
        TrySaveDecks();
        SwitchToDeck(copy);
    }

    private void DeleteDeck(Deck deck)
    {
        if (_decks.Count <= 1)
        {
            MessageBox.Show("You cannot delete the last deck.", "Delete Deck",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var confirm = MessageBox.Show(
            $"Delete deck \"{deck.Name}\"?\n\nThis removes the deck from SoundPad. Audio files on disk are not deleted.",
            "Delete Deck", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        
        if (deck.Id == _activeDeck.Id)
            SwitchToDeck(_decks.First(d => d.Id != deck.Id));

        _decks.Remove(deck);
        TrySaveDecks();
        RebuildDeckBar();
        StatusText.Text = $"Deleted deck: {deck.Name}";
    }

    

    
    
    
    private void FilterSoundsPanel()
    {
        
        _dragReady    = false;
        _dragSourceId = Guid.Empty;
        _pendingPlayId = Guid.Empty;
        RemoveDropIndicator();

        var search   = SearchBox?.Text.Trim() ?? "";
        var category = CategoryFilter?.SelectedItem as string ?? "All";
        var tag      = TagFilter?.SelectedItem as string ?? "Any Tag";
        var sortKey  = (SortBox?.SelectedItem as ComboBoxItem)?.Tag as string ?? "Manual";

        _rowControls.Clear();
        SoundsPanel.Children.Clear();
        GridPanel.Children.Clear();

        bool isGrid = _settings.LibraryView == "Grid";

        
        IEnumerable<SoundItem> source = category == "Recent"
            ? _library.OrderByDescending(x => x.LastPlayedAt ?? DateTime.MinValue)
            : _library;

        
        var filtered = source.Where(item =>
        {
            bool matchSearch = string.IsNullOrEmpty(search)
                || item.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase)
                || (item.Category ?? string.Empty).Contains(search, StringComparison.OrdinalIgnoreCase)
                || (item.Tags?.Any(t => t.Contains(search, StringComparison.OrdinalIgnoreCase)) ?? false);

            bool matchCategory = category switch
            {
                "All"       => true,
                "Favorites" => item.IsFavorite,
                "Recent"    => item.LastPlayedAt.HasValue
                            && (DateTime.UtcNow - item.LastPlayedAt.Value).TotalDays <= 7,
                _           => item.Category == category
            };

            bool matchTag = tag == "Any Tag"
                || (item.Tags?.Contains(tag, StringComparer.OrdinalIgnoreCase) ?? false);

            return matchSearch && matchCategory && matchTag;
        });

        
        if (category != "Recent")
        {
            filtered = sortKey switch
            {
                "Name A-Z"  => filtered.OrderBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase),
                "Name Z-A"  => filtered.OrderByDescending(x => x.DisplayName, StringComparer.OrdinalIgnoreCase),
                "Newest"    => filtered.OrderByDescending(x => x.CreatedAt),
                "Oldest"    => filtered.OrderBy(x => x.CreatedAt),
                "Category"  => filtered.OrderBy(x => x.Category ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                                       .ThenBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase),
                "Favorites" => filtered.OrderByDescending(x => x.IsFavorite)
                                       .ThenBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase),
                _           => filtered 
            };
        }

        _visibleSounds = filtered.ToList();
        QueueLoudnessScan();
        foreach (var item in _visibleSounds)
        {
            if (isGrid)
                GridPanel.Children.Add(BuildPadCard(item));
            else
                SoundsPanel.Children.Add(BuildSoundRow(item));
        }

        foreach (var id in _activePlaybacks.Keys)
            UpdateRowState(id, active: true);

        int visibleCount = isGrid ? GridPanel.Children.Count : SoundsPanel.Children.Count;
        bool panelEmpty  = visibleCount == 0;
        EmptyLibraryText.Visibility = panelEmpty ? Visibility.Visible : Visibility.Collapsed;
        EmptyLibraryText.Text = _library.Count == 0
            ? "No sounds yet — click \"+ Add Sound\" to import an audio file."
            : category == "Favorites"
                ? "No favorites yet — click the star on a sound to mark it as a favorite."
                : category == "Recent"
                    ? "No sounds played in the last 7 days."
                    : "No sounds match your search or filter.";

        if (LibraryCountText is not null)
            LibraryCountText.Content = $"{visibleCount}";
    }

    
    
    private void RefreshCategoryFilter()
    {
        if (CategoryFilter is null) return;
        var current = CategoryFilter.SelectedItem as string ?? "All";

        CategoryFilter.SelectionChanged -= CategoryFilter_SelectionChanged;
        CategoryFilter.Items.Clear();
        CategoryFilter.Items.Add("All");
        CategoryFilter.Items.Add("Favorites");
        CategoryFilter.Items.Add("Recent");

        var virtualNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "All", "Favorites", "Recent" };

        foreach (var cat in _library
            .Select(x => string.IsNullOrWhiteSpace(x.Category) ? "General" : x.Category)
            .Concat(_activeDeck.CustomCategories.Where(c => !virtualNames.Contains(c)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase))
        {
            if (!CategoryFilter.Items.Contains(cat))
                CategoryFilter.Items.Add(cat);
        }

        CategoryFilter.SelectedItem = CategoryFilter.Items.Contains(current) ? current : "All";
        CategoryFilter.SelectionChanged += CategoryFilter_SelectionChanged;

        RefreshTagFilter();
    }

    
    
    private void RefreshTagFilter()
    {
        if (TagFilter is null) return;
        var current = TagFilter.SelectedItem as string ?? "Any Tag";

        TagFilter.SelectionChanged -= TagFilter_SelectionChanged;
        TagFilter.Items.Clear();
        TagFilter.Items.Add("Any Tag");

        var allTags = _library
            .SelectMany(x => x.Tags ?? Enumerable.Empty<string>())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(t => t, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var t in allTags)
            TagFilter.Items.Add(t);

        bool hasTags = allTags.Count > 0;
        TagFilter.Visibility = hasTags ? Visibility.Visible : Visibility.Collapsed;
        if (TagFilterColumn is not null)
            TagFilterColumn.Width = hasTags ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        if (TagFilterSpacerColumn is not null)
            TagFilterSpacerColumn.Width = hasTags ? new GridLength(8) : new GridLength(0);

        TagFilter.SelectedItem = TagFilter.Items.Contains(current) ? current : "Any Tag";
        TagFilter.SelectionChanged += TagFilter_SelectionChanged;
    }

    

    
    
    private static void AddRowColumns(Grid grid)
    {
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(95) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
    }

    
    
    private Border BuildSoundRow(SoundItem item)
    {
        var capturedItem = item;
        var categoryText = string.IsNullOrWhiteSpace(item.Category) ? "General" : item.Category;
        var accentBrush  = (Brush)Application.Current.Resources["SystemAccentColorPrimaryBrush"];

        var grid = new Grid();
        AddRowColumns(grid);

        
        var playStopBtn = new UiButton
        {
            Appearance          = ControlAppearance.Transparent,
            Padding             = new Thickness(8),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment   = VerticalAlignment.Center,
            Icon                = new UiSymbolIcon { Symbol = SymbolRegular.Play20 }
        };
        playStopBtn.PreviewMouseLeftButtonDown += (_, _) =>
        {
            if (capturedItem.PlayMode == PlayMode.Hold) TriggerSound(capturedItem);
        };
        playStopBtn.Click += (_, _) =>
        {
            if (capturedItem.PlayMode != PlayMode.Hold) TriggerSound(capturedItem);
        };
        Grid.SetColumn(playStopBtn, 0);
        grid.Children.Add(playStopBtn);

        
        var nameBlock = new TextBlock
        {
            Text              = item.DisplayName,
            ToolTip           = item.PlayMode == PlayMode.Once ? null : PlayModes.Label(item.PlayMode),
            Foreground        = (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"],
            FontSize          = 13,
            FontWeight        = FontWeights.SemiBold,
            TextTrimming      = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin            = new Thickness(4, 0, 8, 0)
        };
        Grid.SetColumn(nameBlock, 1);
        grid.Children.Add(nameBlock);

        
        var catBadge = new UiBadge
        {
            Content             = categoryText,
            Appearance          = ControlAppearance.Success,
            FontSize            = 9,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment   = VerticalAlignment.Center
        };
        Grid.SetColumn(catBadge, 2);
        grid.Children.Add(catBadge);

        
        var hotkeyContent = new TextBlock
        {
            Text         = item.Hotkey?.DisplayText ?? "No hotkey",
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth     = 118
        };
        var hotkeyBtn = new UiButton
        {
            Content                    = hotkeyContent,
            Appearance                 = ControlAppearance.Transparent,
            FontSize                   = 11,
            FontWeight                 = item.Hotkey is not null ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground                 = item.Hotkey is not null ? accentBrush : (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"],
            HorizontalAlignment        = HorizontalAlignment.Left,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding                    = new Thickness(8, 4, 8, 4),
            ToolTip                    = "Click to set or change this sound's hotkey"
        };
        hotkeyBtn.Click += (_, _) => OpenHotkeyCapture(capturedItem);
        Grid.SetColumn(hotkeyBtn, 3);
        grid.Children.Add(hotkeyBtn);

        
        int initPct = (int)Math.Round(item.Volume * 100);

        var volPct = new TextBlock
        {
            Text              = $"{initPct}%",
            Foreground        = (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"],
            FontSize          = 10,
            Width             = 34,
            TextAlignment     = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };

        var volSlider = new Slider
        {
            Minimum           = 0,
            Maximum           = 100,
            Value             = initPct,
            VerticalAlignment = VerticalAlignment.Center
        };
        volSlider.ValueChanged += (_, e) =>
        {
            int pct             = (int)Math.Round(e.NewValue);
            volPct.Text         = $"{pct}%";
            capturedItem.Volume = pct / 100f;
            ScheduleDeckSave();
        };

        var volRow = new DockPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        DockPanel.SetDock(volPct, Dock.Right);
        volRow.Children.Add(volPct);
        volRow.Children.Add(volSlider);
        Grid.SetColumn(volRow, 4);
        grid.Children.Add(volRow);

        
        var createdText = new TextBlock
        {
            Text              = item.CreatedAt.ToLocalTime().ToString("MMM d, yyyy"),
            FontSize          = 11,
            Foreground        = (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"],
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(createdText, 5);
        grid.Children.Add(createdText);

        
        var favBtn = new UiButton
        {
            Appearance = ControlAppearance.Transparent,
            Padding    = new Thickness(6),
            ToolTip    = item.IsFavorite ? "Remove from favorites" : "Add to favorites",
            Foreground = item.IsFavorite ? accentBrush : (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"],
            Icon       = new UiSymbolIcon { Symbol = item.IsFavorite ? SymbolRegular.Star16 : SymbolRegular.StarOff16 }
        };
        favBtn.Click += (_, _) =>
        {
            capturedItem.IsFavorite = !capturedItem.IsFavorite;
            TrySaveDecks();
            FilterSoundsPanel();
        };

        var editBtn = new UiButton
        {
            Appearance = ControlAppearance.Transparent,
            Padding    = new Thickness(6),
            Margin     = new Thickness(4, 0, 0, 0),
            ToolTip    = "Edit",
            Icon       = new UiSymbolIcon { Symbol = SymbolRegular.Edit16 }
        };
        editBtn.Click += (_, _) => EditSound(capturedItem);

        var removeBtn = new UiButton
        {
            Appearance = ControlAppearance.Transparent,
            Padding    = new Thickness(6),
            Margin     = new Thickness(4, 0, 0, 0),
            ToolTip    = "Remove",
            Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"],
            Icon       = new UiSymbolIcon { Symbol = SymbolRegular.Delete16 }
        };
        removeBtn.Click += (_, _) => RemoveSound(capturedItem);

        var actionsPanel = new StackPanel
        {
            Orientation         = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment   = VerticalAlignment.Center
        };
        actionsPanel.Children.Add(favBtn);
        actionsPanel.Children.Add(editBtn);
        actionsPanel.Children.Add(removeBtn);
        Grid.SetColumn(actionsPanel, 6);
        grid.Children.Add(actionsPanel);

        
        
        
        
        UIElement rowContent = grid;
        var rowPadding       = new Thickness(14, 8, 14, 8);
        if (item.PadColor is not null)
        {
            try
            {
                var stripeColor = (Color)ColorConverter.ConvertFromString(item.PadColor);
                var stripe      = new Border
                {
                    Width      = 4,
                    Background = new SolidColorBrush(stripeColor),
                    Margin     = new Thickness(0, 0, 10, 0)
                };
                grid.Margin = new Thickness(0, 8, 0, 8);
                var dp      = new DockPanel { LastChildFill = true };
                DockPanel.SetDock(stripe, Dock.Left);
                dp.Children.Add(stripe);
                dp.Children.Add(grid);
                rowContent = dp;
                rowPadding = new Thickness(0, 0, 14, 0);
            }
            catch { }
        }

        var row = new Border
        {
            Padding         = rowPadding,
            Background      = Brushes.Transparent,
            BorderBrush     = (Brush)Application.Current.Resources["CardBorderBrush"],
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child           = rowContent
        };
        var hoverBg = (Brush)Application.Current.Resources["ControlFillColorDefaultBrush"];
        row.MouseEnter += (_, _) => { if (!_activePlaybacks.ContainsKey(capturedItem.Id)) row.Background = hoverBg; };
        row.MouseLeave += (_, _) => { if (!_activePlaybacks.ContainsKey(capturedItem.Id)) row.Background = Brushes.Transparent; };

        
        
        row.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _dragReady = false;
            var src = e.OriginalSource as DependencyObject;
            while (src is not null && src != row)
            {
                if (src is System.Windows.Controls.Primitives.ButtonBase || src is Slider)
                    return;
                src = VisualTreeHelper.GetParent(src);
            }
            _dragSourceId   = capturedItem.Id;
            _dragStartPoint = e.GetPosition(SoundsPanel);
            _dragReady      = true;
        };

        row.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount != 2) return;
            if (capturedItem.PlayMode == PlayMode.Once) PlayLibraryItem(capturedItem);
            else TriggerSound(capturedItem);
        };

        
        Action<bool> setActive = active =>
        {
            if (active)
            {
                var accent = (Application.Current.Resources["SystemAccentColorPrimaryBrush"] as SolidColorBrush)?.Color ?? _fallbackAccent;
                row.Background = new SolidColorBrush(accent) { Opacity = 0.15 };
            }
            else
            {
                row.Background = Brushes.Transparent;
            }
            playStopBtn.Icon = new UiSymbolIcon { Symbol = active && PressStops(capturedItem) ? SymbolRegular.Stop20 : SymbolRegular.Play20 };
        };
        _rowControls[item.Id] = new RowControls(setActive);

        
        row.ContextMenu = BuildSoundContextMenu(capturedItem);

        return row;
    }

    

    private void ListViewButton_Click(object sender, RoutedEventArgs e) => SetLibraryView("List");
    private void GridViewButton_Click(object sender, RoutedEventArgs e) => SetLibraryView("Grid");

    private void GridSizeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var selected = (GridSizeCombo.SelectedItem as ComboBoxItem)?.Content as string ?? "Medium";
        if (_settings.GridPadSize == selected) return;
        _settings.GridPadSize = selected;
        SaveSettings();
        FilterSoundsPanel();
    }

    private void GridCompactButton_Click(object sender, RoutedEventArgs e)
    {
        _settings.GridCompact        = !_settings.GridCompact;
        GridCompactButton.Appearance = _settings.GridCompact
            ? ControlAppearance.Primary
            : ControlAppearance.Secondary;
        SaveSettings();
        FilterSoundsPanel();
    }

    private void SetLibraryView(string view)
    {
        if (_settings.LibraryView == view) return;
        _settings.LibraryView = view;
        SaveSettings();
        ApplyLibraryViewButtons();
        FilterSoundsPanel();
    }

    private void ApplyLibraryViewButtons()
    {
        bool isGrid       = _settings.LibraryView == "Grid";
        var  gridVis      = isGrid ? Visibility.Visible : Visibility.Collapsed;

        if (ListViewButton is not null)
            ListViewButton.Appearance = isGrid ? ControlAppearance.Secondary : ControlAppearance.Primary;
        if (GridViewButton is not null)
            GridViewButton.Appearance = isGrid ? ControlAppearance.Primary : ControlAppearance.Secondary;
        if (ColumnHeaderBorder is not null)
            ColumnHeaderBorder.Visibility = isGrid ? Visibility.Collapsed : Visibility.Visible;
        if (SoundsAreaBorder is not null)
        {
            SoundsAreaBorder.CornerRadius    = isGrid ? new CornerRadius(6) : new CornerRadius(0, 0, 6, 6);
            SoundsAreaBorder.BorderThickness = isGrid ? new Thickness(1) : new Thickness(1, 0, 1, 1);
        }
        if (GridSizeCombo is not null)
        {
            GridSizeCombo.Visibility = gridVis;
            if (isGrid) SyncGridSizeCombo();
        }
        if (GridCompactButton is not null)
        {
            GridCompactButton.Visibility = gridVis;
            GridCompactButton.Appearance = _settings.GridCompact
                ? ControlAppearance.Primary
                : ControlAppearance.Secondary;
        }
    }

    private void ApplySortBoxSelection()
    {
        if (SortBox is null) return;
        SortBox.SelectionChanged -= SortBox_SelectionChanged;
        foreach (ComboBoxItem item in SortBox.Items)
        {
            if ((item.Tag as string) == _settings.LibrarySortOrder)
            {
                SortBox.SelectedItem = item;
                break;
            }
        }
        SortBox.SelectionChanged += SortBox_SelectionChanged;
    }

    private void SyncGridSizeCombo()
    {
        GridSizeCombo.SelectionChanged -= GridSizeCombo_SelectionChanged;
        GridSizeCombo.SelectedIndex     = _settings.GridPadSize switch
        {
            "Small" => 0,
            "Large" => 2,
            _       => 1,
        };
        GridSizeCombo.SelectionChanged += GridSizeCombo_SelectionChanged;
    }

    internal static Brush GetPadBackground(string? padColor)
    {
        if (padColor is not null)
        {
            try
            {
                var color = (Color)ColorConverter.ConvertFromString(padColor);
                return new SolidColorBrush(color) { Opacity = 0.75 };
            }
            catch { }
        }
        return (Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"];
    }

    private (int Width, int Height) GetPadDimensions() => _settings.GridPadSize switch
    {
        "Small" => (120, 100),
        "Large" => (210, 170),
        _       => (160, 130),
    };

    
    

    private void SoundsPanel_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragReady || e.LeftButton != MouseButtonState.Pressed || _dragSourceId == Guid.Empty) return;
        var pos  = Mouse.GetPosition(SoundsPanel);
        var diff = pos - _dragStartPoint;
        if (Math.Abs(diff.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(diff.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        _dragReady    = false;
        var dragId    = _dragSourceId;
        _dragSourceId = Guid.Empty;

        if (!CanReorder(out var blocked)) { StatusText.Text = blocked; return; }

        try
        {
            DragDrop.DoDragDrop(SoundsPanel, new DataObject(InternalReorderFormat, dragId.ToString()), DragDropEffects.Move);
        }
        finally
        {
            StopDragAutoScroll();
            RemoveDropIndicator();
        }
    }

    private void GridPanel_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragReady || e.LeftButton != MouseButtonState.Pressed || _dragSourceId == Guid.Empty) return;
        var pos  = Mouse.GetPosition(GridPanel);
        var diff = pos - _dragStartPoint;
        if (Math.Abs(diff.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(diff.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        _dragReady     = false;
        _pendingPlayId = Guid.Empty; 
        var dragId     = _dragSourceId;
        _dragSourceId  = Guid.Empty;

        if (!CanReorder(out var blocked)) { StatusText.Text = blocked; return; }

        try
        {
            DragDrop.DoDragDrop(GridPanel, new DataObject(InternalReorderFormat, dragId.ToString()), DragDropEffects.Move);
        }
        finally
        {
            StopDragAutoScroll();
            RemoveDropIndicator();
        }
    }

    

    private static bool IsInternalReorder(IDataObject data)
        => data.GetDataPresent(InternalReorderFormat);

    private bool CanReorder(out string reason)
    {
        var cat     = CategoryFilter?.SelectedItem as string ?? "All";
        var search  = SearchBox?.Text.Trim() ?? "";
        var tag     = TagFilter?.SelectedItem as string ?? "Any Tag";
        var sortKey = (SortBox?.SelectedItem as ComboBoxItem)?.Tag as string ?? "Manual";
        if (cat != "All" || !string.IsNullOrEmpty(search) || tag != "Any Tag" || sortKey != "Manual")
        {
            reason = "Reorder is only available in All view with no filters and Manual sort order.";
            return false;
        }
        reason = "";
        return true;
    }

    private void EnsureDropIndicator(bool isGrid)
    {
        bool isCurrentlyGrid = _dropIndicator?.Tag is "Grid";
        if (_dropIndicator is not null && isCurrentlyGrid == isGrid) return;

        
        if (_dropIndicator is not null)
        {
            foreach (var p in new Panel[] { SoundsPanel, GridPanel })
                if (p.Children.Contains(_dropIndicator))
                    p.Children.Remove(_dropIndicator);
            _dropIndicatorIndex = -1;
        }

        var accentBrush = (Brush)Application.Current.Resources["SystemAccentColorPrimaryBrush"];

        if (isGrid)
        {
            var (w, h)     = GetPadDimensions();
            var accentColor = (accentBrush as SolidColorBrush)?.Color ?? _fallbackAccent;
            _dropIndicator = new Border
            {
                Tag             = "Grid",
                Width           = w,
                Height          = h,
                Margin          = new Thickness(4),
                CornerRadius    = new CornerRadius(8),
                BorderBrush     = accentBrush,
                BorderThickness = new Thickness(2),
                Background      = new SolidColorBrush(accentColor) { Opacity = 0.12 },
            };
        }
        else
        {
            _dropIndicator = new Border
            {
                Tag        = "List",
                Height     = 2,
                Background = accentBrush,
                Margin     = new Thickness(0),
            };
        }
    }

    private void RemoveDropIndicator()
    {
        if (_dropIndicator is null) return;
        foreach (var p in new Panel[] { SoundsPanel, GridPanel })
            if (p.Children.Contains(_dropIndicator))
                p.Children.Remove(_dropIndicator);
        _dropIndicatorIndex = -1;
    }

    private void UpdateDropIndicator(DragEventArgs e, Panel panel)
        => UpdateDropIndicator(e.GetPosition(panel), panel);

    private void UpdateDropIndicator(Point mousePos, Panel panel)
    {
        bool isGrid  = panel is WrapPanel;
        EnsureDropIndicator(isGrid);

        int newIndex = isGrid ? GetGridDropIndex(mousePos) : GetListDropIndex(mousePos);

        if (_dropIndicatorIndex == newIndex) return; 

        if (_dropIndicatorIndex >= 0 && panel.Children.Contains(_dropIndicator))
            panel.Children.Remove(_dropIndicator);

        int insertAt = Math.Clamp(newIndex, 0, panel.Children.Count);
        panel.Children.Insert(insertAt, _dropIndicator!);
        _dropIndicatorIndex = newIndex;
    }

    
    
    private int GetListDropIndex(Point mouseInPanel)
    {
        var real = SoundsPanel.Children.Cast<UIElement>()
            .Where(c => c != _dropIndicator)
            .OfType<FrameworkElement>()
            .ToList();

        for (int i = 0; i < real.Count; i++)
        {
            var bounds = real[i].TransformToAncestor(SoundsPanel)
                                 .TransformBounds(new Rect(real[i].RenderSize));
            if (mouseInPanel.Y < bounds.Top + bounds.Height / 2)
                return i;
        }
        return real.Count;
    }

    
    
    
    private int GetGridDropIndex(Point mouseInPanel)
    {
        var real = GridPanel.Children.Cast<UIElement>()
            .Where(c => c != _dropIndicator)
            .OfType<FrameworkElement>()
            .ToList();

        for (int i = 0; i < real.Count; i++)
        {
            var bounds = real[i].TransformToAncestor(GridPanel)
                                  .TransformBounds(new Rect(real[i].RenderSize));
            
            if (mouseInPanel.Y < bounds.Bottom &&
                mouseInPanel.X < bounds.Left + bounds.Width / 2)
                return i;
            
            if (mouseInPanel.Y < bounds.Top)
                return i;
        }
        return real.Count;
    }

    private void ExecuteReorder(DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(InternalReorderFormat)) return;
        if (!Guid.TryParse(e.Data.GetData(InternalReorderFormat) as string, out var draggedId)) return;

        int fromIndex = _library.FindIndex(x => x.Id == draggedId);
        if (fromIndex < 0) return; 

        bool isGrid      = _settings.LibraryView == "Grid";
        var  panel       = isGrid ? (Panel)GridPanel : SoundsPanel;
        var  mouseInPanel = e.GetPosition(panel);
        int  dropIndex   = isGrid ? GetGridDropIndex(mouseInPanel) : GetListDropIndex(mouseInPanel);

        
        int targetIndex = Math.Clamp(dropIndex, 0, _library.Count);
        int adjusted    = fromIndex < targetIndex ? targetIndex - 1 : targetIndex;
        if (fromIndex == adjusted) return; 

        var item = _library[fromIndex];
        _library.RemoveAt(fromIndex);
        _library.Insert(adjusted, item);

        TrySaveDecks();
        FilterSoundsPanel();
        StatusText.Text = $"Moved: {item.DisplayName}";
    }

    

    
    private void OpenMiniMode()
    {
        if (_miniWindow is null)
        {
            _miniWindow = new MiniWindow(this);
            _miniWindow.ApplySettings(_settings);
            _miniWindow.InitializeDeck(_activeDeck);
        }

        if (_miniWindow.IsVisible)
            _miniWindow.Activate();
        else
        {
            _miniWindow.Show();
            _miniWindow.Activate();
        }
    }

    private void MiniModeButton_Click(object sender, RoutedEventArgs e) => OpenMiniMode();

    
    internal bool IsActivePlayback(Guid soundId) => _activePlaybacks.ContainsKey(soundId);

    
    
    internal IReadOnlyList<Guid> GetActivePlaybackIds() => _activePlaybacks.Keys.ToList();

    
    internal void SaveMiniAlwaysOnTop(bool value)
    {
        _settings.MiniAlwaysOnTop = value;
        SaveSettings();
    }

    
    internal void SaveMiniPositionFrom(MiniWindow mini)
    {
        mini.SavePositionTo(_settings);
        SaveSettings();
    }

    

    
    
    private void RestoreInstantReplaySettings()
    {
        
        PopulateInstantReplayCaptureDevices();
        PopulateInstantReplayMicDevices();

        
        InstantReplayMinutesCombo.SelectionChanged -= InstantReplayMinutesCombo_SelectionChanged;
        InstantReplayMinutesCombo.SelectedIndex     = Math.Clamp(_settings.InstantReplayMinutes - 1, 0, 4);
        InstantReplayMinutesCombo.SelectionChanged += InstantReplayMinutesCombo_SelectionChanged;

        
        InstantReplayIncludeMicCheckBox.Checked   -= InstantReplayIncludeMicCheckBox_Checked;
        InstantReplayIncludeMicCheckBox.Unchecked -= InstantReplayIncludeMicCheckBox_Unchecked;
        InstantReplayIncludeMicCheckBox.IsChecked  = _settings.InstantReplayIncludeMicrophone;
        InstantReplayIncludeMicCheckBox.Checked   += InstantReplayIncludeMicCheckBox_Checked;
        InstantReplayIncludeMicCheckBox.Unchecked += InstantReplayIncludeMicCheckBox_Unchecked;

        UpdateInstantReplayUI(running: false);
        RefreshInstantReplayHotkeyDisplay();

        
        if (_settings.InstantReplayEnabled)
            InstantReplaySwitch.IsChecked = true;
    }

    private void PopulateInstantReplayMicDevices()
    {
        if (InstantReplayMicDeviceCombo is null) return;
        try
        {
            var mics = MicDevice.GetAll();
            InstantReplayMicDeviceCombo.SelectionChanged -= InstantReplayMicDeviceCombo_SelectionChanged;
            InstantReplayMicDeviceCombo.ItemsSource = mics;

            if (mics.Count > 0)
            {
                
                int idx = -1;
                if (!string.IsNullOrEmpty(_settings.InstantReplayMicDeviceName))
                    for (int i = 0; i < mics.Count; i++)
                        if (mics[i].Name == _settings.InstantReplayMicDeviceName) { idx = i; break; }
                if (idx < 0 && _settings.InstantReplayMicDeviceNumber.HasValue)
                    for (int i = 0; i < mics.Count; i++)
                        if (mics[i].Number == _settings.InstantReplayMicDeviceNumber.Value) { idx = i; break; }
                InstantReplayMicDeviceCombo.SelectedIndex = idx >= 0 ? idx : 0;
            }

            InstantReplayMicDeviceCombo.SelectionChanged += InstantReplayMicDeviceCombo_SelectionChanged;
        }
        catch {  }
    }

    private void PopulateInstantReplayCaptureDevices()
    {
        
        
        bool wasPending = _irOperationPending;
        _irOperationPending = true;
        InstantReplayCaptureDeviceCombo.SelectionChanged -= InstantReplayCaptureDeviceCombo_SelectionChanged;
        try
        {
            var devices = IrCaptureDevice.GetAll();
            InstantReplayCaptureDeviceCombo.ItemsSource = devices;

            int idx = 0; 
            if (_settings.InstantReplayCaptureDeviceId is not null)
            {
                for (int i = 0; i < devices.Count; i++)
                {
                    if (devices[i].Id == _settings.InstantReplayCaptureDeviceId)
                    { idx = i; break; }
                }
            }
            InstantReplayCaptureDeviceCombo.SelectedIndex = idx;
        }
        finally
        {
            InstantReplayCaptureDeviceCombo.SelectionChanged += InstantReplayCaptureDeviceCombo_SelectionChanged;
            _irOperationPending = wasPending; 
        }
    }

    
    
    private void RevertInstantReplaySwitchToOff()
    {
        InstantReplaySwitch.Checked   -= InstantReplaySwitch_Checked;
        InstantReplaySwitch.Unchecked -= InstantReplaySwitch_Unchecked;
        InstantReplaySwitch.IsChecked  = false;
        InstantReplaySwitch.Checked   += InstantReplaySwitch_Checked;
        InstantReplaySwitch.Unchecked += InstantReplaySwitch_Unchecked;
    }

    
    
    
    private void UpdateInstantReplayUI(bool running)
    {
        if (InstantReplayStatusDot is not null)
            InstantReplayStatusDot.Background = running
                ? new SolidColorBrush(Color.FromRgb(0xD3, 0x2F, 0x2F))
                : new SolidColorBrush(Color.FromRgb(0x9E, 0x9E, 0x9E));

        if (InstantReplayStatusText is not null)
            InstantReplayStatusText.Text = running
                ? "Instant Replay: ON — capturing system audio"
                : "Instant Replay: OFF";

        if (InstantReplayRecPill is not null)
            InstantReplayRecPill.Visibility = running ? Visibility.Visible : Visibility.Collapsed;

        
        
        if (InstantReplaySwitch is not null)
        {
            InstantReplaySwitch.Checked   -= InstantReplaySwitch_Checked;
            InstantReplaySwitch.Unchecked -= InstantReplaySwitch_Unchecked;
            InstantReplaySwitch.IsChecked  = running;
            InstantReplaySwitch.Checked   += InstantReplaySwitch_Checked;
            InstantReplaySwitch.Unchecked += InstantReplaySwitch_Unchecked;
        }

        
        if (InstantReplayMinutesCombo is not null)
            InstantReplayMinutesCombo.IsEnabled = !running;
        if (InstantReplayCaptureDeviceCombo is not null)
            InstantReplayCaptureDeviceCombo.IsEnabled = !running;
        if (InstantReplayIncludeMicCheckBox is not null)
            InstantReplayIncludeMicCheckBox.IsEnabled = !running;
        if (InstantReplayMicDeviceCombo is not null)
            InstantReplayMicDeviceCombo.IsEnabled = !running;

        
        if (!running && InstantReplayMicSignalText is not null)
            InstantReplayMicSignalText.Text = "";

        
        if (InstantReplayLockedHint is not null)
            InstantReplayLockedHint.Visibility = running ? Visibility.Visible : Visibility.Collapsed;

        
        if (running)
        {
            if (_irSignalTimer is null)
            {
                _irSignalTimer       = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                _irSignalTimer.Tick += OnIrSignalTick;
            }
            _irSignalTimer.Start();
        }
        else
        {
            _irSignalTimer?.Stop();
            if (InstantReplaySignalText is not null)
                InstantReplaySignalText.Text = "";
        }
        UpdateRecordingControls();
    }

    
    private void OnIrSignalTick(object? sender, EventArgs e)
    {
        if (_instantReplay is null || !_instantReplay.IsRunning)
        {
            _irSignalTimer?.Stop();
            if (InstantReplaySignalText is not null) InstantReplaySignalText.Text = "";
            return;
        }

        if (InstantReplaySignalText is null) return;

        bool hasSignal = _instantReplay.IsReceivingAudio;
        InstantReplaySignalText.Text = hasSignal
            ? "Audio is coming through. Ready to capture your moment."
            : "Waiting for audio. Play something on your selected capture source.";
        InstantReplaySignalText.Foreground = (Brush)FindResource(hasSignal ? "ComicCyanBrush" : "TextFillColorSecondaryBrush");

        
        if (InstantReplayMicSignalText is not null)
        {
            if (!_settings.InstantReplayIncludeMicrophone)
            {
                InstantReplayMicSignalText.Text = "";
            }
            else if (_instantReplay.IsMicRunning)
            {
                if (_instantReplay.IsMicReceivingAudio)
                {
                    InstantReplayMicSignalText.Text       = "Mic: active";
                    InstantReplayMicSignalText.Foreground = new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50));
                }
                else
                {
                    InstantReplayMicSignalText.Text       = "Mic: no signal — speak into microphone or check device";
                    InstantReplayMicSignalText.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB3, 0x00));
                }
            }
            else
            {
                InstantReplayMicSignalText.Text       = "Mic: not started — mic capture failed (check Microphone device)";
                InstantReplayMicSignalText.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB3, 0x00));
            }
        }
    }

    private void RefreshInstantReplayHotkeyDisplay()
    {
        if (InstantReplayClipHotkeyText is not null)
            InstantReplayClipHotkeyText.Text = _settings.InstantReplayClipHotkey?.DisplayText ?? "No hotkey";
        if (ClearInstantReplayClipHotkeyButton is not null)
            ClearInstantReplayClipHotkeyButton.IsEnabled = _settings.InstantReplayClipHotkey is not null;

        if (InstantReplayToggleHotkeyText is not null)
            InstantReplayToggleHotkeyText.Text = _settings.InstantReplayToggleHotkey?.DisplayText ?? "No hotkey";
        if (ClearInstantReplayToggleHotkeyButton is not null)
            ClearInstantReplayToggleHotkeyButton.IsEnabled = _settings.InstantReplayToggleHotkey is not null;
    }

    

    private void InstantReplaySwitch_Checked(object sender, RoutedEventArgs e)   => EnableInstantReplay();
    private void InstantReplaySwitch_Unchecked(object sender, RoutedEventArgs e) => DisableInstantReplay();

    
    private void ToggleInstantReplay()
    {
        if (_instantReplay is null || !_instantReplay.IsRunning)
            EnableInstantReplay();
        else
            DisableInstantReplay();
    }

    private void EnableInstantReplay()
    {
        if (_irOperationPending) return;
        _instantReplay ??= new InstantReplayService(_settings.InstantReplayMinutes);
        try
        {
            _instantReplay.Start(_settings.InstantReplayCaptureDeviceId);

            
            bool micFailed = false;
            if (_settings.InstantReplayIncludeMicrophone
                && InstantReplayMicDeviceCombo?.SelectedItem is MicDevice irMic)
            {
                try
                {
                    _instantReplay.StartMic(irMic.Number, _settings.InstantReplayMicVolume);
                }
                catch (Exception micEx)
                {
                    
                    micFailed = true;
                    StatusText.Text = $"Instant Replay is ON — mic capture failed: {micEx.Message}";
                }
            }

            _settings.InstantReplayEnabled = true;
            SaveSettings();
            UpdateInstantReplayUI(running: true);
            if (!micFailed)
            {
                StatusText.Text = _instantReplay.FallbackWarning is { } w
                    ? $"Instant Replay is ON — Warning: {w}"
                    : $"Instant Replay is ON — {_instantReplay.CaptureDeviceName}  ·  {_instantReplay.CaptureFormatDesc}";
            }
        }
        catch (Exception ex)
        {
            
            var failedService = _instantReplay;
            _instantReplay = null;
            _settings.InstantReplayEnabled = false;
            SaveSettings();
            UpdateInstantReplayUI(running: false); 
            StatusText.Text = $"Instant Replay failed to start: {ex.Message}";
            if (failedService is not null)
                _ = Task.Run(() => failedService.Dispose());
        }
    }

    private void DisableInstantReplay()
    {
        
        
        
        
        var service = _instantReplay;
        _instantReplay = null;
        _settings.InstantReplayEnabled = false;
        SaveSettings();
        UpdateInstantReplayUI(running: false); 
        StatusText.Text = "Instant Replay is OFF.";
        if (service is not null)
            _ = Task.Run(() => service.Dispose());
    }

    
    
    
    

    private void InstantReplayMinutesCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_irOperationPending) return;
        int newMinutes = InstantReplayMinutesCombo.SelectedIndex + 1;
        if (_settings.InstantReplayMinutes == newMinutes) return;
        _settings.InstantReplayMinutes = newMinutes;
        SaveSettings();
    }

    private void InstantReplayCaptureDeviceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_irOperationPending) return;
        if (InstantReplayCaptureDeviceCombo.SelectedItem is not IrCaptureDevice device) return;
        string? newId = device.Id;
        if (_settings.InstantReplayCaptureDeviceId == newId) return;
        _settings.InstantReplayCaptureDeviceId = newId;
        UpdateRecordingControls();
        SaveSettings();
    }

    private void InstantReplayIncludeMicCheckBox_Checked(object sender, RoutedEventArgs e)
    {
        _settings.InstantReplayIncludeMicrophone = true;
        UpdateRecordingControls();
        SaveSettings();
    }

    private void InstantReplayIncludeMicCheckBox_Unchecked(object sender, RoutedEventArgs e)
    {
        _settings.InstantReplayIncludeMicrophone = false;
        UpdateRecordingControls();
        SaveSettings();
    }

    private void InstantReplayMicDeviceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_irOperationPending) return;
        if (InstantReplayMicDeviceCombo.SelectedItem is not MicDevice mic) return;
        _settings.InstantReplayMicDeviceName   = mic.Name;
        _settings.InstantReplayMicDeviceNumber = mic.Number;
        SaveSettings();
    }

    

    private void SaveInstantReplayClip_Click(object sender, RoutedEventArgs e) => SaveInstantReplayClip();

    
    
    private async void SaveInstantReplayClip()
    {
        var service = _instantReplay;
        if (service is null || !service.IsRunning)
        {
            StatusText.Text = "Enable Instant Replay in Recording first.";
            return;
        }
        int seconds = int.TryParse((ReplayClipLengthCombo.SelectedItem as ComboBoxItem)?.Tag as string, out var value) ? value : 30;
        await SaveCapturedRecordingAsync(service, "Replay", seconds, service.IsMicRunning);
    }

    private void SetInstantReplayClipHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (_hotkeyService is null)
        {
            MessageBox.Show("Hotkeys are not available in this session.", "Hotkeys",
                             MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var dlg = new HotkeyCaptureDialog(this, "Instant Replay: Save Clip", _settings.InstantReplayClipHotkey);
        if (dlg.ShowDialog() != true) return;

        if (dlg.WasCleared)
        {
            _settings.InstantReplayClipHotkey = null;
            ReregisterAllHotkeysAndReport("ir-clip-clear");
            SaveSettings();
            RefreshInstantReplayHotkeyDisplay();
            StatusText.Text = "Instant Replay clip hotkey cleared.";
            return;
        }

        var newBinding = dlg.ResultBinding;
        if (newBinding is null) return;

        var owner = FindHotkeyOwnerForIR(newBinding, excludeClip: true, excludeToggle: false);
        if (owner is not null)
        {
            MessageBox.Show(
                $"\"{newBinding.DisplayText}\" is already assigned to \"{owner}\".\n\nChoose a different combination.",
                "Hotkey already in use", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var previous = _settings.InstantReplayClipHotkey;
        _settings.InstantReplayClipHotkey = newBinding;

        var result = ReregisterAllHotkeysAndReport("ir-clip-set");
        if (result.InstantReplayClipFailed)
        {
            _settings.InstantReplayClipHotkey = previous;
            ReregisterAllHotkeysAndReport("ir-clip-set-rollback");
            MessageBox.Show(
                $"Windows could not register \"{newBinding.DisplayText}\".\n\n" +
                "It may already be used by another application. Choose a different combination.",
                "Hotkey unavailable", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SaveSettings();
        RefreshInstantReplayHotkeyDisplay();
        StatusText.Text = $"Instant Replay clip hotkey set: {newBinding.DisplayText}";
    }

    private void ClearInstantReplayClipHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (_settings.InstantReplayClipHotkey is null) return;
        _settings.InstantReplayClipHotkey = null;
        ReregisterAllHotkeysAndReport("ir-clip-clear");
        SaveSettings();
        RefreshInstantReplayHotkeyDisplay();
        StatusText.Text = "Instant Replay clip hotkey cleared.";
    }

    private void SetInstantReplayToggleHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (_hotkeyService is null)
        {
            MessageBox.Show("Hotkeys are not available in this session.", "Hotkeys",
                             MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var dlg = new HotkeyCaptureDialog(this, "Instant Replay: Toggle ON/OFF", _settings.InstantReplayToggleHotkey);
        if (dlg.ShowDialog() != true) return;

        if (dlg.WasCleared)
        {
            _settings.InstantReplayToggleHotkey = null;
            ReregisterAllHotkeysAndReport("ir-toggle-clear");
            SaveSettings();
            RefreshInstantReplayHotkeyDisplay();
            StatusText.Text = "Instant Replay toggle hotkey cleared.";
            return;
        }

        var newBinding = dlg.ResultBinding;
        if (newBinding is null) return;

        var owner = FindHotkeyOwnerForIR(newBinding, excludeClip: false, excludeToggle: true);
        if (owner is not null)
        {
            MessageBox.Show(
                $"\"{newBinding.DisplayText}\" is already assigned to \"{owner}\".\n\nChoose a different combination.",
                "Hotkey already in use", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var previous = _settings.InstantReplayToggleHotkey;
        _settings.InstantReplayToggleHotkey = newBinding;

        var result = ReregisterAllHotkeysAndReport("ir-toggle-set");
        if (result.InstantReplayToggleFailed)
        {
            _settings.InstantReplayToggleHotkey = previous;
            ReregisterAllHotkeysAndReport("ir-toggle-set-rollback");
            MessageBox.Show(
                $"Windows could not register \"{newBinding.DisplayText}\".\n\n" +
                "It may already be used by another application. Choose a different combination.",
                "Hotkey unavailable", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SaveSettings();
        RefreshInstantReplayHotkeyDisplay();
        StatusText.Text = $"Instant Replay toggle hotkey set: {newBinding.DisplayText}";
    }

    private void ClearInstantReplayToggleHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (_settings.InstantReplayToggleHotkey is null) return;
        _settings.InstantReplayToggleHotkey = null;
        ReregisterAllHotkeysAndReport("ir-toggle-clear");
        SaveSettings();
        RefreshInstantReplayHotkeyDisplay();
        StatusText.Text = "Instant Replay toggle hotkey cleared.";
    }

    private Border BuildPadCard(SoundItem item)
    {
        var capturedItem = item;
        var accentBrush  = (Brush)Application.Current.Resources["SystemAccentColorPrimaryBrush"];
        var categoryText = string.IsNullOrWhiteSpace(item.Category) ? "General" : item.Category;

        
        var (cardW, cardH) = GetPadDimensions();
        bool compact       = _settings.GridCompact;
        double nameFontSz  = _settings.GridPadSize switch
        {
            "Small" => compact ? 13.0 : 11.0,
            "Large" => compact ? 17.0 : 15.0,
            _       => compact ? 15.0 : 13.0,
        };

        
        var playingIndicator = new TextBlock
        {
            Text              = "▶",
            FontSize          = 10,
            Foreground        = accentBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility        = Visibility.Collapsed
        };

        
        var hotkeyBlock = new TextBlock
        {
            Text              = item.Hotkey?.DisplayText ?? "",
            FontSize          = 9,
            Foreground        = accentBrush,
            FontWeight        = FontWeights.SemiBold,
            TextTrimming      = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        var topRow = new DockPanel();
        DockPanel.SetDock(hotkeyBlock, Dock.Right);
        topRow.Children.Add(hotkeyBlock);
        if (!compact)
        {
            var favBlock = new TextBlock
            {
                Text              = "★",
                FontSize          = 11,
                Foreground        = item.IsFavorite
                    ? accentBrush
                    : (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"],
                VerticalAlignment = VerticalAlignment.Center
            };
            topRow.Children.Add(favBlock);
        }

        
        var nameBlock = new TextBlock
        {
            Text                = item.DisplayName,
            FontSize            = nameFontSz,
            FontWeight          = FontWeights.SemiBold,
            TextWrapping        = TextWrapping.Wrap,
            TextAlignment       = TextAlignment.Center,
            VerticalAlignment   = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Foreground          = (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"],
            Margin              = new Thickness(0, 4, 0, 4)
        };

        
        var bottomRow = new DockPanel();
        DockPanel.SetDock(playingIndicator, Dock.Right);
        bottomRow.Children.Add(playingIndicator);
        if (!compact)
        {
            var catBadge = new UiBadge
            {
                Content           = categoryText,
                Appearance        = ControlAppearance.Success,
                FontSize          = 9,
                VerticalAlignment = VerticalAlignment.Center
            };
            bottomRow.Children.Add(catBadge);
        }

        
        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(topRow,    0);
        Grid.SetRow(nameBlock, 1);
        Grid.SetRow(bottomRow, 2);
        layout.Children.Add(topRow);
        layout.Children.Add(nameBlock);
        layout.Children.Add(bottomRow);

        
        var card = new Border
        {
            Width           = cardW,
            Height          = cardH,
            Margin          = new Thickness(6, 6, 8, 8),
            CornerRadius    = new CornerRadius(8),
            Effect          = (System.Windows.Media.Effects.Effect)Application.Current.Resources["ComicShadow"],
            Padding         = new Thickness(10),
            Background      = GetPadBackground(item.PadColor),
            BorderBrush     = (Brush)Application.Current.Resources["CardBorderBrush"],
            BorderThickness = new Thickness(3),
            Cursor          = Cursors.Hand,
            Child           = layout
        };

        
        Action<bool> setActive = active =>
        {
            if (active)
            {
                var accent = (Application.Current.Resources["SystemAccentColorPrimaryBrush"] as SolidColorBrush)?.Color ?? _fallbackAccent;
                card.Background = new SolidColorBrush(accent) { Opacity = 0.30 };
                playingIndicator.Visibility = Visibility.Visible;
            }
            else
            {
                card.Background = GetPadBackground(capturedItem.PadColor);
                playingIndicator.Visibility = Visibility.Collapsed;
            }
        };
        _rowControls[item.Id] = new RowControls(setActive);

        
        
        
        card.MouseLeftButtonDown += (_, _) =>
        {
            _dragSourceId   = capturedItem.Id;
            _dragStartPoint = Mouse.GetPosition(GridPanel);
            _dragReady      = true;
            _pendingPlayId  = capturedItem.Id;
            if (capturedItem.PlayMode == PlayMode.Hold) TriggerSound(capturedItem);
        };
        card.MouseLeftButtonUp += (_, _) =>
        {
            if (_pendingPlayId != capturedItem.Id) return;
            _pendingPlayId = Guid.Empty;
            _dragReady     = false;
            if (capturedItem.PlayMode != PlayMode.Hold) TriggerSound(capturedItem);
        };

        
        card.MouseEnter += (_, _) => { if (!_activePlaybacks.ContainsKey(capturedItem.Id)) card.Opacity = 0.85; };
        card.MouseLeave += (_, _) =>
        {
            card.Opacity = 1.0;
            
            if (_pendingPlayId == capturedItem.Id) _pendingPlayId = Guid.Empty;
        };

        
        card.ContextMenu = BuildSoundContextMenu(capturedItem);

        return card;
    }

    private ContextMenu BuildSoundContextMenu(SoundItem item)
    {
        var editMenuItem = new MenuItem { Header = "Edit…" };
        editMenuItem.Click += (_, _) => EditSound(item);

        var favMenuItem = new MenuItem();
        favMenuItem.Click += (_, _) =>
        {
            item.IsFavorite = !item.IsFavorite;
            TrySaveDecks();
            FilterSoundsPanel();
        };

        var dupMenuItem = new MenuItem { Header = "Duplicate" };
        dupMenuItem.Click += (_, _) => DuplicateSound(item);

        var revealMenuItem = new MenuItem { Header = "Reveal in Folder" };
        revealMenuItem.Click += (_, _) => RevealInFolder(item);

        var exportMenuItem = new MenuItem { Header = "Export as MP3…" };
        exportMenuItem.Click += (_, _) => ExportSoundAsMp3(item);

        var removeMenuItem = new MenuItem
        {
            Header     = "Remove",
            Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"]
        };
        removeMenuItem.Click += (_, _) => RemoveSound(item);

        var mixMenuItem = new MenuItem { Header = "Create Mix…" };
        mixMenuItem.Click += (_, _) => OpenSoundComposer(item);

        var ctx = new ContextMenu();
        ctx.Items.Add(editMenuItem);
        ctx.Items.Add(favMenuItem);
        ctx.Items.Add(dupMenuItem);
        ctx.Items.Add(BuildPlayModeMenu(item));
        ctx.Items.Add(BuildMidiMenu(item));
        ctx.Items.Add(mixMenuItem);
        var colorMenuItem = new MenuItem { Header = "Color…" };
        colorMenuItem.Click += (_, _) => OpenColorPicker(item);
        ctx.Items.Add(colorMenuItem);
        ctx.Items.Add(revealMenuItem);
        ctx.Items.Add(exportMenuItem);
        ctx.Items.Add(new Separator());
        ctx.Items.Add(removeMenuItem);
        ctx.Opened += (_, _) =>
        {
            favMenuItem.Header       = item.IsFavorite ? "Unfavorite" : "Favorite";
            exportMenuItem.IsEnabled = !_exportInProgress.Contains(item.Id);
        };
        return ctx;
    }

    private void OpenColorPicker(SoundItem item)
    {
        var dlg = new Dialogs.ColorPickerDialog(this, item.PadColor);
        if (dlg.ShowDialog() != true) return;
        item.PadColor = dlg.ResultColor;
        TrySaveDecks();
        FilterSoundsPanel();
        StatusText.Text = $"Updated color for {item.DisplayName}";
    }



    

    private void ExportSoundAsMp3(SoundItem item)
    {
        if (_exportInProgress.Contains(item.Id))
        {
            StatusText.Text = $"Export already in progress for: {item.DisplayName}";
            return;
        }

        if (!_cachedSounds.TryGetValue(item.Id, out var sound))
        {
            StatusText.Text = $"Cannot export: {item.DisplayName} is not loaded.";
            return;
        }

        string safeName = SanitizeFileName(item.DisplayName);
        if (string.IsNullOrWhiteSpace(safeName))
            safeName = "SoundPad Export";

        var dlg = new SaveFileDialog
        {
            Title           = "Export as MP3",
            FileName        = safeName,
            DefaultExt      = ".mp3",
            Filter          = "MP3 Audio (*.mp3)|*.mp3",
            AddExtension    = true,
            OverwritePrompt = true,
        };

        if (dlg.ShowDialog() != true)
            return;

        string finalPath = dlg.FileName;
        string dir       = Path.GetDirectoryName(finalPath) ?? Path.GetTempPath();
        string tempPath  = Path.Combine(dir,
            $"{Path.GetFileNameWithoutExtension(finalPath)}.tmp-export-{Guid.NewGuid():N}.mp3");

        
        var    segments   = GetSegments(sound, item);
        var (_, _, fadeInS, fadeOutS) = GetTrimFadeParams(sound, item);
        float  gain       = ConvertUiVolumeToGain(item.Volume);
        bool   hasEffects = EffectProcessor.HasEffects(item);
        var effects = AudioEffectCatalog.FromItem(item);
        _processedSounds.TryGetValue(item.Id, out var cachedProcessed);

        _exportInProgress.Add(item.Id);
        StatusText.Text = "Exporting MP3…";

        _ = Task.Run(() =>
        {
            bool tempCreated = false;
            try
            {
                CachedSound          soundToExport = sound;
                List<(int S, int E)> exportSegs    = segments;

                if (hasEffects)
                {
                    var proc = cachedProcessed
                        ?? new CachedSound(EffectProcessor.Render(sound, segments, effects));
                    soundToExport = proc;
                    exportSegs    = new List<(int S, int E)> { (0, proc.TotalSamples) };
                    if (cachedProcessed is null)
                        Dispatcher.InvokeAsync(() =>
                        {
                            if (!_processedSounds.ContainsKey(item.Id))
                                _processedSounds[item.Id] = proc;
                        });
                }

                
                var source = new CachedSoundSampleProvider(soundToExport, exportSegs, fadeInS, fadeOutS);
                ISampleProvider final = gain < 0.999f
                    ? new VolumeSampleProvider(source) { Volume = gain }
                    : source;

                
                var waveProvider = new SampleToWaveProvider16(final);

                
                MediaFoundationEncoder.EncodeToMp3(waveProvider, tempPath, desiredBitRate: 192_000);
                tempCreated = true;

                
                File.Move(tempPath, finalPath, overwrite: true);
                tempCreated = false;

                string fileName = Path.GetFileName(finalPath);
                Dispatcher.Invoke(() =>
                {
                    _exportInProgress.Remove(item.Id);
                    StatusText.Text = $"Exported MP3: {fileName}";
                });
            }
            catch (Exception ex)
            {
                if (tempCreated)
                {
                    try { File.Delete(tempPath); } catch { }
                }

                string msg = ex is System.Runtime.InteropServices.COMException comEx
                    ? $"MP3 encoder unavailable (0x{comEx.HResult:X8}) — install the Windows Media Feature Pack."
                    : $"Export failed: {ex.Message}";

                AppLogger.Error("Export", $"MP3 export failed: {item.DisplayName}", ex);
                Dispatcher.Invoke(() =>
                {
                    _exportInProgress.Remove(item.Id);
                    StatusText.Text = msg;
                });
            }
        });
    }

    private static string SanitizeFileName(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        return string.Concat(name.Select(c => Array.IndexOf(invalid, c) >= 0 ? '_' : c)).Trim();
    }

    

    private void AddSound_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title  = "Select an audio file",
            Filter = "Audio Files|*.mp3;*.wav;*.ogg;*.flac;*.aac;*.m4a|All Files|*.*"
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            var destPath = SoundLibraryService.ImportFile(dialog.FileName);
            var sound    = new CachedSound(destPath);
            var item     = new SoundItem
            {
                DisplayName = Path.GetFileNameWithoutExtension(dialog.FileName),
                FilePath    = destPath,
                Category    = "General",
                Volume      = 1.0f,
                CreatedAt   = DateTime.UtcNow
            };

            _cachedSounds[item.Id] = sound;
            _library.Add(item);
            TrySaveDecks();
            RefreshCategoryFilter();
            FilterSoundsPanel();
            StatusText.Text = $"Added: {item.DisplayName}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Add error: {ex.Message}";
        }
    }

    

    private void EditSound(SoundItem item)
    {
        if (!_cachedSounds.TryGetValue(item.Id, out var sound)) return;

        var categories = _library
            .Select(x => string.IsNullOrWhiteSpace(x.Category) ? "General" : x.Category)
            .Concat(_activeDeck.CustomCategories)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var takenHotkeys = _library
            .Where(x => x.Id != item.Id && x.Hotkey is not null)
            .Select(x => (x.Hotkey!.Modifiers, x.Hotkey.Key))
            .ToHashSet();
        if (_settings.StopAllHotkey is not null)
            takenHotkeys.Add((_settings.StopAllHotkey.Modifiers, _settings.StopAllHotkey.Key));

        if (_settings.SoundboardLockHotkey is { } lockBinding)
            takenHotkeys.Add((lockBinding.Modifiers, lockBinding.Key));
        if (_settings.RandomSoundHotkey is { } randomBinding)
            takenHotkeys.Add((randomBinding.Modifiers, randomBinding.Key));

        var dlg = new EditSoundDialog(this, item, sound, categories, takenHotkeys, _monitorEngine);
        if (dlg.ShowDialog() != true) return;

        item.DisplayName      = dlg.ResultName;
        item.Category         = dlg.ResultCategory;
        item.Tags             = dlg.ResultTags;
        item.Volume           = dlg.ResultVolume;
        item.TrimStartSeconds = dlg.ResultTrimStart;
        item.TrimEndSeconds   = dlg.ResultTrimEnd;
        item.FadeInSeconds    = dlg.ResultFadeIn;
        item.FadeOutSeconds   = dlg.ResultFadeOut;
        item.Segments         = dlg.ResultSegments;
        item.ReverseAudio     = dlg.ResultReverseAudio;
        item.NormalizeAudio   = dlg.ResultNormalizeAudio;
        item.PlaybackSpeed    = dlg.ResultPlaybackSpeed;
        item.Effects = dlg.ResultEffects;
        _processedSounds.Remove(item.Id);
        ForgetLoudness(item);
        if (item.PlayMode != dlg.ResultPlayMode)
        {
            StopSoundById(item.Id);
            item.PlayMode = dlg.ResultPlayMode;
            if (item.Hotkey is not null && !dlg.WasHotkeyChanged) ReregisterAllHotkeysAndReport("play-mode");
        }

        if (dlg.WasHotkeyChanged)
        {
            var previousHotkey = item.Hotkey;
            item.Hotkey = dlg.ResultHotkey;

            if (item.Hotkey is not null)
            {
                var result = ReregisterAllHotkeysAndReport("hotkey-edit");
                if (result.FailedSoundIds.Contains(item.Id))
                {
                    item.Hotkey = previousHotkey;
                    ReregisterAllHotkeysAndReport("hotkey-edit-rollback");
                    MessageBox.Show(
                        "Windows could not register the selected hotkey.\n\n" +
                        "It may be in use by another application. Choose a different combination.",
                        "Hotkey unavailable", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            else
            {
                ReregisterAllHotkeysAndReport("hotkey-clear");
            }
        }

        TrySaveDecks();
        RefreshCategoryFilter();
        FilterSoundsPanel();
        StatusText.Text = $"Updated: {item.DisplayName}";
    }

    

    private void RemoveSound(SoundItem item)
    {
        var dlg = new ConfirmRemoveDialog(this, item.DisplayName);
        if (dlg.ShowDialog() != true)
            return;

        var name = item.DisplayName;
        StopSoundById(item.Id);
        _cachedSounds.Remove(item.Id);
        _processedSounds.Remove(item.Id);
        _library.Remove(item);
        TrySaveDecks();
        RefreshCategoryFilter();
        FilterSoundsPanel();
        var fileMsg = TryDeleteSoundFileIfUnused(item);
        StatusText.Text = fileMsg is null
            ? $"Removed: {name}"
            : $"Removed: {name}. {fileMsg}";
    }

    private string? TryDeleteSoundFileIfUnused(SoundItem removedItem)
    {
        if (string.IsNullOrWhiteSpace(removedItem.FilePath))
            return null;

        string fullPath;
        try   { fullPath = Path.GetFullPath(removedItem.FilePath); }
        catch { return null; }

        
        string managedDir = Path.GetFullPath(AppPaths.SoundsDirectory);
        if (!managedDir.EndsWith(Path.DirectorySeparatorChar))
            managedDir += Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(managedDir, StringComparison.OrdinalIgnoreCase))
            return "External file was not deleted.";

        
        
        bool usedElsewhere = _decks
            .SelectMany(d => d.Sounds)
            .Any(s =>
            {
                if (string.IsNullOrWhiteSpace(s.FilePath)) return false;
                try   { return string.Equals(Path.GetFullPath(s.FilePath), fullPath, StringComparison.OrdinalIgnoreCase); }
                catch { return false; }
            });

        if (usedElsewhere)
            return "Audio file kept — also used by another sound.";
        if (_soundEditor?.UsesSourceFile(fullPath) == true)
            return "Audio file kept — used by your editor draft.";

        if (!File.Exists(fullPath))
            return "Audio file was already missing.";

        try
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(
                fullPath,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            return "Audio file deleted.";
        }
        catch (FileNotFoundException)
        {
            return "Audio file was already missing.";
        }
        catch (IOException ex)
        {
            return $"Audio file could not be deleted: {ex.Message}";
        }
        catch (UnauthorizedAccessException ex)
        {
            return $"Audio file could not be deleted: {ex.Message}";
        }
        catch (Exception ex)
        {
            return $"Audio file could not be deleted: {ex.Message}";
        }
    }

    

    private void DuplicateSound(SoundItem source)
    {
        if (!_cachedSounds.TryGetValue(source.Id, out var cachedSound)) return;

        var copy = new SoundItem
        {
            DisplayName      = source.DisplayName + " (copy)",
            FilePath         = source.FilePath,
            Category         = source.Category,
            Tags             = source.Tags?.ToList(),
            Volume           = source.Volume,
            PlayMode         = source.PlayMode,
            TrimStartSeconds = source.TrimStartSeconds,
            TrimEndSeconds   = source.TrimEndSeconds,
            FadeInSeconds    = source.FadeInSeconds,
            FadeOutSeconds   = source.FadeOutSeconds,
            PadColor         = source.PadColor,
            Segments         = source.Segments?.ToList(),
            ReverseAudio     = source.ReverseAudio,
            NormalizeAudio   = source.NormalizeAudio,
            PlaybackSpeed    = source.PlaybackSpeed,
            Effects = source.Effects is null ? null : new(source.Effects),
            CreatedAt        = DateTime.UtcNow
            
        };
        _cachedSounds[copy.Id] = cachedSound;
        _library.Add(copy);
        TrySaveDecks();
        RefreshCategoryFilter();
        FilterSoundsPanel();
        StatusText.Text = $"Duplicated: {copy.DisplayName}";
    }

    

    private static void RevealInFolder(SoundItem item)
    {
        if (!File.Exists(item.FilePath)) return;
        try { Process.Start("explorer.exe", $"/select,\"{item.FilePath}\""); }
        catch { }
    }

    

    private void CategoryManager_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Dialogs.CategoryManagerDialog(this, _library, _activeDeck.CustomCategories);
        if (dlg.ShowDialog() != true) return;

        if (dlg.SoundCategoryRemap.Count > 0)
        {
            foreach (var item in _library)
            {
                var cat = string.IsNullOrWhiteSpace(item.Category) ? "General" : item.Category;
                string resolved = cat;
                int guard = 0;
                while (dlg.SoundCategoryRemap.TryGetValue(resolved, out var next) && ++guard < 50)
                    resolved = next;
                if (!string.Equals(resolved, cat, StringComparison.OrdinalIgnoreCase))
                    item.Category = resolved;
            }
        }

        
        _activeDeck.CustomCategories = dlg.FinalCategories
            .Where(c => !_library.Any(s =>
                string.Equals(s.Category, c, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        TrySaveDecks();
        RefreshCategoryFilter();
        FilterSoundsPanel();
        StatusText.Text = "Categories updated.";
    }

    

    
    
    
    private string? FindHotkeyOwner(HotkeyBinding binding, Guid? excludeSoundId)
    {
        if (_settings.SoundboardLockHotkey is { } lockBinding && lockBinding.Key == binding.Key
            && (lockBinding.Modifiers & 0xF) == (binding.Modifiers & 0xF))
            return "Soundboard lock";
        if (SameHotkey(binding, _settings.RandomSoundHotkey))
            return "Random sound";

        var sound = _library.FirstOrDefault(x => (excludeSoundId is null || x.Id != excludeSoundId)
                        && x.Hotkey is not null
                        && x.Hotkey.Modifiers == binding.Modifiers && x.Hotkey.Key == binding.Key);
        if (sound is not null)
            return sound.DisplayName;

        if (_settings.StopAllHotkey is not null
            && _settings.StopAllHotkey.Modifiers == binding.Modifiers
            && _settings.StopAllHotkey.Key == binding.Key)
            return "Stop All Sounds";

        if (_settings.InstantReplayClipHotkey is not null
            && _settings.InstantReplayClipHotkey.Modifiers == binding.Modifiers
            && _settings.InstantReplayClipHotkey.Key == binding.Key)
            return "Instant Replay: Save Clip";

        if (_settings.InstantReplayToggleHotkey is not null
            && _settings.InstantReplayToggleHotkey.Modifiers == binding.Modifiers
            && _settings.InstantReplayToggleHotkey.Key == binding.Key)
            return "Instant Replay: Toggle ON/OFF";

        return null;
    }

    
    
    private string? FindHotkeyOwnerForIR(HotkeyBinding binding, bool excludeClip, bool excludeToggle)
    {
        if (_settings.SoundboardLockHotkey is { } lockBinding && lockBinding.Key == binding.Key
            && (lockBinding.Modifiers & 0xF) == (binding.Modifiers & 0xF))
            return "Soundboard lock";
        if (SameHotkey(binding, _settings.RandomSoundHotkey))
            return "Random sound";

        var sound = _library.FirstOrDefault(x => x.Hotkey is not null
                        && x.Hotkey.Modifiers == binding.Modifiers && x.Hotkey.Key == binding.Key);
        if (sound is not null) return sound.DisplayName;

        if (_settings.StopAllHotkey is not null
            && _settings.StopAllHotkey.Modifiers == binding.Modifiers
            && _settings.StopAllHotkey.Key == binding.Key)
            return "Stop All Sounds";

        if (!excludeClip && _settings.InstantReplayClipHotkey is not null
            && _settings.InstantReplayClipHotkey.Modifiers == binding.Modifiers
            && _settings.InstantReplayClipHotkey.Key == binding.Key)
            return "Instant Replay: Save Clip";

        if (!excludeToggle && _settings.InstantReplayToggleHotkey is not null
            && _settings.InstantReplayToggleHotkey.Modifiers == binding.Modifiers
            && _settings.InstantReplayToggleHotkey.Key == binding.Key)
            return "Instant Replay: Toggle ON/OFF";

        return null;
    }

    private void OpenHotkeyCapture(SoundItem item)
    {
        if (_hotkeyService is null)
        {
            MessageBox.Show("Hotkeys are not available in this session.", "Hotkeys",
                             MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var dlg = new HotkeyCaptureDialog(this, item.DisplayName, item.Hotkey);
        if (dlg.ShowDialog() != true)
            return; 

        if (dlg.WasCleared)
        {
            item.Hotkey = null;
            ReregisterAllHotkeysAndReport("hotkey-clear");
            TrySaveDecks();
            FilterSoundsPanel();
            StatusText.Text = $"Hotkey cleared: {item.DisplayName}";
            return;
        }

        var newBinding = dlg.ResultBinding;
        if (newBinding is null)
            return;

        var owner = FindHotkeyOwner(newBinding, item.Id);
        if (owner is not null)
        {
            MessageBox.Show(
                $"\"{newBinding.DisplayText}\" is already assigned to \"{owner}\".\n\n" +
                "Choose a different combination.",
                "Hotkey already in use", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var previousBinding = item.Hotkey;
        item.Hotkey = newBinding;

        var result = ReregisterAllHotkeysAndReport("hotkey-save");
        if (result.FailedSoundIds.Contains(item.Id))
        {
            
            item.Hotkey = previousBinding;
            ReregisterAllHotkeysAndReport("hotkey-save-rollback");
            MessageBox.Show(
                $"Windows could not register \"{newBinding.DisplayText}\".\n\n" +
                "It may already be used by another application or by Windows itself. " +
                "Choose a different combination.",
                "Hotkey unavailable", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        TrySaveDecks();
        FilterSoundsPanel();
        StatusText.Text = $"Hotkey set: {item.DisplayName} → {newBinding.DisplayText}";
    }

    

    private void RefreshStopAllHotkeyDisplay()
    {
        if (StopAllHotkeyText is null)
            return;

        StopAllHotkeyText.Text       = _settings.StopAllHotkey?.DisplayText ?? "No hotkey";
        ClearStopAllHotkeyButton.IsEnabled = _settings.StopAllHotkey is not null;
    }

    private void SetStopAllHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (_hotkeyService is null)
        {
            MessageBox.Show("Hotkeys are not available in this session.", "Hotkeys",
                             MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var dlg = new HotkeyCaptureDialog(this, "Stop All Sounds", _settings.StopAllHotkey);
        if (dlg.ShowDialog() != true)
            return; 

        if (dlg.WasCleared)
        {
            ClearStopAllHotkey_Click(sender, e);
            return;
        }

        var newBinding = dlg.ResultBinding;
        if (newBinding is null)
            return;

        var owner = FindHotkeyOwner(newBinding, null);
        if (owner is not null)
        {
            MessageBox.Show(
                $"\"{newBinding.DisplayText}\" is already assigned to \"{owner}\".\n\n" +
                "Choose a different combination.",
                "Hotkey already in use", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var previous = _settings.StopAllHotkey;
        _settings.StopAllHotkey = newBinding;

        var result = ReregisterAllHotkeysAndReport("stop-all-save");
        if (result.StopAllFailed)
        {
            
            _settings.StopAllHotkey = previous;
            ReregisterAllHotkeysAndReport("stop-all-save-rollback");
            MessageBox.Show(
                $"Windows could not register \"{newBinding.DisplayText}\".\n\n" +
                "It may already be used by another application or by Windows itself. " +
                "Choose a different combination.",
                "Hotkey unavailable", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        AppSettingsService.Save(_settings);
        RefreshStopAllHotkeyDisplay();
        StatusText.Text = $"Stop All hotkey set: {newBinding.DisplayText}";
    }

    private void ClearStopAllHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (_settings.StopAllHotkey is null)
            return;

        _settings.StopAllHotkey = null;
        ReregisterAllHotkeysAndReport("stop-all-clear");
        AppSettingsService.Save(_settings);
        RefreshStopAllHotkeyDisplay();
        StatusText.Text = "Stop All hotkey cleared";
    }

    

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        
        if (string.IsNullOrEmpty(SearchBox.Text))
        {
            _searchDebounceTimer?.Stop();
            FilterSoundsPanel();
            return;
        }

        if (_searchDebounceTimer is null)
        {
            _searchDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            _searchDebounceTimer.Tick += (_, _) =>
            {
                _searchDebounceTimer.Stop();
                FilterSoundsPanel();
            };
        }
        _searchDebounceTimer.Stop();
        _searchDebounceTimer.Start();
    }

    private void CategoryFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        bool isRecent = CategoryFilter?.SelectedItem as string == "Recent";
        if (SortBox is not null) SortBox.IsEnabled = !isRecent;
        FilterSoundsPanel();
    }

    private void TagFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        => FilterSoundsPanel();

    private void SortBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var sortKey = (SortBox?.SelectedItem as ComboBoxItem)?.Tag as string ?? "Manual";
        _settings.LibrarySortOrder = sortKey;
        SaveSettings();
        FilterSoundsPanel();
    }

    
    
    

    

    private void EnsurePlaybackMonitor()
    {
        if (_playbackMonitor is not null)
            return;

        _playbackMonitor = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _playbackMonitor.Tick += PlaybackMonitor_Tick;
        _playbackMonitor.Start();
    }

    private void PlaybackMonitor_Tick(object? sender, EventArgs e)
    {
        foreach (var playbacks in _activePlaybacks.Values)
            playbacks.RemoveAll(playback => playback.IsFinished);
        var finished = _activePlaybacks
            .Where(kv => kv.Value.Count == 0)
            .Select(kv => kv.Key)
            .ToList();

        foreach (var id in finished)
        {
            _activePlaybacks.Remove(id);
            UpdateRowState(id, active: false);
        }

        if (_nowPlaying is { IsFinished: true } || finished.Count > 0) OnPlaybackChanged();
        else
        {
            UpdatePushToTalk();
            TickNowPlaying();
        }

        if (_activePlaybacks.Count == 0 || AllPlaybacksPaused())
        {
            _playbackMonitor?.Stop();
            _playbackMonitor = null;
        }
    }

    internal static readonly Color _fallbackAccent = Color.FromRgb(255, 212, 90);

    private void UpdateRowState(Guid soundId, bool active)
    {
        if (_rowControls.TryGetValue(soundId, out var ctrl))
            ctrl.SetActive(active);
        PlaybackStateChanged?.Invoke(soundId, active);
    }

    internal void StopSoundById(Guid soundId)
    {
        CancelPendingPlay(soundId);
        if (!_activePlaybacks.TryGetValue(soundId, out var playbacks))
            return;

        foreach (var playback in playbacks)
        {
            if (playback.MonitorHandle is not null)
                _monitorEngine?.StopOne(playback.MonitorHandle.TopProvider);
            if (playback.VirtualHandle is not null)
                _virtualEngine?.StopOne(playback.VirtualHandle.TopProvider);
        }

        _activePlaybacks.Remove(soundId);
        UpdateRowState(soundId, active: false);
        OnPlaybackChanged();

        if (_activePlaybacks.Count == 0)
        {
            _playbackMonitor?.Stop();
            _playbackMonitor = null;
        }
    }

    private void ClearAllActivePlaybacks()
    {
        CancelAllPendingPlays();
        _soundEditor?.StopPlayback();
        StopRecordingPreview();
        _monitorEngine?.StopAll();
        _virtualEngine?.StopAll();

        var ids = _activePlaybacks.Keys.ToList();
        _activePlaybacks.Clear();
        foreach (var id in ids)
            UpdateRowState(id, active: false);
        OnPlaybackChanged();

        _playbackMonitor?.Stop();
        _playbackMonitor = null;
    }

    internal void PlayLibraryItem(SoundItem item)
    {
        if (!_cachedSounds.TryGetValue(item.Id, out var sound))
        {
            StatusText.Text = $"Not loaded: {item.DisplayName}";
            return;
        }

        item.LastPlayedAt = DateTime.UtcNow;
        TrySaveDecks();

        if (CategoryFilter?.SelectedItem as string == "Recent")
            FilterSoundsPanel();

        if (InterruptPreviousSounds)
        {
            _effectRenderEpoch++;
            ClearAllActivePlaybacks();
        }

        if (EffectProcessor.HasEffects(item))
            _ = PlayLibraryItemWithEffectsAsync(item, sound);
        else
            PlaySound(item.Id, sound, item);
    }

    private async Task PlayLibraryItemWithEffectsAsync(SoundItem item, CachedSound rawSound)
    {
        if (!_processedSounds.TryGetValue(item.Id, out var processed))
        {
            object? ticket = null;
            if (item.PlayMode != PlayMode.Once) _pendingPlays[item.Id] = ticket = new object();
            StatusText.Text = $"Rendering effects for {item.DisplayName}…";
            var    segments    = GetSegments(rawSound, item);
            var effects = AudioEffectCatalog.FromItem(item);
            int    renderEpoch = _effectRenderEpoch;
            try
            {
                var rendered = await Task.Run(() => EffectProcessor.Render(
                    rawSound, segments, effects));

                
                if (renderEpoch != _effectRenderEpoch) return;
                bool cancelled = ticket is not null
                    && !(_pendingPlays.TryGetValue(item.Id, out var pending) && ReferenceEquals(pending, ticket));
                if (ticket is not null && !cancelled) _pendingPlays.Remove(item.Id);
                if (rendered.Length == 0)
                {
                    StatusText.Text = $"Nothing to play: {item.DisplayName}";
                    return;
                }
                processed = new CachedSound(rendered);
                _processedSounds[item.Id] = processed;
                QueueLoudnessScan();
                if (cancelled) return;
            }
            catch (Exception ex)
            {
                CancelPendingPlay(item.Id);
                AppLogger.Error("Effects", $"Render failed: {item.DisplayName}", ex);
                StatusText.Text = $"Render failed: {item.DisplayName} — {ex.Message}";
                return;
            }
        }

        
        if (!_cachedSounds.ContainsKey(item.Id)) return;

        PlaySound(item.Id, rawSound, item, processedSound: processed);
    }

    
    
    
    
    
    
    
    private static float ConvertUiVolumeToGain(float uiVolume)
        => uiVolume * uiVolume;

    private void PlaySound(Guid soundId, CachedSound sound, SoundItem item,
        CachedSound? processedSound = null)
    {
        if (_monitorEngine is null && _virtualEngine is null)
        {
            StatusText.Text = "No output device selected.";
            return;
        }

        try
        {
            float volume = ConvertUiVolumeToGain(item.Volume) * LoudnessGain(item);
            var (_, _, fadeInS, fadeOutS) = GetTrimFadeParams(sound, item);

            CachedSound           soundToPlay;
            List<(int S, int E)>  segments;
            if (processedSound is not null)
            {
                soundToPlay = processedSound;
                segments    = new List<(int S, int E)> { (0, processedSound.TotalSamples) };
            }
            else
            {
                soundToPlay = sound;
                segments    = GetSegments(sound, item);
            }

            bool loop = item.PlayMode == PlayMode.Loop;
            bool hasTrimFadeCuts = loop || processedSound is not null
                || item.TrimStartSeconds.HasValue || item.TrimEndSeconds.HasValue
                || item.FadeInSeconds.HasValue || item.FadeOutSeconds.HasValue
                || (item.Segments is not null && item.Segments.Count > 0);

            PlaybackHandle? monitorHandle = hasTrimFadeCuts
                ? _monitorEngine?.Play(soundToPlay, volume, segments, fadeInS, fadeOutS, loop: loop)
                : _monitorEngine?.Play(soundToPlay, volume);

            var monitorDevice = MonitorComboBox.SelectedItem as AudioDevice;
            var virtualDevice = VirtualComboBox.SelectedItem as AudioDevice;

            bool sameDevice = _virtualEngine is not null
                           && AudioDevice.AreSameOutputDevice(monitorDevice, virtualDevice);

            PlaybackHandle? virtualHandle = sameDevice ? null
                : hasTrimFadeCuts
                    ? _virtualEngine?.Play(soundToPlay, volume, segments, fadeInS, fadeOutS, loop: loop)
                    : _virtualEngine?.Play(soundToPlay, volume);

            
            if (monitorHandle is not null || virtualHandle is not null)
            {
                if (!_activePlaybacks.TryGetValue(soundId, out var playbacks))
                    _activePlaybacks[soundId] = playbacks = [];
                playbacks.Add(_nowPlaying = new ActivePlayback
                {
                    SoundId       = soundId,
                    Name          = item.DisplayName,
                    MonitorHandle = monitorHandle,
                    VirtualHandle = virtualHandle,
                });
                UpdateRowState(soundId, active: true);
                EnsurePlaybackMonitor();
                OnPlaybackChanged();
            }

            StatusText.Text = sameDevice
                ? $"▶ {item.DisplayName}  (Virtual = Monitor, playing once)"
                : $"▶ {item.DisplayName}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Playback error: {ex.Message}";
        }
    }

    private static (int Start, int End, int FadeIn, int FadeOut) GetTrimFadeParams(
        CachedSound sound, SoundItem item)
    {
        int sr = sound.SampleRate * sound.Channels;
        int start    = item.TrimStartSeconds.HasValue ? (int)(item.TrimStartSeconds.Value * sr) : 0;
        int end      = item.TrimEndSeconds.HasValue   ? (int)(item.TrimEndSeconds.Value   * sr) : -1;
        int fadeIn   = item.FadeInSeconds.HasValue    ? (int)(item.FadeInSeconds.Value    * sr) : 0;
        int fadeOut  = item.FadeOutSeconds.HasValue   ? (int)(item.FadeOutSeconds.Value   * sr) : 0;
        return (start, end, fadeIn, fadeOut);
    }

    
    
    
    
    private static List<(int S, int E)> GetSegments(CachedSound sound, SoundItem item)
    {
        int sr          = sound.SampleRate * sound.Channels;
        int globalStart = item.TrimStartSeconds.HasValue
            ? Math.Clamp((int)(item.TrimStartSeconds.Value * sr), 0, sound.TotalSamples)
            : 0;
        int globalEnd   = item.TrimEndSeconds.HasValue
            ? Math.Clamp((int)(item.TrimEndSeconds.Value   * sr), globalStart, sound.TotalSamples)
            : sound.TotalSamples;

        if (item.Segments is null || item.Segments.Count == 0)
            return [(globalStart, globalEnd)];

        var result = item.Segments
            .Select(s => (
                S: Math.Clamp((int)(s.StartSeconds * sr), 0, sound.TotalSamples),
                E: Math.Clamp((int)(s.EndSeconds   * sr), 0, sound.TotalSamples)
            ))
            .Where(s => s.S < s.E)
            .ToList();

        return result.Count > 0 ? result : [(globalStart, globalEnd)];
    }

    

    private void StopButton_Click(object sender, RoutedEventArgs e) => StopAllSounds();

    
    
    
    internal void StopAllSounds()
    {
        _effectRenderEpoch++;
        ClearAllActivePlaybacks();
        StopVirtualTestTone();
        StatusText.Text = "Stopped";
    }

    
    
    

    private void PopulateDeviceLists()
    {
        try
        {
            var monitorDevices = AudioDevice.GetAll();
            int monitorIndex = FindDeviceIndex(monitorDevices, _settings.MonitorDeviceName, _settings.MonitorDeviceNumber,
                                                d => d.Name, d => d.Number);
            bool monitorMissing = monitorIndex < 0 && !string.IsNullOrEmpty(_settings.MonitorDeviceName);
            if (monitorIndex < 0)
                monitorIndex = 0;

            MonitorComboBox.SelectionChanged -= MonitorComboBox_SelectionChanged;
            MonitorComboBox.ItemsSource       = monitorDevices;
            MonitorComboBox.SelectedIndex     = monitorIndex;
            MonitorComboBox.SelectionChanged += MonitorComboBox_SelectionChanged;
            CreateMonitorEngine(monitorDevices[monitorIndex].Number);
            AppLogger.Info("Devices", $"Monitor: [{monitorDevices[monitorIndex].Number}] {monitorDevices[monitorIndex].Name}");

            var virtualDevices = AudioDevice.GetAllWithNone();
            int virtualIndex = FindDeviceIndex(virtualDevices, _settings.VirtualDeviceName, _settings.VirtualDeviceNumber,
                                                d => d.Name, d => d.Number);
            bool virtualMissing = virtualIndex < 0 && !string.IsNullOrEmpty(_settings.VirtualDeviceName);
            if (virtualIndex < 0)
                virtualIndex = 0;

            VirtualComboBox.SelectionChanged -= VirtualComboBox_SelectionChanged;
            VirtualComboBox.ItemsSource       = virtualDevices;
            VirtualComboBox.SelectedIndex     = virtualIndex;
            VirtualComboBox.SelectionChanged += VirtualComboBox_SelectionChanged;

            var selectedVirtual = virtualDevices[virtualIndex];
            if (!selectedVirtual.IsNone)
                CreateVirtualEngine(selectedVirtual.Number);
            AppLogger.Info("Devices", $"Virtual: [{selectedVirtual.Number}] {selectedVirtual.Name}");

            if (monitorMissing)
                StatusText.Text = $"Saved monitor device \"{_settings.MonitorDeviceName}\" not found — using default.";
            else if (virtualMissing)
                StatusText.Text = $"Saved virtual device \"{_settings.VirtualDeviceName}\" not found — using None.";
            else if (!selectedVirtual.IsNone && IsVirtualAudioRouterDevice(selectedVirtual.Name))
                StatusText.Text = $"Virtual: {selectedVirtual.Name} — set as Microphone input in Discord to route audio";

            RefreshRoutingWizard();
        }
        catch (Exception ex)
        {
            AppLogger.Error("Devices", "PopulateDeviceLists failed", ex);
            StatusText.Text = $"Device list error: {ex.Message}";
        }
    }

    private void MonitorComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MonitorComboBox.SelectedItem is not AudioDevice device)
            return;

        ClearAllActivePlaybacks();
        _monitorEngine?.Dispose();
        _monitorEngine = null;

        if (!device.IsNone)
        {
            CreateMonitorEngine(device.Number);
            if (_monitorEngine is not null)
                StatusText.Text = $"Monitor: {device.Name}";
        }

        _settings.MonitorDeviceName   = device.Name;
        _settings.MonitorDeviceNumber = device.Number;
        SaveSettings();
        RefreshRoutingWizard();
    }

    private void VirtualComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (VirtualComboBox.SelectedItem is not AudioDevice device)
            return;

        StopMicPassthrough();
        StopVirtualTestTone();

        ClearAllActivePlaybacks();
        _virtualEngine?.Dispose();
        _virtualEngine = null;

        _settings.VirtualDeviceName   = device.Name;
        _settings.VirtualDeviceNumber = device.Number;
        SaveSettings();

        if (device.IsNone)
        {
            StatusText.Text = "Virtual output: None";
            return;
        }

        CreateVirtualEngine(device.Number);

        if (_virtualEngine is not null)
        {
            StatusText.Text = IsVirtualAudioRouterDevice(device.Name)
                ? $"Virtual: {device.Name} — set as Microphone input in Discord to route audio"
                : $"Virtual: {device.Name}";
            if (MicPassthroughCheckBox.IsChecked == true)
                StartMicPassthrough();
        }

        RefreshRoutingWizard();
    }

    private void CreateMonitorEngine(int deviceNumber)
    {
        var (latency, buffers) = GetPresetParams();
        try
        {
            _monitorEngine = new AudioPlaybackEngine(_createOutput(deviceNumber, latency, buffers));
            _monitorEngine.OutputFailed += QueueDeviceRefresh;
            ApplyMasterVolumes();
        }
        catch (Exception ex)
        {
            _monitorEngine  = null;
            AppLogger.Error("Devices", $"CreateMonitorEngine failed (device #{deviceNumber})", ex);
            StatusText.Text = $"Monitor device error: {ex.Message}";
        }
    }

    private void CreateVirtualEngine(int deviceNumber)
    {
        var (latency, buffers) = GetPresetParams();
        try
        {
            _virtualEngine = new AudioPlaybackEngine(_createOutput(deviceNumber, latency, buffers));
            _virtualEngine.OutputFailed += QueueDeviceRefresh;
            ApplyMasterVolumes();
        }
        catch (Exception ex)
        {
            _virtualEngine  = null;
            AppLogger.Error("Devices", $"CreateVirtualEngine failed (device #{deviceNumber})", ex);
            StatusText.Text = $"Virtual device error: {ex.Message}";
        }
    }

    
    
    

    private (int desiredLatency, int numberOfBuffers) GetPresetParams() =>
        _settings.AudioPerformancePreset switch
        {
            "Stable"      => (300, 3),
            "Low Latency" => (60,  2),
            _             => (100, 2),  
        };

    private void UpdatePresetDescription(string preset)
    {
        if (PresetDescriptionText is null) return;
        PresetDescriptionText.Text = preset switch
        {
            "Stable"      => "300 ms buffer — most reliable, slight delay before sound starts.",
            "Low Latency" => "60 ms buffer — fastest response, may crackle on slow systems.",
            _             => "100 ms buffer — recommended for most systems.",
        };
    }

    private void RestoreAudioPerformancePreset()
    {
        PresetStableRadio.Checked      -= PresetRadio_Checked;
        PresetBalancedRadio.Checked    -= PresetRadio_Checked;
        PresetLowLatencyRadio.Checked  -= PresetRadio_Checked;

        PresetStableRadio.IsChecked     = _settings.AudioPerformancePreset == "Stable";
        PresetBalancedRadio.IsChecked   = _settings.AudioPerformancePreset == "Balanced";
        PresetLowLatencyRadio.IsChecked = _settings.AudioPerformancePreset == "Low Latency";

        if (!PresetStableRadio.IsChecked.GetValueOrDefault() &&
            !PresetBalancedRadio.IsChecked.GetValueOrDefault() &&
            !PresetLowLatencyRadio.IsChecked.GetValueOrDefault())
            PresetBalancedRadio.IsChecked = true;

        UpdatePresetDescription(_settings.AudioPerformancePreset);

        PresetStableRadio.Checked      += PresetRadio_Checked;
        PresetBalancedRadio.Checked    += PresetRadio_Checked;
        PresetLowLatencyRadio.Checked  += PresetRadio_Checked;
    }

    private void PresetRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.RadioButton rb) return;
        string newPreset = rb.Tag as string ?? "Balanced";
        ApplyAudioPerformancePreset(newPreset);
    }

    private void ApplyAudioPerformancePreset(string newPreset)
    {
        string previousPreset = _settings.AudioPerformancePreset;
        if (newPreset == previousPreset) return;

        
        bool micWasActive = _micPassthrough is not null;
        if (micWasActive) StopMicPassthrough();

        
        ClearAllActivePlaybacks();
        StopVirtualTestTone();

        
        _settings.AudioPerformancePreset = newPreset;
        UpdatePresetDescription(newPreset);

        
        int? monitorNum = (_monitorEngine is not null)
            ? (MonitorComboBox.SelectedItem as AudioDevice)?.Number
            : null;
        _monitorEngine?.StopAll();
        _monitorEngine?.Dispose();
        _monitorEngine = null;

        if (monitorNum.HasValue)
            CreateMonitorEngine(monitorNum.Value);

        
        int? virtualNum = (_virtualEngine is not null)
            ? (VirtualComboBox.SelectedItem as AudioDevice)?.Number
            : null;
        _virtualEngine?.StopAll();
        _virtualEngine?.Dispose();
        _virtualEngine = null;

        if (virtualNum.HasValue)
            CreateVirtualEngine(virtualNum.Value);

        
        bool monitorFailed = monitorNum.HasValue && _monitorEngine is null;
        bool virtualFailed = virtualNum.HasValue && _virtualEngine is null;

        if (monitorFailed || virtualFailed)
        {
            StatusText.Text = $"Preset '{newPreset}' failed — reverting to '{previousPreset}'.";
            _settings.AudioPerformancePreset = previousPreset;

            
            if (monitorNum.HasValue)
            {
                _monitorEngine?.Dispose();
                _monitorEngine = null;
                CreateMonitorEngine(monitorNum.Value);
            }
            if (virtualNum.HasValue)
            {
                _virtualEngine?.Dispose();
                _virtualEngine = null;
                CreateVirtualEngine(virtualNum.Value);
            }

            RestoreAudioPerformancePreset();
        }
        else
        {
            SaveSettings();
        }

        
        if (micWasActive && _virtualEngine is not null)
            StartMicPassthrough();
    }

    
    
    

    private void PopulateMicList()
    {
        try
        {
            var mics = MicDevice.GetAll();
            MicComboBox.SelectionChanged -= MicComboBox_SelectionChanged;
            MicComboBox.ItemsSource = mics;

            if (mics.Count > 0)
            {
                int micIndex = FindDeviceIndex(mics, _settings.MicDeviceName, _settings.MicDeviceNumber,
                                                d => d.Name, d => d.Number);
                bool micMissing = micIndex < 0 && !string.IsNullOrEmpty(_settings.MicDeviceName);
                if (micIndex < 0)
                    micIndex = 0;

                MicComboBox.SelectedIndex = micIndex;

                if (micMissing)
                    StatusText.Text = $"Saved microphone \"{_settings.MicDeviceName}\" not found — using default.";
            }
            else
            {
                StatusText.Text = "No microphone devices found.";
            }

            MicComboBox.SelectionChanged += MicComboBox_SelectionChanged;
            RefreshRoutingWizard();
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Mic list error: {ex.Message}";
        }
    }

    private void MicComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MicComboBox.SelectedItem is MicDevice device)
        {
            _settings.MicDeviceName   = device.Name;
            _settings.MicDeviceNumber = device.Number;
            SaveSettings();
        }

        if (MicPassthroughCheckBox.IsChecked == true)
            RestartMicPassthrough();

        RefreshRoutingWizard();
    }

    private void MicPassthroughCheckBox_Checked(object sender, RoutedEventArgs e)
    {
        StartMicPassthrough();
        _settings.MicPassthroughEnabled = MicPassthroughCheckBox.IsChecked == true;
        SaveSettings();
        RefreshRoutingWizard();
    }

    private void MicPassthroughCheckBox_Unchecked(object sender, RoutedEventArgs e)
    {
        StopMicPassthrough();
        _settings.MicPassthroughEnabled = MicPassthroughCheckBox.IsChecked == true;
        SaveSettings();
        RefreshRoutingWizard();
    }

    private void MicVolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        _micPassthrough?.SetVolume((float)(MicVolumeSlider.Value / 100.0));
        if (MicVolumeLabel is not null)
            MicVolumeLabel.Text = $"{(int)MicVolumeSlider.Value}%";

        _settings.MicVolume = (int)MicVolumeSlider.Value;
        SaveSettings();
    }

    // keepEnabled leaves the switch on after a failure, so the microphone comes back
    // together with its device. Returns true when the microphone is active.
    private bool StartMicPassthrough(bool keepEnabled = false)
    {
        if (_virtualEngine is null)
        {
            var selected = (VirtualComboBox.SelectedItem as AudioDevice)?.Name;
            if (!string.IsNullOrEmpty(_settings.VirtualDeviceName) && _settings.VirtualDeviceName != selected)
            {
                StatusText.Text = $"{_settings.VirtualDeviceName} is not connected — the microphone starts when it returns.";
                return false;
            }
            StatusText.Text = "Virtual Output is None — select a virtual device (e.g. CABLE Input) before enabling mic passthrough.";
            MicPassthroughCheckBox.IsChecked = false;
            return false;
        }

        if (MicComboBox.SelectedItem is not MicDevice mic)
        {
            StatusText.Text = "No microphone selected.";
            if (!keepEnabled) MicPassthroughCheckBox.IsChecked = false;
            return false;
        }

        StopMicPassthrough();

        try
        {
            _micPassthrough = new MicPassthrough(_virtualEngine);
            _micPassthrough.SetVolume((float)(MicVolumeSlider.Value / 100.0));
            _micPassthrough.Start(mic.Number);
            _activeMicName  = mic.Name;
            ApplyVoiceDucking();
            StatusText.Text = $"Mic active: {mic.Name} → Virtual Output";
            return true;
        }
        catch (Exception ex)
        {
            _micPassthrough = null;
            StatusText.Text = $"Mic error: {ex.Message}";
            if (!keepEnabled) MicPassthroughCheckBox.IsChecked = false;
            return false;
        }
    }

    private void StopMicPassthrough()
    {
        if (_micPassthrough is null) return;
        _micPassthrough.Stop();
        _micPassthrough = null;
        ApplyVoiceDucking();
    }

    private void RestartMicPassthrough()
    {
        StopMicPassthrough();
        StartMicPassthrough();
    }

    

    private void ExportBackup_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title           = "Export Sound Library Backup",
            Filter          = "SoundPad Backup (*.zip)|*.zip",
            FileName        = "SoundPad-Backup.zip",
            DefaultExt      = ".zip",
            AddExtension    = true,
            OverwritePrompt = true
        };

        // Offer the previous backup again, so it is replaced instead of piling up.
        if (!string.IsNullOrEmpty(_settings.LastBackupPath)
            && Directory.Exists(Path.GetDirectoryName(_settings.LastBackupPath)))
        {
            dialog.InitialDirectory = Path.GetDirectoryName(_settings.LastBackupPath);
            dialog.FileName         = Path.GetFileName(_settings.LastBackupPath);
        }

        if (dialog.ShowDialog() != true) return;

        StatusText.Text = "Exporting backup…";
        try
        {
            LibraryBackupService.Export(_decks, dialog.FileName);
            _settings.LastBackupPath = dialog.FileName;
            SaveSettings();
            StatusText.Text = $"Backup exported: {Path.GetFileName(dialog.FileName)}";
        }
        catch (Exception ex)
        {
            AppLogger.Error("Backup", "Backup export failed", ex);
            StatusText.Text = $"Export failed: {ex.Message}";
        }
    }

    private void ImportBackup_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title  = "Import Sound Library Backup",
            Filter = "SoundPad Backup (*.zip)|*.zip"
        };

        if (dialog.ShowDialog() != true) return;

        StatusText.Text = "Importing backup…";
        ImportResult result;
        try
        {
            result = LibraryBackupService.Import(dialog.FileName, _decks, _activeDeck, _settings.StopAllHotkey);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Backup", "Backup import failed", ex);
            StatusText.Text = $"Import failed: {ex.Message}";
            return;
        }

        
        foreach (var item in result.AllNewSounds)
        {
            if (File.Exists(item.FilePath))
            {
                try   { _cachedSounds[item.Id] = new CachedSound(item.FilePath); }
                catch (Exception ex)
                {
                    AppLogger.Warn("Library", $"Could not preload '{item.DisplayName}' after import", ex);
                    Debug.WriteLine($"[Import] Could not preload '{item.DisplayName}': {ex.Message}");
                }
            }
        }

        if (result.AllNewSounds.Count > 0 || result.DecksAdded > 0)
        {
            TrySaveDecks();
            RebuildDeckBar();
            RefreshCategoryFilter();
            FilterSoundsPanel();
            ReregisterAllHotkeysAndReport("import");
        }

        var parts = new List<string>();
        if (result.DecksAdded > 0)        parts.Add($"added {result.DecksAdded} deck(s)");
        if (result.DecksMerged > 0)       parts.Add($"merged {result.DecksMerged} deck(s)");
        if (result.AllNewSounds.Count > 0) parts.Add($"imported {result.AllNewSounds.Count} sound(s)");
        if (result.SkippedDuplicates > 0) parts.Add($"skipped {result.SkippedDuplicates} duplicate(s)");
        if (result.ClearedHotkeys > 0)    parts.Add($"cleared {result.ClearedHotkeys} conflicting hotkey(s)");

        StatusText.Text = (parts.Count > 0 ? string.Join(", ", parts) : "Nothing to import") + ".";
    }

    

    private static readonly HashSet<string> _audioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".ogg", ".flac", ".aac", ".m4a"
    };

    private static bool HasAudioFiles(IDataObject data)
    {
        if (!data.GetDataPresent(DataFormats.FileDrop)) return false;
        var files = data.GetData(DataFormats.FileDrop) as string[];
        return files?.Any(f => _audioExtensions.Contains(Path.GetExtension(f))) is true;
    }

    private DispatcherTimer? _dragScrollTimer;
    private Point _dragScrollPosition;

    private void UpdateDragAutoScroll(DragEventArgs e)
    {
        // Keep the pointer in viewport coordinates while the content moves beneath it.
        _dragScrollPosition = e.GetPosition(SoundsScroller);
        if (GetDragScrollStep() == 0)
        {
            StopDragAutoScroll();
            return;
        }
        if (_dragScrollTimer is null)
        {
            _dragScrollTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(30)
            };
            _dragScrollTimer.Tick += (_, _) =>
            {
                double step = GetDragScrollStep();
                if (step == 0)
                {
                    StopDragAutoScroll();
                    return;
                }
                SoundsScroller.ScrollToVerticalOffset(SoundsScroller.VerticalOffset + step);
                SoundsScroller.UpdateLayout();
                Panel panel = _settings.LibraryView == "Grid" ? GridPanel : SoundsPanel;
                UpdateDropIndicator(SoundsScroller.TranslatePoint(_dragScrollPosition, panel), panel);
            };
        }
        _dragScrollTimer.Start();
    }

    private double GetDragScrollStep()
    {
        double height = SoundsScroller.ActualHeight;
        var pos = _dragScrollPosition;
        if (height <= 0 || pos.X < 0 || pos.X > SoundsScroller.ActualWidth || pos.Y < 0 || pos.Y > height)
            return 0;

        double edge = Math.Min(64, height / 3);
        if (pos.Y < edge && SoundsScroller.VerticalOffset > 0)
            return -4 - 20 * (1 - pos.Y / edge);
        if (pos.Y > height - edge && SoundsScroller.VerticalOffset < SoundsScroller.ScrollableHeight)
            return 4 + 20 * (1 - (height - pos.Y) / edge);
        return 0;
    }

    private void StopDragAutoScroll() => _dragScrollTimer?.Stop();

    private void SoundsArea_DragEnter(object sender, DragEventArgs e)
    {
        if (IsInternalReorder(e.Data))
        {
            e.Effects = DragDropEffects.Move;
            Panel panel = _settings.LibraryView == "Grid" ? GridPanel : SoundsPanel;
            UpdateDropIndicator(e, panel);
            UpdateDragAutoScroll(e);
        }
        else if (HasAudioFiles(e.Data))
        {
            e.Effects = DragDropEffects.Copy;
            SoundsAreaBorder.BorderBrush = (Brush)Application.Current.Resources["SystemAccentColorPrimaryBrush"];
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void SoundsArea_DragOver(object sender, DragEventArgs e)
    {
        if (IsInternalReorder(e.Data))
        {
            e.Effects = DragDropEffects.Move;
            Panel panel = _settings.LibraryView == "Grid" ? GridPanel : SoundsPanel;
            UpdateDropIndicator(e, panel);
            UpdateDragAutoScroll(e);
        }
        else
        {
            e.Effects = HasAudioFiles(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void SoundsArea_DragLeave(object sender, DragEventArgs e)
    {
        var pos = e.GetPosition(SoundsAreaBorder);
        if (pos.X < 0 || pos.Y < 0 ||
            pos.X > SoundsAreaBorder.ActualWidth ||
            pos.Y > SoundsAreaBorder.ActualHeight)
        {
            StopDragAutoScroll();
            SoundsAreaBorder.BorderBrush = (Brush)Application.Current.Resources["CardBorderBrush"];
            RemoveDropIndicator();
        }
    }

    private void SoundsArea_Drop(object sender, DragEventArgs e)
    {
        StopDragAutoScroll();
        SoundsAreaBorder.BorderBrush = (Brush)Application.Current.Resources["CardBorderBrush"];
        RemoveDropIndicator();

        if (IsInternalReorder(e.Data))
        {
            ExecuteReorder(e);
            return;
        }

        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var files = e.Data.GetData(DataFormats.FileDrop) as string[];
        if (files is null) return;

        var audioFiles = files.Where(f => _audioExtensions.Contains(Path.GetExtension(f))).ToList();
        if (audioFiles.Count == 0) return;

        int added  = 0;
        var failed = new List<string>();

        foreach (var filePath in audioFiles)
        {
            try
            {
                var destPath = SoundLibraryService.ImportFile(filePath);
                var sound    = new CachedSound(destPath);
                var item     = new SoundItem
                {
                    DisplayName = Path.GetFileNameWithoutExtension(filePath),
                    FilePath    = destPath,
                    Category    = "General",
                    Volume      = 1.0f,
                    CreatedAt   = DateTime.UtcNow
                };

                _cachedSounds[item.Id] = sound;
                _library.Add(item);
                added++;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Drop] Failed to import {filePath}: {ex.Message}");
                failed.Add(Path.GetFileName(filePath));
            }
        }

        if (added > 0)
        {
            TrySaveDecks();
            RefreshCategoryFilter();
            FilterSoundsPanel();
        }

        if (failed.Count > 0 && added > 0)
            StatusText.Text = $"Added {added} sound(s). Failed: {string.Join(", ", failed)}";
        else if (failed.Count > 0)
            StatusText.Text = $"Could not import: {string.Join(", ", failed)}";
        else if (added == 1)
            StatusText.Text = $"Added: {Path.GetFileNameWithoutExtension(audioFiles[0])}";
        else
            StatusText.Text = $"Added {added} sound(s)";
    }

    
    
    

    
    
    
    private void RefreshRoutingWizard()
    {
        if (WizardMonitorDot is null) return;

        var successBrush = (Brush)Application.Current.Resources["SystemFillColorSuccessBrush"];
        var cautionBrush  = (Brush)Application.Current.Resources["SystemFillColorCautionBrush"];

        
        var monitorDevice = MonitorComboBox.SelectedItem as AudioDevice;
        WizardMonitorDot.Foreground  = successBrush;
        WizardMonitorStatusText.Text = monitorDevice?.Name ?? "Not selected";

        
        var virtualDevice  = VirtualComboBox.SelectedItem as AudioDevice;
        bool virtualIsNone = virtualDevice is null || virtualDevice.IsNone;

        WizardVirtualDot.Foreground  = virtualIsNone ? cautionBrush : successBrush;
        WizardVirtualStatusText.Text = virtualIsNone ? "None" : virtualDevice!.Name;

        
        bool micEnabled = MicPassthroughCheckBox.IsChecked == true;
        WizardMicStatusRow.Visibility = micEnabled ? Visibility.Visible : Visibility.Collapsed;
        if (micEnabled)
        {
            var micDevice = MicComboBox.SelectedItem as MicDevice;
            bool micOk    = micDevice is not null;
            WizardMicDot.Foreground  = micOk ? successBrush : cautionBrush;
            WizardMicStatusText.Text = micOk ? micDevice!.Name : "No microphone selected";
        }

        
        bool sameDevice  = !virtualIsNone && AudioDevice.AreSameOutputDevice(monitorDevice, virtualDevice);
        bool micNoDevice = micEnabled && MicComboBox.SelectedItem is null;
        var  best        = FindBestVirtualCableDevice();
        bool noCable     = best is null;

        WizardNoVirtualWarning.Visibility   = virtualIsNone ? Visibility.Visible : Visibility.Collapsed;
        WizardConflictWarning.Visibility    = sameDevice    ? Visibility.Visible : Visibility.Collapsed;
        WizardMicNoDeviceWarning.Visibility = micNoDevice   ? Visibility.Visible : Visibility.Collapsed;
        WizardNoCableWarning.Visibility     = noCable       ? Visibility.Visible : Visibility.Collapsed;

        WizardRecommendedPanel.Visibility = best is not null ? Visibility.Visible : Visibility.Collapsed;
        if (best is not null)
            WizardRecommendedDeviceName.Text = $"Will select: {best.Name}";
    }

    
    
    private AudioDevice? FindBestVirtualCableDevice()
    {
        if (VirtualComboBox.ItemsSource is not IEnumerable<AudioDevice> devices)
            return null;

        var list = devices.Where(d => !d.IsNone).ToList();

        var found = list.FirstOrDefault(d =>
            d.Name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase));
        if (found is not null) return found;

        found = list.FirstOrDefault(d =>
            d.Name.Contains("Voicemeeter Input", StringComparison.OrdinalIgnoreCase));
        if (found is not null) return found;

        found = list.FirstOrDefault(d =>
            d.Name.Contains("VoiceMeeter VAIO", StringComparison.OrdinalIgnoreCase) ||
            d.Name.Contains("Voicemeeter AUX",  StringComparison.OrdinalIgnoreCase));
        if (found is not null) return found;

        found = list.FirstOrDefault(d =>
            d.Name.Contains("CABLE", StringComparison.OrdinalIgnoreCase));
        if (found is not null) return found;

        return list.FirstOrDefault(d =>
            d.Name.Contains("Voicemeeter", StringComparison.OrdinalIgnoreCase) ||
            d.Name.Contains("VoiceMeeter", StringComparison.OrdinalIgnoreCase));
    }

    private void UseRecommendedSetup_Click(object sender, RoutedEventArgs e)
    {
        var best = FindBestVirtualCableDevice();
        if (best is null)
        {
            StatusText.Text = "No virtual cable device found.";
            return;
        }

        
        
        VirtualComboBox.SelectedItem = best;
        StatusText.Text = $"Virtual Output set to: {best.Name}";
    }

    
    
    
    private void StopVirtualTestTone()
    {
        if (_virtualTestToneProvider is null) return;
        _virtualEngine?.RemoveMixerInput(_virtualTestToneProvider);
        _virtualTestToneProvider = null;
    }

    private void TestVirtualOutput_Click(object sender, RoutedEventArgs e)
    {
        if (_virtualEngine is null)
        {
            StatusText.Text = "Virtual Output is None — select a virtual cable device first.";
            return;
        }

        StopVirtualTestTone(); 

        var generator = new SignalGenerator(CachedSound.TargetFormat.SampleRate,
                                             CachedSound.TargetFormat.Channels)
        {
            Type      = SignalGeneratorType.Sin,
            Frequency = 440,
            Gain      = 0.25f
        };

        
        int totalSamples = (int)(CachedSound.TargetFormat.SampleRate * 1.5 *
                                  CachedSound.TargetFormat.Channels);
        _virtualTestToneProvider = new OffsetSampleProvider(generator) { TakeSamples = totalSamples };

        _virtualEngine.AddMixerInput(_virtualTestToneProvider);
        StatusText.Text = "Test tone playing to Virtual Output...";
    }

    

    private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        
        
        if (!_isExiting && _settings.CloseToTray)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        if (_soundEditor?.IsSaving == true)
        {
            e.Cancel = true;
            _closeAfterEditorSave = true;
            StatusText.Text = "Finishing your editor action before closing…";
            return;
        }

        if (_savingRecording || _manualFinalizing)
        {
            e.Cancel = true;
            _closeAfterRecordingSave = true;
            StatusText.Text = "Finishing your recording before closing…";
            return;
        }

        if (_manualCapture is not null)
        {
            e.Cancel = true;
            _closeAfterRecordingSave = true;
            _ = FinishManualRecordingAsync();
            return;
        }

        
        if (_deckSaveDebounceTimer?.IsEnabled == true)
        {
            _deckSaveDebounceTimer.Stop();
            TrySaveDecks();
        }

        
        
        if (WindowState == WindowState.Normal)
        {
            _settings.WindowLeft   = Left;
            _settings.WindowTop    = Top;
            _settings.WindowWidth  = Width;
            _settings.WindowHeight = Height;
        }

        
        if (_miniWindow is not null)
        {
            _miniWindow.SavePositionTo(_settings);
            _settings.MiniAlwaysOnTop = _miniWindow.Topmost;
        }
        SaveSettings();
        _volumeSaveTimer?.Stop();
        StopDeviceWatcher();
        CancelAllPendingPlays();
        StopMidi();
        _pushToTalk?.Dispose();

        _downloadCts?.Cancel();
        _downloadCts?.Dispose();
        _downloadCts = null;

        
        _soundEditor?.Dispose();
        ShutdownRecordingWorkspace();
        _miniWindow?.ForceClose();
        _miniWindow = null;

        
        
        
        
        var irService = _instantReplay;
        _instantReplay = null;
        if (irService is not null)
            _ = Task.Run(() =>
            {
                try { irService.Dispose(); }
                catch (Exception ex) { AppLogger.Error("IR", "InstantReplay dispose failed", ex); }
            });

        _trayIcon?.Dispose();
        _trayIcon = null;
        _hotkeyService?.UnregisterAll();
        _hotkeys?.Dispose();
        _micPassthrough?.Dispose();
        _monitorEngine?.Dispose();
        _virtualEngine?.Dispose();
    }

    

    private void OpenLogsFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.LogsDirectory);
            Process.Start(new ProcessStartInfo
            {
                FileName        = AppPaths.LogsDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Could not open logs folder: {ex.Message}";
        }
    }

    private void ExportDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title        = "Export Diagnostics",
            Filter       = "Text file (*.txt)|*.txt",
            FileName     = $"SoundPad-Diagnostics-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.txt",
            DefaultExt   = ".txt",
            AddExtension = true
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            var verStr  = version is null ? "?" : $"{version.Major}.{version.Minor}.{version.Build}";

            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"SoundPad Diagnostics — {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Version : {verStr}");
            sb.AppendLine($"OS      : {Environment.OSVersion}");
            sb.AppendLine($".NET    : {Environment.Version}");
            sb.AppendLine();

            sb.AppendLine("=== Devices ===");
            sb.AppendLine($"Monitor : [{_settings.MonitorDeviceNumber}] {_settings.MonitorDeviceName}");
            sb.AppendLine($"Virtual : [{_settings.VirtualDeviceNumber}] {_settings.VirtualDeviceName}");
            sb.AppendLine($"Mic     : [{_settings.MicDeviceNumber}] {_settings.MicDeviceName}");
            sb.AppendLine();

            sb.AppendLine("=== Instant Replay ===");
            sb.AppendLine($"Active  : {_instantReplay is not null}");
            sb.AppendLine($"IR Mic  : [{_settings.InstantReplayMicDeviceNumber}] {_settings.InstantReplayMicDeviceName}");
            sb.AppendLine();

            sb.AppendLine("=== Library ===");
            sb.AppendLine($"Decks        : {_decks.Count}");
            sb.AppendLine($"Sounds total : {_decks.Sum(d => d.Sounds.Count)}");
            sb.AppendLine($"Sounds active: {_library.Count}");
            sb.AppendLine($"Loaded       : {_cachedSounds.Count}");
            sb.AppendLine($"Processed    : {_processedSounds.Count}");
            sb.AppendLine();

            sb.AppendLine("=== Last 20 log lines ===");
            foreach (var line in AppLogger.GetLastLines(20))
                sb.AppendLine(line);

            File.WriteAllText(dialog.FileName, sb.ToString());
            StatusText.Text = $"Diagnostics exported: {Path.GetFileName(dialog.FileName)}";
        }
        catch (Exception ex)
        {
            AppLogger.Error("Diagnostics", "Export diagnostics failed", ex);
            StatusText.Text = $"Diagnostics export failed: {ex.Message}";
        }
    }

}
