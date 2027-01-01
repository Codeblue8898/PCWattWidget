using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PCWattWidget;

public partial class HotkeySettingsWindow : Window
{
    private readonly WidgetSettings _settings;
    private readonly Action _onSaved;

    private HotkeyBinding _rtss;
    private HotkeyBinding _floating;
    private HotkeyBinding _lock;
    private HotkeyBinding _csvLog;

    public HotkeySettingsWindow(WidgetSettings settings, Action onSaved)
    {
        InitializeComponent();
        _settings = settings;
        _onSaved = onSaved;

        _rtss = Clone(settings.HotkeyRtssOsd);
        _floating = Clone(settings.HotkeyFloatingCard);
        _lock = Clone(settings.HotkeyClickThrough);
        _csvLog = Clone(settings.HotkeyCsvLog);

        RefreshBoxes();
    }

    private static HotkeyBinding Clone(HotkeyBinding? src) => src == null
        ? new HotkeyBinding()
        : new HotkeyBinding { Modifiers = src.Modifiers, VirtualKey = src.VirtualKey };

    private void RefreshBoxes()
    {
        RtssBox.Text = _rtss.ToDisplayString();
        FloatingBox.Text = _floating.ToDisplayString();
        LockBox.Text = _lock.ToDisplayString();
        CsvLogBox.Text = _csvLog.ToDisplayString();
    }

    private void HotkeyBox_GotFocus(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.TextBox tb)
        {
            tb.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248));
            tb.Text = "Tekan tombol...";
        }
    }

    private void HotkeyBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.TextBox tb)
        {
            tb.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(63, 63, 70));
        }
        RefreshBoxes();
    }

    private void HotkeyBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        e.Handled = true;
        if (sender is not System.Windows.Controls.TextBox tb) return;

        Key key = e.Key == Key.System ? e.SystemKey : e.Key;

        // Ignore lone modifier keys
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
            or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
        {
            return;
        }

        // Escape cancels recording
        if (key == Key.Escape)
        {
            Keyboard.ClearFocus();
            RefreshBoxes();
            return;
        }

        uint mods = 0;
        if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0) mods |= 0x0001;
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) mods |= 0x0002;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) mods |= 0x0004;
        if ((Keyboard.Modifiers & ModifierKeys.Windows) != 0) mods |= 0x0008;

        uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (vk == 0) return;

        var binding = new HotkeyBinding { Modifiers = mods, VirtualKey = vk };
        if (tb == RtssBox) _rtss = binding;
        else if (tb == FloatingBox) _floating = binding;
        else if (tb == LockBox) _lock = binding;
        else if (tb == CsvLogBox) _csvLog = binding;

        Keyboard.ClearFocus();
        RefreshBoxes();
    }

    private void ClearHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string tag)
        {
            if (tag == "rtss") _rtss = new HotkeyBinding();
            else if (tag == "floating") _floating = new HotkeyBinding();
            else if (tag == "lock") _lock = new HotkeyBinding();
            else if (tag == "csv") _csvLog = new HotkeyBinding();
            RefreshBoxes();
        }
    }

    private void ResetDefault_Click(object sender, RoutedEventArgs e)
    {
        _rtss = new HotkeyBinding { Modifiers = 0x0006, VirtualKey = 0x4F };      // Ctrl+Shift+O
        _floating = new HotkeyBinding { Modifiers = 0x0006, VirtualKey = 0x57 };  // Ctrl+Shift+W
        _lock = new HotkeyBinding { Modifiers = 0x0006, VirtualKey = 0x4C };      // Ctrl+Shift+L
        _csvLog = new HotkeyBinding { Modifiers = 0x0006, VirtualKey = 0x52 };    // Ctrl+Shift+R
        RefreshBoxes();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var entries = new (string Name, HotkeyBinding Binding)[]
        {
            ("Toggle RTSS OSD", _rtss),
            ("Toggle Floating Card", _floating),
            ("Kunci Tembus Klik", _lock),
            ("Rekam Log CSV", _csvLog)
        };

        var seen = new Dictionary<(uint Mods, uint Vk), string>();
        foreach (var (name, binding) in entries)
        {
            if (!binding.IsEnabled) continue;
            var key = (binding.Modifiers, binding.VirtualKey);
            if (seen.TryGetValue(key, out var conflictName))
            {
                System.Windows.MessageBox.Show(
                    $"Shortcut {binding.ToDisplayString()} dipakai ganda oleh \"{conflictName}\" dan \"{name}\".\nGunakan kombinasi tombol yang berbeda.",
                    "Konflik Hotkey",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }
            seen[key] = name;
        }

        _settings.HotkeyRtssOsd = _rtss;
        _settings.HotkeyFloatingCard = _floating;
        _settings.HotkeyClickThrough = _lock;
        _settings.HotkeyCsvLog = _csvLog;
        SettingsManager.Save(_settings);
        _onSaved();
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
