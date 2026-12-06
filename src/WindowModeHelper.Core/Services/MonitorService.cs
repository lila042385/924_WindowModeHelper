using System.Runtime.InteropServices;
using WindowModeHelper.Core.Models;
using WindowModeHelper.Core.Native;

namespace WindowModeHelper.Core.Services;

/// <summary>
/// マルチモニター情報およびディスプレイ解像度の一時変更を管理します。
/// </summary>
public sealed class MonitorService
{
    /// <summary>
    /// 接続されているすべてのモニター情報を取得します（プライマリが先頭）。
    /// </summary>
    public IReadOnlyList<MonitorInfoItem> GetMonitors()
    {
        var monitors = new List<MonitorInfoItem>();

        NativeMethods.EnumDisplayMonitors(
            0,
            0,
            (nint hMonitor, nint hdcMonitor, ref NativeMethods.RECT lprcMonitor, nint dwData) =>
            {
                var info = new NativeMethods.MONITORINFOEX
                {
                    cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEX>()
                };

                if (NativeMethods.GetMonitorInfo(hMonitor, ref info))
                {
                    var isPrimary = (info.dwFlags & NativeConstants.MONITORINFOF_PRIMARY) != 0;
                    var bounds = new RectBounds(info.rcMonitor.Left, info.rcMonitor.Top, info.rcMonitor.Right, info.rcMonitor.Bottom);
                    var workArea = new RectBounds(info.rcWork.Left, info.rcWork.Top, info.rcWork.Right, info.rcWork.Bottom);
                    var index = monitors.Count + 1;
                    var primaryTag = isPrimary ? " [プライマリ]" : "";
                    var displayName = $"モニター {index}{primaryTag} ({bounds.Width}x{bounds.Height})";

                    monitors.Add(new MonitorInfoItem(
                        hMonitor,
                        info.szDevice,
                        displayName,
                        isPrimary,
                        bounds,
                        workArea));
                }

                return true;
            },
            0);

        return monitors
            .OrderByDescending(m => m.IsPrimary)
            .ThenBy(m => m.Bounds.Left)
            .ToList();
    }

    /// <summary>
    /// 指定されたウィンドウが現在表示されているモニターを取得します。
    /// </summary>
    public MonitorInfoItem? GetMonitorForWindow(nint hwnd)
    {
        var hMonitor = NativeMethods.MonitorFromWindow(hwnd, NativeConstants.MONITOR_DEFAULTTONEAREST);
        return GetMonitorByHandle(hMonitor) ?? GetMonitors().FirstOrDefault();
    }

    /// <summary>
    /// 指定されたハンドルに一致するモニターを取得します。
    /// </summary>
    public MonitorInfoItem? GetMonitorByHandle(nint? hMonitor)
    {
        if (hMonitor is null or 0)
            return null;

        var info = new NativeMethods.MONITORINFOEX
        {
            cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEX>()
        };

        if (!NativeMethods.GetMonitorInfo(hMonitor.Value, ref info))
            return null;

        var isPrimary = (info.dwFlags & NativeConstants.MONITORINFOF_PRIMARY) != 0;
        var bounds = new RectBounds(info.rcMonitor.Left, info.rcMonitor.Top, info.rcMonitor.Right, info.rcMonitor.Bottom);
        var workArea = new RectBounds(info.rcWork.Left, info.rcWork.Top, info.rcWork.Right, info.rcWork.Bottom);
        var primaryTag = isPrimary ? " [プライマリ]" : "";

        return new MonitorInfoItem(
            hMonitor.Value,
            info.szDevice,
            $"{info.szDevice}{primaryTag} ({bounds.Width}x{bounds.Height})",
            isPrimary,
            bounds,
            workArea);
    }

