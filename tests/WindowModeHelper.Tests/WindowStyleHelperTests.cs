using WindowModeHelper.Core.Logic;
using WindowModeHelper.Core.Models;

namespace WindowModeHelper.Tests;

public class WindowStyleHelperTests
{
    private const long WS_CAPTION = 0x00C00000L;
    private const long WS_THICKFRAME = 0x00040000L;
    private const long WS_POPUP = 0x80000000L;
    private const long WS_CHILD = 0x40000000L;
    private const long WS_VISIBLE = 0x10000000L;
    private const long WS_EX_TOPMOST = 0x00000008L;
    private const long WS_EX_TOOLWINDOW = 0x00000080L;
    private const long WS_EX_WINDOWEDGE = 0x00000100L;

    [Fact]
    public void ComputeWindowedStyle_RemovesPopupAndTopMost_AndAddsFrameStyles()
    {
        var (style, exStyle) = WindowStyleHelper.ComputeWindowedStyle(WS_POPUP | WS_VISIBLE, WS_EX_TOPMOST);

        Assert.Equal(0, style & WS_POPUP);
        Assert.Equal(WS_CAPTION, style & WS_CAPTION);
        Assert.Equal(WS_THICKFRAME, style & WS_THICKFRAME);
        Assert.Equal(0, exStyle & WS_EX_TOPMOST);
    }

    [Fact]
    public void ComputeBorderlessStyle_RemovesFrameStyles_AndRespectsTopMostFlag()
    {
        var (style, exStyleNormal) = WindowStyleHelper.ComputeBorderlessStyle(
            WS_CAPTION | WS_THICKFRAME | WS_VISIBLE,
            WS_EX_WINDOWEDGE | WS_EX_TOPMOST,
            topMost: false);

        Assert.Equal(0, style & WS_CAPTION);
        Assert.Equal(0, style & WS_THICKFRAME);
        Assert.Equal(WS_POPUP, style & WS_POPUP);
        Assert.Equal(0, exStyleNormal & WS_EX_WINDOWEDGE);
        Assert.Equal(0, exStyleNormal & WS_EX_TOPMOST);

        var (_, exStyleTopMost) = WindowStyleHelper.ComputeBorderlessStyle(WS_VISIBLE, 0, topMost: true);
        Assert.Equal(WS_EX_TOPMOST, exStyleTopMost & WS_EX_TOPMOST);
    }

    [Fact]
    public void CalculateCenteredRect_CentersInMonitorAndClampsOversizedWindow()
    {
        var monitorArea = new RectBounds(1920, 0, 3840, 1080);

        var centered = WindowStyleHelper.CalculateCenteredRect(monitorArea, 1280, 720);
        Assert.Equal(1920 + 320, centered.Left);
        Assert.Equal(180, centered.Top);
        Assert.Equal(1280, centered.Width);
        Assert.Equal(720, centered.Height);

        var clamped = WindowStyleHelper.CalculateCenteredRect(monitorArea, 5000, 3000);
        Assert.Equal(1920, clamped.Left);
        Assert.Equal(0, clamped.Top);
        Assert.Equal(1920, clamped.Width);
        Assert.Equal(1080, clamped.Height);
    }

    [Fact]
    public void EstimateWindowMode_DetectsWindowedBorderlessAndFullscreen()
    {
        var monitor = new RectBounds(0, 0, 1920, 1080);

        var windowed = WindowStyleHelper.EstimateWindowMode(WS_CAPTION, 0, new RectBounds(100, 100, 1380, 820), monitor);
        var borderless = WindowStyleHelper.EstimateWindowMode(WS_POPUP, 0, monitor, monitor);
        var fullscreen = WindowStyleHelper.EstimateWindowMode(WS_POPUP, WS_EX_TOPMOST, monitor, monitor);

        Assert.Equal(WindowMode.Windowed, windowed);
        Assert.Equal(WindowMode.Borderless, borderless);
        Assert.Equal(WindowMode.Fullscreen, fullscreen);
    }

    [Fact]
    public void ShouldIncludeWindow_FiltersOutSelfEmptyToolAndSystemWindows()
    {
        var validBounds = new RectBounds(0, 0, 1280, 720);

        Assert.True(WindowStyleHelper.ShouldIncludeWindow("My Steam Game", "game", WS_VISIBLE, 0, validBounds, 100, 200));
        Assert.False(WindowStyleHelper.ShouldIncludeWindow("My App", "WindowModeHelper", WS_VISIBLE, 0, validBounds, 100, 100));
        Assert.False(WindowStyleHelper.ShouldIncludeWindow("", "game", WS_VISIBLE, 0, validBounds, 100, 200));
        Assert.False(WindowStyleHelper.ShouldIncludeWindow("Overlay", "TextInputHost", WS_VISIBLE, 0, validBounds, 100, 200));
        Assert.False(WindowStyleHelper.ShouldIncludeWindow("Child", "game", WS_CHILD, 0, validBounds, 100, 200));
        Assert.False(WindowStyleHelper.ShouldIncludeWindow("Tool", "game", WS_VISIBLE, WS_EX_TOOLWINDOW, validBounds, 100, 200));
        Assert.False(WindowStyleHelper.ShouldIncludeWindow("Tiny", "game", WS_VISIBLE, 0, new RectBounds(0, 0, 50, 50), 100, 200));
    }

    [Fact]
    public void HotkeyBinding_FormatsDisplayTextAndDefaults()
    {
        var defaults = HotkeyBinding.CreateDefaults();
        Assert.Equal(4, defaults.Count);
        Assert.Equal("Ctrl+Alt+1", defaults[0].DisplayText);

        var custom = new HotkeyBinding(HotkeyAction.Fullscreen, true, false, true, 0x70, "F1");
        Assert.Equal("Ctrl+Shift+F1", custom.DisplayText);

        var empty = new HotkeyBinding(HotkeyAction.Restore, false, false, false, 0, string.Empty);
        Assert.Equal("未設定", empty.DisplayText);
    }

    [Fact]
    public void ShouldIncludeWindow_IncludesMinimizedAndLargeTitlelessGames()
    {
        var minimizedBounds = new RectBounds(-32000, -32000, -31840, -31972); // 160x28
        Assert.True(WindowStyleHelper.ShouldIncludeWindow("60 Parsecs!", "60Parsecs", WS_VISIBLE, 0, minimizedBounds, 100, 200, isMinimized: true));

        var largeBounds = new RectBounds(0, 0, 1920, 1080);
        Assert.True(WindowStyleHelper.ShouldIncludeWindow("", "UnityGame", WS_VISIBLE | WS_POPUP, 0, largeBounds, 100, 200));
    }
}
