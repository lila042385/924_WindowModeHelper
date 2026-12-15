using WindowModeHelper.Core.Models;
using WindowModeHelper.Core.Native;

namespace WindowModeHelper.Core.Logic;

/// <summary>
/// ウィンドウスタイル・座標計算・モード推定の純粋ロジック。
/// </summary>
public static class WindowStyleHelper
{
    private static readonly HashSet<string> ExcludedProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "TextInputHost",
        "ShellExperienceHost",
        "StartMenuExperienceHost",
        "SearchHost",
        "SearchApp",
        "LockApp",
        "SystemSettings",
        "Widgets",
        "GameBar",
        "NVIDIA Overlay"
    };

    private const long WindowedFrameStyles =
        NativeConstants.WS_CAPTION |
        NativeConstants.WS_THICKFRAME |
        NativeConstants.WS_MINIMIZEBOX |
        NativeConstants.WS_MAXIMIZEBOX |
        NativeConstants.WS_SYSMENU;

    private const long BorderlessRemoveStyles =
        NativeConstants.WS_CAPTION |
        NativeConstants.WS_THICKFRAME |
        NativeConstants.WS_MINIMIZEBOX |
        NativeConstants.WS_MAXIMIZEBOX |
        NativeConstants.WS_SYSMENU |
        NativeConstants.WS_BORDER |
        NativeConstants.WS_DLGFRAME;

    private const long BorderlessRemoveExStyles =
        NativeConstants.WS_EX_DLGMODALFRAME |
        NativeConstants.WS_EX_CLIENTEDGE |
        NativeConstants.WS_EX_STATICEDGE |
        NativeConstants.WS_EX_WINDOWEDGE;

    /// <summary>
    /// ウィンドウ化モード用のスタイルおよび拡張スタイルを計算します。
    /// </summary>
    public static (long Style, long ExStyle) ComputeWindowedStyle(long currentStyle, long currentExStyle)
    {
        var style = (currentStyle & ~NativeConstants.WS_POPUP) | WindowedFrameStyles | NativeConstants.WS_VISIBLE;
        var exStyle = currentExStyle & ~NativeConstants.WS_EX_TOPMOST;
        return (style, exStyle);
    }

    /// <summary>
    /// 仮想ウィンドウ（ボーダレス）およびフルスクリーン用の枠なしスタイルを計算します。
    /// </summary>
    public static (long Style, long ExStyle) ComputeBorderlessStyle(long currentStyle, long currentExStyle, bool topMost = false)
    {
        var style = (currentStyle & ~BorderlessRemoveStyles) | NativeConstants.WS_POPUP | NativeConstants.WS_VISIBLE;
        var exStyle = currentExStyle & ~BorderlessRemoveExStyles;
        exStyle = topMost
            ? (exStyle | NativeConstants.WS_EX_TOPMOST)
            : (exStyle & ~NativeConstants.WS_EX_TOPMOST);
        return (style, exStyle);
    }

    /// <summary>
    /// 指定領域内にウィンドウを中央配置する矩形を計算します（領域を超えないようクランプします）。
    /// </summary>
    public static RectBounds CalculateCenteredRect(RectBounds area, int width, int height)
    {
        var clampedWidth = Math.Clamp(width, 200, Math.Max(200, area.Width));
        var clampedHeight = Math.Clamp(height, 150, Math.Max(150, area.Height));

        var left = area.Left + Math.Max(0, (area.Width - clampedWidth) / 2);
        var top = area.Top + Math.Max(0, (area.Height - clampedHeight) / 2);

        return new RectBounds(left, top, left + clampedWidth, top + clampedHeight);
    }

    /// <summary>
    /// ウィンドウの現在のスタイルと座標から表示モードを推定します。
    /// </summary>
    public static WindowMode EstimateWindowMode(long style, long exStyle, RectBounds windowBounds, RectBounds monitorBounds)
    {
        var hasCaption = (style & NativeConstants.WS_CAPTION) == NativeConstants.WS_CAPTION;
        var coversMonitor =
            Math.Abs(windowBounds.Left - monitorBounds.Left) <= 4 &&
            Math.Abs(windowBounds.Top - monitorBounds.Top) <= 4 &&
            Math.Abs(windowBounds.Width - monitorBounds.Width) <= 8 &&
            Math.Abs(windowBounds.Height - monitorBounds.Height) <= 8;

        if (!hasCaption && coversMonitor)
        {
            var isTopMost = (exStyle & NativeConstants.WS_EX_TOPMOST) == NativeConstants.WS_EX_TOPMOST;
            return isTopMost ? WindowMode.Fullscreen : WindowMode.Borderless;
        }

        if (hasCaption)
        {
            return WindowMode.Windowed;
        }

        return WindowMode.Borderless;
    }

    /// <summary>
    /// ウィンドウ一覧に含めるべき対象かを判定します。
    /// </summary>
    public static bool ShouldIncludeWindow(
        string title,
        string processName,
        long style,
        long exStyle,
        RectBounds bounds,
        int currentProcessId,
        int windowProcessId,
        bool isMinimized = false,
        bool includeAll = false)
    {
        if (windowProcessId == currentProcessId)
            return false;

        if ((style & NativeConstants.WS_CHILD) != 0)
            return false;

        if (includeAll)
        {
            return isMinimized || (bounds.Width >= 80 && bounds.Height >= 40);
        }

        if (ExcludedProcessNames.Contains(processName))
            return false;

        if ((exStyle & NativeConstants.WS_EX_TOOLWINDOW) != 0)
            return false;

        if ((exStyle & NativeConstants.WS_EX_NOACTIVATE) != 0)
            return false;

        var isLargeWindow = bounds.Width >= 640 && bounds.Height >= 480;
        var hasAppOrPopup = (style & NativeConstants.WS_POPUP) != 0 || (exStyle & NativeConstants.WS_EX_APPWINDOW) != 0;
        if (string.IsNullOrWhiteSpace(title) && !(isLargeWindow && hasAppOrPopup) && !isMinimized)
            return false;

        // 最小化中のウィンドウはWindows仕様上 160x28 になるためサイズチェックをスキップ
        if (!isMinimized && (bounds.Width < 120 || bounds.Height < 90))
            return false;

        return true;
    }
}