    /// <summary>
    /// 指定モニターの現在のディスプレイ解像度を取得します。
    /// </summary>
    public DisplayModeInfo? GetCurrentDisplayMode(string deviceName)
    {
        var devMode = CreateDevMode();
        if (!NativeMethods.EnumDisplaySettingsEx(deviceName, NativeConstants.ENUM_CURRENT_SETTINGS, ref devMode, 0))
            return null;

        return new DisplayModeInfo(
            devMode.dmPelsWidth,
            devMode.dmPelsHeight,
            devMode.dmBitsPerPel,
            devMode.dmDisplayFrequency);
    }

    /// <summary>
    /// 指定モニターの解像度を一時的に変更します（CDS_FULLSCREEN）。
    /// </summary>
    public bool TryChangeResolution(string deviceName, int targetWidth, int targetHeight, out DisplayModeInfo? originalMode)
    {
        originalMode = GetCurrentDisplayMode(deviceName);
        if (originalMode is null)
            return false;

        if (originalMode.Width == targetWidth && originalMode.Height == targetHeight)
        {
            originalMode = null;
            return true;
        }

        NativeMethods.DEVMODE? bestMatch = null;
        var i = 0;
        while (true)
        {
            var candidate = CreateDevMode();
            if (!NativeMethods.EnumDisplaySettingsEx(deviceName, i++, ref candidate, 0))
                break;

            if (candidate.dmPelsWidth != targetWidth || candidate.dmPelsHeight != targetHeight)
                continue;

            if (bestMatch is null)
            {
                bestMatch = candidate;
                continue;
            }

            // 現在の色深度とリフレッシュレートに最も近いモードを優先
            var currentScore = Math.Abs(bestMatch.Value.dmDisplayFrequency - originalMode.DisplayFrequency)
                             + Math.Abs(bestMatch.Value.dmBitsPerPel - originalMode.BitsPerPel) * 10;
            var candidateScore = Math.Abs(candidate.dmDisplayFrequency - originalMode.DisplayFrequency)
                               + Math.Abs(candidate.dmBitsPerPel - originalMode.BitsPerPel) * 10;

            if (candidateScore < currentScore)
                bestMatch = candidate;
        }

        if (bestMatch is null)
        {
            originalMode = null;
            return false;
        }

        var applyMode = bestMatch.Value;
        applyMode.dmFields = NativeConstants.DM_PELSWIDTH | NativeConstants.DM_PELSHEIGHT | NativeConstants.DM_BITSPERPEL | NativeConstants.DM_DISPLAYFREQUENCY;
        var result = NativeMethods.ChangeDisplaySettingsEx(deviceName, ref applyMode, 0, NativeConstants.CDS_FULLSCREEN, 0);
        if (result == NativeConstants.DISP_CHANGE_SUCCESSFUL)
            return true;

        originalMode = null;
        return false;
    }

    /// <summary>
    /// 変更したディスプレイ解像度を元の設定に戻します。
    /// </summary>
    public bool RestoreDisplayMode(string deviceName, DisplayModeInfo originalMode)
    {
        var devMode = CreateDevMode();
        devMode.dmPelsWidth = originalMode.Width;
        devMode.dmPelsHeight = originalMode.Height;
        devMode.dmBitsPerPel = originalMode.BitsPerPel;
        devMode.dmDisplayFrequency = originalMode.DisplayFrequency;
        devMode.dmFields = NativeConstants.DM_PELSWIDTH | NativeConstants.DM_PELSHEIGHT | NativeConstants.DM_BITSPERPEL | NativeConstants.DM_DISPLAYFREQUENCY;

        var result = NativeMethods.ChangeDisplaySettingsEx(deviceName, ref devMode, 0, 0, 0);
        if (result == NativeConstants.DISP_CHANGE_SUCCESSFUL)
            return true;

        // フォールバックとしてレジストリ保存値でリセット
        return NativeMethods.ChangeDisplaySettingsEx(deviceName, 0, 0, 0, 0) == NativeConstants.DISP_CHANGE_SUCCESSFUL;
    }

    private static NativeMethods.DEVMODE CreateDevMode() =>
        new()
        {
            dmSize = (ushort)Marshal.SizeOf<NativeMethods.DEVMODE>(),
            dmDeviceName = string.Empty,
            dmFormName = string.Empty
        };
}
