using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using SoundPad.App.Audio;
using SoundPad.App.Controls;
using SoundPad.App.Dialogs;
using SoundPad.App.Models;

// Key messages go only to off-screen windows of this process, so nothing else on the PC receives them.
internal static class AltKeyChecks
{
    private const int Alt = 0x12, F10 = 0x79, Tab = 0x09, K = 0x4B;

    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, int message, nint key, nint details);
    [DllImport("user32.dll")] private static extern IntPtr SetFocus(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr SetActiveWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetKeyboardState(byte[] state);
    [DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] state);

    internal static void Run(Action<bool, string> check)
    {
        SoundPad.App.App.KeepAltFromShowingOutlines();
        string directory = Path.Combine(AppContext.BaseDirectory, "TestData", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var editor = new SoundEditorWorkspace(new Dictionary<Guid, CachedSound>(), [], () => null, Path.Combine(directory, "draft.json"));
        var page = new ScrollViewer { FocusVisualStyle = null, Content = new Border { Height = 2000 } };
        var button = new Wpf.Ui.Controls.Button { Content = "Play" };
        var box = new CheckBox { Content = "Snap" };
        var slider = new Slider();
        var tabs = new TabControl
        {
            Style = (Style)Application.Current.FindResource("ComicNavigation"),
            ItemContainerStyle = (Style)Application.Current.FindResource("ComicNavigationTab")
        };
        foreach (object content in new object[] { editor, page, new StackPanel { Children = { button, box, slider } } })
            tabs.Items.Add(new TabItem { Header = "Tab", Content = content });
        var window = Offscreen(new Window { Content = tabs });
        EditSoundDialog? edit = null;
        HotkeyCaptureDialog? capture = null;
        try
        {
            window.Show();
            var clean = new List<bool>();
            var restored = new List<bool>();
            foreach (var (tab, element) in new (int, UIElement)[] { (0, editor), (1, page), (1, tabs), (1, (TabItem)tabs.Items[1]), (2, button), (2, box), (2, slider) })
            {
                tabs.SelectedIndex = tab;
                Test(window, element, clean, restored);
            }
            check(clean.All(ok => ok), "Pressing Alt or F10 does not outline pages, tabs, buttons, checkboxes or sliders");
            check(restored.All(ok => ok), "Coming back after Alt+Tab does not outline anything either");

            tabs.SelectedIndex = 2; Pump();
            button.Focus();
            Press(window, Tab, down: true); Press(window, Tab, down: false); Pump();
            check(Outlined() is not null, "The Tab key still outlines the selected control for keyboard use");
            Press(window, Tab, down: true); Press(window, Tab, down: false); Pump();

            edit = (EditSoundDialog)Offscreen(new EditSoundDialog(window, new SoundItem(), new CachedSound(new float[96000]), [], [], null));
            edit.Show();
            clean.Clear(); restored.Clear();
            Test(edit, (UIElement)edit.FindName("VolumeSlider"), clean, restored);
            Test(edit, (UIElement)edit.FindName("CutToolButton"), clean, restored);
            check(clean.Concat(restored).All(ok => ok), "The Edit window shows no outline for Alt");

            capture = (HotkeyCaptureDialog)Offscreen(new HotkeyCaptureDialog(window, "Airhorn", null));
            capture.Show();
            Activate(capture);
            Press(capture, Alt, down: true); Press(capture, K, down: true, withAlt: true); Pump();
            Press(capture, K, down: false, withAlt: true); Press(capture, Alt, down: false); Pump();
            check(capture.ResultBinding?.DisplayText == "Alt+K", "Shortcuts that use Alt can still be recorded");
        }
        finally
        {
            SetKeyboardState(new byte[256]);
            capture?.Close(); edit?.Close(); window.Close();
            editor.Dispose();
            Directory.Delete(directory, true);
        }
    }

    private static Window Offscreen(Window window)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        (window.Left, window.Top, window.Width, window.Height) = (-5000, 0, 900, 600);
        window.ShowActivated = window.ShowInTaskbar = false;
        return window;
    }

    private static void Test(Window window, UIElement element, List<bool> clean, List<bool> restored)
    {
        Pump();
        Activate(window);
        // A click makes the mouse the last used device.
        typeof(InputManager).GetProperty("MostRecentInputDevice")!.GetSetMethod(true)!.Invoke(InputManager.Current, [InputManager.Current.PrimaryMouseDevice]);
        bool focused = element.Focus(); Pump();
        foreach (int key in new[] { Alt, F10 })
        {
            Press(window, key, down: true); Pump();
            bool none = Outlined() is null;
            Press(window, key, down: false); Pump();
            clean.Add(focused && none && Outlined() is null);
        }
        SetFocus(IntPtr.Zero); Pump();
        Activate(window);
        restored.Add(Outlined() is null);
    }

    private static void Activate(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        SetActiveWindow(handle); SetFocus(handle); Pump();
    }

    private static void Press(Window window, int key, bool down, bool withAlt = false)
    {
        var state = new byte[256];
        GetKeyboardState(state);
        state[key] = (byte)(down ? 0x80 : 0);
        if (key == Alt) state[0xA4] = state[key]; // Left Alt
        SetKeyboardState(state);
        bool system = withAlt || key is Alt or F10;
        int message = (system ? 0x104 : 0x100) + (down ? 0 : 1);
        int scan = key switch { Alt => 0x38, F10 => 0x44, Tab => 0x0F, _ => 0x25 };
        int details = 1 | scan << 16 | (withAlt || key == Alt ? 1 << 29 : 0) | (down ? 0 : unchecked((int)0xC0000000));
        PostMessage(new WindowInteropHelper(window).Handle, message, key, details);
        Pump(); // The key state has to match while the message is handled.
    }

    private static object? Outlined()
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic;
        var navigation = typeof(KeyboardNavigation).GetProperty("Current", any)!.GetValue(null);
        return typeof(KeyboardNavigation).GetField("_focusVisualAdornerCache", any)!.GetValue(navigation);
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMilliseconds(15) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}
