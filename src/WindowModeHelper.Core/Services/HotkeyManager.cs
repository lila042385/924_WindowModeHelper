using WindowModeHelper.Core.Models;
using WindowModeHelper.Core.Native;

namespace WindowModeHelper.Core.Services;

/// <summary>
/// グローバルホットキーの登録・解除およびフォアグラウンドウィンドウ取得を提供します。
/// </summary>
public sealed class HotkeyManager : IDisposable
{
    public const int WmHotkey = NativeConstants.WM_HOTKEY;

    private nint _windowHandle;
    private readonly Dictionary<int, HotkeyAction> _registeredIds = new();

    /// <summary>
    /// 指定されたホットキー一覧を登録します。
    /// </summary>
    public bool RegisterHotkeys(nint windowHandle, IEnumerable<HotkeyBinding> bindings, out string? errorMessage)
    {
        UnregisterAll();
        _windowHandle = windowHandle;

        var failed = new List<string>();
        foreach (var binding in bindings)
        {
            if (binding.VirtualKey <= 0)
                continue;

            uint mods = NativeConstants.MOD_NOREPEAT;
            if (binding.Control) mods |= NativeConstants.MOD_CONTROL;
            if (binding.Alt) mods |= NativeConstants.MOD_ALT;
            if (binding.Shift) mods |= NativeConstants.MOD_SHIFT;

            var id = 9000 + (int)binding.Action;
            if (NativeMethods.RegisterHotKey(windowHandle, id, mods, (uint)binding.VirtualKey))
            {
                _registeredIds[id] = binding.Action;
            }
            else
            {
                failed.Add(binding.DisplayText);
            }
        }

        if (failed.Count > 0)
        {
            errorMessage = $"一部のホットキー登録に失敗しました（他アプリと競合）: {string.Join(", ", failed)}";
            return false;
        }

        errorMessage = null;
        return true;
    }

    /// <summary>
    /// メッセージの wParam から対応する HotkeyAction を取得します。
    /// </summary>
    public bool TryGetAction(int hotkeyId, out HotkeyAction action) =>
        _registeredIds.TryGetValue(hotkeyId, out action);

    public void UnregisterAll()
    {
        if (_windowHandle == 0)
            return;

        foreach (var id in _registeredIds.Keys)
        {
            NativeMethods.UnregisterHotKey(_windowHandle, id);
        }

        _registeredIds.Clear();
    }

    /// <summary>
    /// 現在のフォアグラウンドウィンドウのハンドルを取得します。
    /// </summary>
    public static nint GetForegroundWindowHandle() => NativeMethods.GetForegroundWindow();

    public void Dispose()
    {
        UnregisterAll();
    }
}
