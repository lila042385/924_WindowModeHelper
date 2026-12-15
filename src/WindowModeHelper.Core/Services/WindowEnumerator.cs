using System.Diagnostics;
using System.Text;
using WindowModeHelper.Core.Logic;
using WindowModeHelper.Core.Models;
using WindowModeHelper.Core.Native;

namespace WindowModeHelper.Core.Services;

/// <summary>
/// 現在開いているトップレベルウィンドウを列挙します。
/// </summary>
public sealed class WindowEnumerator
{
    private readonly MonitorService _monitorService;

    public WindowEnumerator(MonitorService monitorService)
    {
        _monitorService = monitorService;
    }

    /// <summary>
    /// 操作対象となり得る起動中ウィンドウの一覧を取得します。
    /// </summary>
    public IReadOnlyList<WindowInfo> GetOpenWindows(bool includeAll = false)
    {
        var currentPid = Environment.ProcessId;
        var results = new List<WindowInfo>();

        NativeMethods.EnumWindows((hwnd, _) =>
        {
            if (!NativeMethods.IsWindowVisible(hwnd))
                return true;

            // DWMでクローク（非表示UWP等）されているウィンドウは除外（すべて表示時は含める）
            if (!includeAll &&
                NativeMethods.DwmGetWindowAttribute(hwnd, NativeConstants.DWMWA_CLOAKED, out var cloaked, sizeof(int)) == 0 &&
                cloaked != 0)
                return true;

            var length = NativeMethods.GetWindowTextLength(hwnd);
            var title = string.Empty;
            if (length > 0)
            {
                var sb = new StringBuilder(length + 1);
                NativeMethods.GetWindowText(hwnd, sb, sb.Capacity);
                title = sb.ToString();
            }

            NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
            if (pid <= 0)
                return true;

            if (!NativeMethods.GetWindowRect(hwnd, out var rect))
                return true;

            var isMinimized = NativeMethods.IsIconic(hwnd);
            var bounds = new RectBounds(rect.Left, rect.Top, rect.Right, rect.Bottom);
            var style = NativeMethods.GetWindowLongPtr(hwnd, NativeConstants.GWL_STYLE);
            var exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeConstants.GWL_EXSTYLE);

            var processName = string.Empty;
            string? exePath = null;
            try
            {
                using var proc = Process.GetProcessById(pid);
                processName = proc.ProcessName;
                exePath = TryGetMainModulePath(proc);
            }
            catch
            {
                return true;
            }

            if (!WindowStyleHelper.ShouldIncludeWindow(title, processName, style, exStyle, bounds, currentPid, pid, isMinimized, includeAll))
                return true;

            var displayTitle = string.IsNullOrWhiteSpace(title)
                ? $"(タイトルなし) [{processName}]"
                : title;

            var clientBounds = bounds;
            if (NativeMethods.GetClientRect(hwnd, out var clientRect))
            {
                clientBounds = new RectBounds(0, 0, clientRect.Right - clientRect.Left, clientRect.Bottom - clientRect.Top);
            }

            var monitor = _monitorService.GetMonitorForWindow(hwnd);
            var estimatedMode = monitor is not null
                ? WindowStyleHelper.EstimateWindowMode(style, exStyle, bounds, monitor.Bounds)
                : WindowMode.Unknown;

            results.Add(new WindowInfo(
                hwnd,
                displayTitle,
                processName,
                pid,
                exePath,
                bounds,
                clientBounds,
                estimatedMode,
                monitor?.Handle ?? 0,
                isMinimized));

            return true;
        }, 0);

        return results
            .OrderBy(w => w.ProcessName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(w => w.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string? TryGetMainModulePath(Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch
        {
            return null;
        }
    }
}
