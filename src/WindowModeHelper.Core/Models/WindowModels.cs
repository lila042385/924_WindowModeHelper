namespace WindowModeHelper.Core.Models;

/// <summary>
/// ウィンドウの表示モード。
/// </summary>
public enum WindowMode
{
    Unknown = 0,
    Windowed = 1,
    Borderless = 2,
    Fullscreen = 3
}

/// <summary>
/// 矩形座標（ピクセル単位）。
/// </summary>
public readonly record struct RectBounds(int Left, int Top, int Right, int Bottom)
{
    public int Width => Math.Max(0, Right - Left);
    public int Height => Math.Max(0, Bottom - Top);
}

/// <summary>
/// ディスプレイ解像度とリフレッシュレートの情報。
/// </summary>
public sealed record DisplayModeInfo(
    int Width,
    int Height,
    int BitsPerPel,
    int DisplayFrequency);

/// <summary>
/// 列挙されたウィンドウの情報。
/// </summary>
public sealed record WindowInfo(
    nint Handle,
    string Title,
    string ProcessName,
    int ProcessId,
    string? ExecutablePath,
    RectBounds Bounds,
    RectBounds ClientBounds,
    WindowMode EstimatedMode,
    nint MonitorHandle,
    bool IsMinimized = false);

/// <summary>
/// モニター情報。
/// </summary>
public sealed record MonitorInfoItem(
    nint Handle,
    string DeviceName,
    string DisplayName,
    bool IsPrimary,
    RectBounds Bounds,
    RectBounds WorkArea)
{
    public int Width => Bounds.Width;
    public int Height => Bounds.Height;

    public override string ToString() => DisplayName;
}

/// <summary>
/// モード適用時のオプション。
/// </summary>
public sealed record WindowApplyOptions(
    int WindowedWidth = 1280,
    int WindowedHeight = 720,
    bool UseClientSizeForWindowed = true,
    bool CenterWindow = true,
    bool ChangeDisplayResolutionOnFullscreen = true,
    bool KeepTopMostOnFullscreen = true,
    nint? TargetMonitorHandle = null);

/// <summary>
/// 変換前のウィンドウおよびディスプレイ状態のスナップショット。
/// </summary>
public sealed record WindowStateSnapshot(
    nint Handle,
    long OriginalStyle,
    long OriginalExStyle,
    RectBounds OriginalBounds,
    bool WasMaximized,
    string? ChangedMonitorDeviceName = null,
    DisplayModeInfo? OriginalDisplayMode = null);
