namespace WindowModeHelper.Core.Models;

/// <summary>
/// ホットキーの対象アクション。
/// </summary>
public enum HotkeyAction
{
    Windowed = 1,
    Borderless = 2,
    Fullscreen = 3,
    Restore = 4
}

/// <summary>
/// 1つのホットキー割り当て定義。
/// </summary>
public sealed record HotkeyBinding(
    HotkeyAction Action,
    bool Control,
    bool Alt,
    bool Shift,
    int VirtualKey,
    string KeyName)
{
    public string DisplayText
    {
        get
        {
            if (VirtualKey == 0)
                return "未設定";

            var parts = new List<string>();
            if (Control) parts.Add("Ctrl");
            if (Alt) parts.Add("Alt");
            if (Shift) parts.Add("Shift");
            parts.Add(string.IsNullOrWhiteSpace(KeyName) ? $"VK_{VirtualKey}" : KeyName);
            return string.Join("+", parts);
        }
    }

    public static IReadOnlyList<HotkeyBinding> CreateDefaults() =>
    [
        new(HotkeyAction.Windowed, true, true, false, '1', "1"),
        new(HotkeyAction.Borderless, true, true, false, '2', "2"),
        new(HotkeyAction.Fullscreen, true, true, false, '3', "3"),
        new(HotkeyAction.Restore, true, true, false, '0', "0")
    ];
}
