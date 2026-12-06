using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WindowModeHelper.Core.Models;

namespace WindowModeHelper.App;

public partial class HotkeySettingsWindow : Window
{
    private readonly Dictionary<HotkeyAction, HotkeyBinding> _bindings;

    public IReadOnlyList<HotkeyBinding> ResultBindings { get; private set; } = [];

    public HotkeySettingsWindow(IEnumerable<HotkeyBinding> currentBindings)
    {
        InitializeComponent();

        _bindings = currentBindings.ToDictionary(b => b.Action);
        foreach (var def in HotkeyBinding.CreateDefaults())
        {
            _bindings.TryAdd(def.Action, def);
        }

        WindowedHotkeyBox.Tag = HotkeyAction.Windowed;
        BorderlessHotkeyBox.Tag = HotkeyAction.Borderless;
        FullscreenHotkeyBox.Tag = HotkeyAction.Fullscreen;
        RestoreHotkeyBox.Tag = HotkeyAction.Restore;

        RefreshDisplay();
    }

    private void RefreshDisplay()
    {
        WindowedHotkeyBox.Text = _bindings[HotkeyAction.Windowed].DisplayText;
        BorderlessHotkeyBox.Text = _bindings[HotkeyAction.Borderless].DisplayText;
        FullscreenHotkeyBox.Text = _bindings[HotkeyAction.Fullscreen].DisplayText;
        RestoreHotkeyBox.Text = _bindings[HotkeyAction.Restore].DisplayText;
    }

    private void HotkeyBox_OnGotFocus(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.TextBox box)
        {
            box.Text = "キーの組み合わせを押してください...";
        }
    }

    private void HotkeyBox_OnLostFocus(object sender, RoutedEventArgs e)
    {
        RefreshDisplay();
    }

    private void HotkeyBox_OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        e.Handled = true;
        if (sender is not System.Windows.Controls.TextBox box || box.Tag is not HotkeyAction action)
            return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        // 修飾キー単体は無視
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;

        if (key is Key.Back or Key.Delete)
        {
            _bindings[action] = new HotkeyBinding(action, false, false, false, 0, string.Empty);
            RefreshDisplay();
            return;
        }

        var mods = Keyboard.Modifiers;
        var ctrl = mods.HasFlag(ModifierKeys.Control);
        var alt = mods.HasFlag(ModifierKeys.Alt);
        var shift = mods.HasFlag(ModifierKeys.Shift);

        var vk = KeyInterop.VirtualKeyFromKey(key);
        if (vk <= 0)
            return;

        _bindings[action] = new HotkeyBinding(action, ctrl, alt, shift, vk, FormatKeyName(key));
        RefreshDisplay();
    }

    private static string FormatKeyName(Key key)
    {
        var raw = key.ToString();
        if (raw.StartsWith('D') && raw.Length == 2 && char.IsDigit(raw[1]))
            return raw[1..];
        if (raw.StartsWith("NumPad", StringComparison.Ordinal))
            return "Num" + raw[6..];
        return raw;
    }

    private void ResetDefaultButton_OnClick(object sender, RoutedEventArgs e)
    {
        foreach (var def in HotkeyBinding.CreateDefaults())
        {
            _bindings[def.Action] = def;
        }
        RefreshDisplay();
    }

    private void CancelButton_OnClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void SaveButton_OnClick(object sender, RoutedEventArgs e)
    {
        ResultBindings = _bindings.Values.OrderBy(b => (int)b.Action).ToList();
        DialogResult = true;
        Close();
    }
}
