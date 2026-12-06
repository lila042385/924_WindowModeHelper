using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using WindowModeHelper.Core.Logic;
using WindowModeHelper.Core.Models;
using WindowModeHelper.Core.Native;

namespace WindowModeHelper.Core.Services;

/// <summary>
/// ウィンドウのモード切替（ウィンドウ化 / 仮想ウィンドウ化 / フルスクリーン化）および復元を担当します。
/// </summary>
public sealed class WindowModeService
{
    private readonly MonitorService _monitorService;
    private readonly ConcurrentDictionary<nint, WindowStateSnapshot> _snapshots = new();

    public WindowModeService(MonitorService monitorService)
    {
        _monitorService = monitorService;
    }

    /// <summary>
    /// 指定ウィンドウにスナップショットが保存されているか確認します。
    /// </summary>
    public bool HasSnapshot(nint hwnd) => _snapshots.ContainsKey(hwnd);

    /// <summary>
    /// 指定ウィンドウに表示モードを適用します。
    /// </summary>
    public (bool Success, string Message) ApplyMode(nint hwnd, WindowMode mode, WindowApplyOptions options)
    {
        if (!NativeMethods.IsWindow(hwnd))
            return (false, "対象のウィンドウが見つかりません（終了した可能性があります）。");

        if (mode == WindowMode.Unknown)
            return (false, "無効な表示モードが指定されました。");

        // 最小化されている場合は元の状態に戻す
        if (NativeMethods.IsIconic(hwnd))
        {
            NativeMethods.ShowWindow(hwnd, NativeConstants.SW_RESTORE);
        }

        // 初回変更前にスナップショットを保存
        EnsureSnapshot(hwnd);

        var targetMonitor = _monitorService.GetMonitorByHandle(options.TargetMonitorHandle)
                            ?? _monitorService.GetMonitorForWindow(hwnd);
        if (targetMonitor is null)
            return (false, "対象モニター情報を取得できませんでした。");

        var currentStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeConstants.GWL_STYLE);
        var currentExStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeConstants.GWL_EXSTYLE);

        return mode switch
        {
            WindowMode.Windowed => ApplyWindowed(hwnd, currentStyle, currentExStyle, targetMonitor, options),
            WindowMode.Borderless => ApplyBorderless(hwnd, currentStyle, currentExStyle, targetMonitor),
            WindowMode.Fullscreen => ApplyFullscreen(hwnd, currentStyle, currentExStyle, targetMonitor, options),
            _ => (false, "未対応のモードです。")
        };
    }

    /// <summary>
    /// 変更前のウィンドウ状態・ディスプレイ解像度に復元します。
    /// </summary>
    public (bool Success, string Message) RestoreWindow(nint hwnd)
    {
        if (!_snapshots.TryRemove(hwnd, out var snapshot))
            return (false, "復元可能な履歴がありません。");

        // ディスプレイ解像度を変更していた場合は先に復元
        if (!string.IsNullOrEmpty(snapshot.ChangedMonitorDeviceName) && snapshot.OriginalDisplayMode is not null)
        {
            _monitorService.RestoreDisplayMode(snapshot.ChangedMonitorDeviceName, snapshot.OriginalDisplayMode);
        }

        if (!NativeMethods.IsWindow(hwnd))
            return (true, "対象ウィンドウはすでに終了していたため、ディスプレイ設定のみ復元しました。");

        if (NativeMethods.IsIconic(hwnd))
        {
            NativeMethods.ShowWindow(hwnd, NativeConstants.SW_RESTORE);
        }

        NativeMethods.SetWindowLongPtr(hwnd, NativeConstants.GWL_STYLE, snapshot.OriginalStyle);
        NativeMethods.SetWindowLongPtr(hwnd, NativeConstants.GWL_EXSTYLE, snapshot.OriginalExStyle);

        var insertAfter = (snapshot.OriginalExStyle & NativeConstants.WS_EX_TOPMOST) != 0
            ? NativeConstants.HWND_TOPMOST
            : NativeConstants.HWND_NOTOPMOST;

        NativeMethods.SetWindowPos(
            hwnd,
            insertAfter,
            snapshot.OriginalBounds.Left,
            snapshot.OriginalBounds.Top,
            snapshot.OriginalBounds.Width,
            snapshot.OriginalBounds.Height,
            NativeConstants.SWP_FRAMECHANGED | NativeConstants.SWP_SHOWWINDOW | NativeConstants.SWP_NOACTIVATE);

        if (snapshot.WasMaximized)
        {
            NativeMethods.ShowWindow(hwnd, NativeConstants.SW_SHOW);
        }

        return (true, "元のウィンドウ状態に復元しました。");
    }

    /// <summary>
    /// 保持しているすべてのスナップショット（特に変更したディスプレイ解像度）を復元します。
    /// </summary>
    public void RestoreAll()
    {
        foreach (var hwnd in _snapshots.Keys.ToList())
        {
            RestoreWindow(hwnd);
        }
    }

    /// <summary>
    /// 対象ウィンドウをアクティブにし、Alt+Enter キー入力を送信します。
    /// </summary>
    public (bool Success, string Message) SendAltEnter(nint hwnd)
    {
        if (!NativeMethods.IsWindow(hwnd))
            return (false, "対象のウィンドウが見つかりません。");

        if (NativeMethods.IsIconic(hwnd))
            NativeMethods.ShowWindow(hwnd, NativeConstants.SW_RESTORE);

        NativeMethods.SetForegroundWindow(hwnd);
        Thread.Sleep(60);

        var inputs = new NativeMethods.INPUT[]
        {
            CreateKeyInput(NativeConstants.VK_MENU, isKeyUp: false),
            CreateKeyInput(NativeConstants.VK_RETURN, isKeyUp: false),
            CreateKeyInput(NativeConstants.VK_RETURN, isKeyUp: true),
            CreateKeyInput(NativeConstants.VK_MENU, isKeyUp: true)
        };

        var sent = NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.INPUT>());
        return sent == inputs.Length
            ? (true, "対象ウィンドウへ Alt+Enter を送信しました。")
            : (false, "Alt+Enter の送信に失敗しました（管理者権限が必要なゲームの可能性があります）。");
    }

    private (bool Success, string Message) ApplyWindowed(
        nint hwnd,
        long currentStyle,
        long currentExStyle,
        MonitorInfoItem monitor,
        WindowApplyOptions options)
    {
        RestoreDisplayIfNeeded(hwnd);

        var (newStyle, newExStyle) = WindowStyleHelper.ComputeWindowedStyle(currentStyle, currentExStyle);
        NativeMethods.SetWindowLongPtr(hwnd, NativeConstants.GWL_STYLE, newStyle);
        NativeMethods.SetWindowLongPtr(hwnd, NativeConstants.GWL_EXSTYLE, newExStyle);

        var targetWidth = options.WindowedWidth;
        var targetHeight = options.WindowedHeight;

        if (options.UseClientSizeForWindowed)
        {
            var rect = new NativeMethods.RECT { Left = 0, Top = 0, Right = targetWidth, Bottom = targetHeight };
            var dpi = NativeMethods.GetDpiForWindow(hwnd);
            var adjusted = dpi > 0
                ? NativeMethods.AdjustWindowRectExForDpi(ref rect, unchecked((uint)newStyle), false, unchecked((uint)newExStyle), dpi)
                : NativeMethods.AdjustWindowRectEx(ref rect, unchecked((uint)newStyle), false, unchecked((uint)newExStyle));

            if (adjusted)
            {
                targetWidth = rect.Right - rect.Left;
                targetHeight = rect.Bottom - rect.Top;
            }
        }

        RectBounds targetRect;
        if (options.CenterWindow)
        {
            targetRect = WindowStyleHelper.CalculateCenteredRect(monitor.WorkArea, targetWidth, targetHeight);
        }
        else
        {
            NativeMethods.GetWindowRect(hwnd, out var currentRect);
            targetRect = new RectBounds(
                currentRect.Left,
                currentRect.Top,
                currentRect.Left + targetWidth,
                currentRect.Top + targetHeight);
        }

        var ok = NativeMethods.SetWindowPos(
            hwnd,
            NativeConstants.HWND_NOTOPMOST,
            targetRect.Left,
            targetRect.Top,
            targetRect.Width,
            targetRect.Height,
            NativeConstants.SWP_FRAMECHANGED | NativeConstants.SWP_SHOWWINDOW | NativeConstants.SWP_NOACTIVATE);

        return ok
            ? (true, $"ウィンドウ化を適用しました ({options.WindowedWidth}x{options.WindowedHeight})。")
            : (false, "ウィンドウ化に失敗しました（管理者権限で起動しているゲームの可能性があります）。");
    }

    private (bool Success, string Message) ApplyBorderless(
        nint hwnd,
        long currentStyle,
        long currentExStyle,
        MonitorInfoItem monitor)
    {
        RestoreDisplayIfNeeded(hwnd);

        var (newStyle, newExStyle) = WindowStyleHelper.ComputeBorderlessStyle(currentStyle, currentExStyle, topMost: false);
        NativeMethods.SetWindowLongPtr(hwnd, NativeConstants.GWL_STYLE, newStyle);
        NativeMethods.SetWindowLongPtr(hwnd, NativeConstants.GWL_EXSTYLE, newExStyle);

        var ok = NativeMethods.SetWindowPos(
            hwnd,
            NativeConstants.HWND_NOTOPMOST,
            monitor.Bounds.Left,
            monitor.Bounds.Top,
            monitor.Bounds.Width,
            monitor.Bounds.Height,
            NativeConstants.SWP_FRAMECHANGED | NativeConstants.SWP_SHOWWINDOW | NativeConstants.SWP_NOACTIVATE);

        return ok
            ? (true, $"仮想ウィンドウ（ボーダレス）を適用しました ({monitor.Bounds.Width}x{monitor.Bounds.Height})。")
            : (false, "仮想ウィンドウ化に失敗しました（管理者権限が必要な場合があります）。");
    }

    private (bool Success, string Message) ApplyFullscreen(
        nint hwnd,
        long currentStyle,
        long currentExStyle,
        MonitorInfoItem monitor,
        WindowApplyOptions options)
    {
        var activeMonitor = monitor;
        var resolutionNote = string.Empty;

        if (options.ChangeDisplayResolutionOnFullscreen &&
            NativeMethods.GetClientRect(hwnd, out var clientRect))
        {
            var clientWidth = clientRect.Right - clientRect.Left;
            var clientHeight = clientRect.Bottom - clientRect.Top;

            if (clientWidth >= 640 && clientHeight >= 480 &&
                (clientWidth != monitor.Bounds.Width || clientHeight != monitor.Bounds.Height))
            {
                if (_monitorService.TryChangeResolution(monitor.DeviceName, clientWidth, clientHeight, out var originalDisplayMode) &&
                    originalDisplayMode is not null)
                {
                    if (_snapshots.TryGetValue(hwnd, out var existing))
                    {
                        _snapshots[hwnd] = existing with
                        {
                            ChangedMonitorDeviceName = monitor.DeviceName,
                            OriginalDisplayMode = existing.OriginalDisplayMode ?? originalDisplayMode
                        };
                    }

                    activeMonitor = _monitorService.GetMonitorByHandle(monitor.Handle) ?? monitor;
                    resolutionNote = $" [解像度一時変更: {clientWidth}x{clientHeight}]";
                }
            }
        }

        var (newStyle, newExStyle) = WindowStyleHelper.ComputeBorderlessStyle(
            currentStyle,
            currentExStyle,
            topMost: options.KeepTopMostOnFullscreen);

        NativeMethods.SetWindowLongPtr(hwnd, NativeConstants.GWL_STYLE, newStyle);
        NativeMethods.SetWindowLongPtr(hwnd, NativeConstants.GWL_EXSTYLE, newExStyle);

        var insertAfter = options.KeepTopMostOnFullscreen
            ? NativeConstants.HWND_TOPMOST
            : NativeConstants.HWND_TOP;

        var ok = NativeMethods.SetWindowPos(
            hwnd,
            insertAfter,
            activeMonitor.Bounds.Left,
            activeMonitor.Bounds.Top,
            activeMonitor.Bounds.Width,
            activeMonitor.Bounds.Height,
            NativeConstants.SWP_FRAMECHANGED | NativeConstants.SWP_SHOWWINDOW);

        if (ok)
        {
            NativeMethods.SetForegroundWindow(hwnd);
            return (true, $"フルスクリーンを適用しました ({activeMonitor.Bounds.Width}x{activeMonitor.Bounds.Height}){resolutionNote}。");
        }

        return (false, "フルスクリーン化に失敗しました（管理者権限が必要な場合があります）。");
    }

    private void EnsureSnapshot(nint hwnd)
    {
        if (_snapshots.ContainsKey(hwnd))
            return;

        var style = NativeMethods.GetWindowLongPtr(hwnd, NativeConstants.GWL_STYLE);
        var exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeConstants.GWL_EXSTYLE);
        NativeMethods.GetWindowRect(hwnd, out var rect);
        var wasMaximized = NativeMethods.IsZoomed(hwnd);

        _snapshots.TryAdd(hwnd, new WindowStateSnapshot(
            hwnd,
            style,
            exStyle,
            new RectBounds(rect.Left, rect.Top, rect.Right, rect.Bottom),
            wasMaximized));
    }

    private void RestoreDisplayIfNeeded(nint hwnd)
    {
        if (!_snapshots.TryGetValue(hwnd, out var snapshot))
            return;

        if (!string.IsNullOrEmpty(snapshot.ChangedMonitorDeviceName) && snapshot.OriginalDisplayMode is not null)
        {
            _monitorService.RestoreDisplayMode(snapshot.ChangedMonitorDeviceName, snapshot.OriginalDisplayMode);
            _snapshots[hwnd] = snapshot with
            {
                ChangedMonitorDeviceName = null,
                OriginalDisplayMode = null
            };
        }
    }

    private static NativeMethods.INPUT CreateKeyInput(ushort vk, bool isKeyUp) =>
        new()
        {
            type = NativeConstants.INPUT_KEYBOARD,
            U = new NativeMethods.InputUnion
            {
                ki = new NativeMethods.KEYBDINPUT
                {
                    wVk = vk,
                    dwFlags = isKeyUp ? NativeConstants.KEYEVENTF_KEYUP : 0
                }
            }
        };
}
