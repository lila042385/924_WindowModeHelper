using System.Collections.Concurrent;
using WindowModeHelper.Core.Logic;
using WindowModeHelper.Core.Models;
using WindowModeHelper.Core.Native;

namespace WindowModeHelper.Core.Services;

/// <summary>
/// 強制モードを継続監視し、ゲーム側がスタイルやサイズを元に戻した場合に再適用します。
/// </summary>
public sealed class WindowWatchService : IDisposable
{
    private sealed record WatchEntry(nint Handle, WindowMode Mode, WindowApplyOptions Options);

    private readonly WindowModeService _windowModeService;
    private readonly MonitorService _monitorService;
    private readonly ConcurrentDictionary<nint, WatchEntry> _watched = new();
    private readonly System.Threading.Timer _timer;
    private int _isTicking;

    public event Action<nint, string>? WatchEventOccurred;

    public WindowWatchService(WindowModeService windowModeService, MonitorService monitorService)
    {
        _windowModeService = windowModeService;
        _monitorService = monitorService;
        _timer = new System.Threading.Timer(OnTick, null, TimeSpan.FromMilliseconds(800), TimeSpan.FromMilliseconds(800));
    }

    public bool IsWatching(nint hwnd) => _watched.ContainsKey(hwnd);

    public void SetWatch(nint hwnd, WindowMode mode, WindowApplyOptions options)
    {
        _watched[hwnd] = new WatchEntry(hwnd, mode, options);
    }

    public void RemoveWatch(nint hwnd)
    {
        _watched.TryRemove(hwnd, out _);
    }

    public void ClearAll()
    {
        _watched.Clear();
    }

    private void OnTick(object? state)
    {
        if (Interlocked.Exchange(ref _isTicking, 1) == 1)
            return;

        try
        {
            foreach (var entry in _watched.Values.ToArray())
            {
                if (!NativeMethods.IsWindow(entry.Handle))
                {
                    _watched.TryRemove(entry.Handle, out _);
                    // プロセス終了時に解像度変更等が残っていれば復元
                    _windowModeService.RestoreWindow(entry.Handle);
                    WatchEventOccurred?.Invoke(entry.Handle, "監視対象ウィンドウが終了したため監視を解除しました。");
                    continue;
                }

                if (NativeMethods.IsIconic(entry.Handle))
                    continue;

                if (NeedsReapply(entry))
                {
                    _windowModeService.ApplyMode(entry.Handle, entry.Mode, entry.Options);
                }
            }
        }
        finally
        {
            Interlocked.Exchange(ref _isTicking, 0);
        }
    }

    private bool NeedsReapply(WatchEntry entry)
    {
        var style = NativeMethods.GetWindowLongPtr(entry.Handle, NativeConstants.GWL_STYLE);
        var exStyle = NativeMethods.GetWindowLongPtr(entry.Handle, NativeConstants.GWL_EXSTYLE);
        if (!NativeMethods.GetWindowRect(entry.Handle, out var rect))
            return false;

        var bounds = new RectBounds(rect.Left, rect.Top, rect.Right, rect.Bottom);
        var monitor = _monitorService.GetMonitorByHandle(entry.Options.TargetMonitorHandle)
                      ?? _monitorService.GetMonitorForWindow(entry.Handle);
        if (monitor is null)
            return false;

        var estimated = WindowStyleHelper.EstimateWindowMode(style, exStyle, bounds, monitor.Bounds);
        if (estimated != entry.Mode)
            return true;

        if (entry.Mode is WindowMode.Borderless or WindowMode.Fullscreen)
        {
            return Math.Abs(bounds.Left - monitor.Bounds.Left) > 4 ||
                   Math.Abs(bounds.Top - monitor.Bounds.Top) > 4 ||
                   Math.Abs(bounds.Width - monitor.Bounds.Width) > 8 ||
                   Math.Abs(bounds.Height - monitor.Bounds.Height) > 8;
        }

        return false;
    }

    public void Dispose()
    {
        _timer.Dispose();
    }
}
