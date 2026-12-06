namespace WindowModeHelper.Core.Native;

/// <summary>
/// Win32 API 定数定義。
/// </summary>
internal static class NativeConstants
{
    // GetWindowLong / SetWindowLong インデックス
    public const int GWL_STYLE = -16;
    public const int GWL_EXSTYLE = -20;

    // ウィンドウスタイル (WS_*)
    public const long WS_BORDER = 0x00800000L;
    public const long WS_CAPTION = 0x00C00000L;
    public const long WS_CHILD = 0x40000000L;
    public const long WS_DLGFRAME = 0x00400000L;
    public const long WS_MAXIMIZE = 0x01000000L;
    public const long WS_MAXIMIZEBOX = 0x00010000L;
    public const long WS_MINIMIZE = 0x20000000L;
    public const long WS_MINIMIZEBOX = 0x00020000L;
    public const long WS_POPUP = 0x80000000L;
    public const long WS_SYSMENU = 0x00080000L;
    public const long WS_THICKFRAME = 0x00040000L;
    public const long WS_VISIBLE = 0x10000000L;

    // 拡張ウィンドウスタイル (WS_EX_*)
    public const long WS_EX_DLGMODALFRAME = 0x00000001L;
    public const long WS_EX_TOPMOST = 0x00000008L;
    public const long WS_EX_TOOLWINDOW = 0x00000080L;
    public const long WS_EX_WINDOWEDGE = 0x00000100L;
    public const long WS_EX_CLIENTEDGE = 0x00000200L;
    public const long WS_EX_STATICEDGE = 0x00020000L;
    public const long WS_EX_APPWINDOW = 0x00040000L;
    public const long WS_EX_NOACTIVATE = 0x08000000L;

    // SetWindowPos フラグ
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_FRAMECHANGED = 0x0020;
    public const uint SWP_SHOWWINDOW = 0x0040;
    public const uint SWP_ASYNCWINDOWPOS = 0x4000;

    public static readonly nint HWND_TOP = 0;
    public static readonly nint HWND_TOPMOST = -1;
    public static readonly nint HWND_NOTOPMOST = -2;

    // ShowWindow コマンド
    public const int SW_RESTORE = 9;
    public const int SW_SHOW = 5;

    // MonitorFromWindow フラグ
    public const uint MONITOR_DEFAULTTONEAREST = 2;
    public const uint MONITORINFOF_PRIMARY = 1;

    // EnumDisplaySettings / ChangeDisplaySettingsEx
    public const int ENUM_CURRENT_SETTINGS = -1;
    public const uint CDS_FULLSCREEN = 0x00000004;
    public const int DISP_CHANGE_SUCCESSFUL = 0;

    public const int DM_BITSPERPEL = 0x00040000;
    public const int DM_PELSWIDTH = 0x00080000;
    public const int DM_PELSHEIGHT = 0x00100000;
    public const int DM_DISPLAYFREQUENCY = 0x00400000;

    // DWMWA
    public const int DWMWA_CLOAKED = 14;

    // SendInput (Keyboard)
    public const uint INPUT_KEYBOARD = 1;
    public const uint KEYEVENTF_KEYUP = 0x0002;
    public const ushort VK_MENU = 0x12;   // Alt
    public const ushort VK_RETURN = 0x0D; // Enter

    // Hotkey
    public const int WM_HOTKEY = 0x0312;
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_NOREPEAT = 0x4000;
}
