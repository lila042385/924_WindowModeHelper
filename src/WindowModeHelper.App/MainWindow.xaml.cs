using System.Collections.Concurrent;
using System.ComponentModel;
using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WindowModeHelper.App.Services;
using WindowModeHelper.Core.Models;
using WindowModeHelper.Core.Services;

namespace WindowModeHelper.App;

public partial class MainWindow : Window
{
    private readonly MonitorService _monitorService = new();
    private readonly WindowEnumerator _windowEnumerator;
    private readonly WindowModeService _windowModeService;
    private readonly WindowWatchService _windowWatchService;
    private readonly HotkeyManager _hotkeyManager = new();
    private readonly SettingsService _settingsService = new();
    private readonly ConcurrentDictionary<string, ImageSource?> _iconCache = new(StringComparer.OrdinalIgnoreCase);

    private readonly List<WindowItemViewModel> _allWindows = [];
    private AppSettings _settings = new();
    private System.Windows.Forms.NotifyIcon? _notifyIcon;
    private System.Windows.Forms.ToolStripMenuItem? _trayHotkeyToggleItem;
    private HwndSource? _hwndSource;
    private bool _isExitRequested;
    private bool _isInitialized;

    public MainWindow()
    {
        _windowEnumerator = new WindowEnumerator(_monitorService);
        _windowModeService = new WindowModeService(_monitorService);
        _windowWatchService = new WindowWatchService(_windowModeService, _monitorService);
        _windowWatchService.WatchEventOccurred += (_, message) =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                SetStatus(message);
                RefreshWindowList();
            });
        };

        InitializeComponent();
        LoadSettingsToUi();
        InitializeNotifyIcon();

        Loaded += MainWindow_OnLoaded;
        Activated += MainWindow_OnActivated;
    }

    private void LoadSettingsToUi()
    {
        _settings = _settingsService.Load();
        WidthTextBox.Text = _settings.WindowedWidth.ToString();
        HeightTextBox.Text = _settings.WindowedHeight.ToString();
        ChangeResolutionCheckBox.IsChecked = _settings.ChangeDisplayResolutionOnFullscreen;
        TopMostFullscreenCheckBox.IsChecked = _settings.KeepTopMostOnFullscreen;
        HotkeyEnabledCheckBox.IsChecked = _settings.HotkeysEnabled;
        MinimizeToTrayCheckBox.IsChecked = _settings.MinimizeToTray;
        UpdateHotkeySummaryText();
    }

    private void SaveSettingsFromUi()
    {
        _settings.WindowedWidth = int.TryParse(WidthTextBox.Text, out var w) && w >= 320 ? w : 1280;
        _settings.WindowedHeight = int.TryParse(HeightTextBox.Text, out var h) && h >= 240 ? h : 720;
        _settings.ChangeDisplayResolutionOnFullscreen = ChangeResolutionCheckBox.IsChecked == true;
        _settings.KeepTopMostOnFullscreen = TopMostFullscreenCheckBox.IsChecked == true;
        _settings.HotkeysEnabled = HotkeyEnabledCheckBox.IsChecked == true;
        _settings.MinimizeToTray = MinimizeToTrayCheckBox.IsChecked == true;
        _settingsService.Save(_settings);
    }

    private void MainWindow_OnLoaded(object sender, RoutedEventArgs e)
    {
        _isInitialized = true;
        InitializeHotkeys();
        RefreshMonitors();
        RefreshWindowList();
    }

    private void MainWindow_OnActivated(object? sender, EventArgs e)
    {
        if (_isInitialized)
        {
            RefreshWindowList();
        }
    }

    private void InitializeHotkeys()
    {
        var helper = new WindowInteropHelper(this);
        _hwndSource = HwndSource.FromHwnd(helper.Handle);
        _hwndSource?.AddHook(WndProc);

        ApplyHotkeyRegistration();
    }

    private void ApplyHotkeyRegistration()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == 0)
            return;

        if (_settings.HotkeysEnabled)
        {
            if (!_hotkeyManager.RegisterHotkeys(handle, _settings.Hotkeys, out var error) && !string.IsNullOrEmpty(error))
            {
                SetStatus(error);
            }
        }
        else
        {
            _hotkeyManager.UnregisterAll();
        }

        if (_trayHotkeyToggleItem is not null)
        {
            _trayHotkeyToggleItem.Checked = _settings.HotkeysEnabled;
        }
        UpdateHotkeySummaryText();
    }

    private void UpdateHotkeySummaryText()
    {
        var map = _settings.Hotkeys.ToDictionary(h => h.Action, h => h.DisplayText);
        var w = map.GetValueOrDefault(HotkeyAction.Windowed, "未設定");
        var b = map.GetValueOrDefault(HotkeyAction.Borderless, "未設定");
        var f = map.GetValueOrDefault(HotkeyAction.Fullscreen, "未設定");
        var r = map.GetValueOrDefault(HotkeyAction.Restore, "未設定");
        HotkeySummaryTextBlock.Text = $"ホットキー: {w}(窓) / {b}(仮想) / {f}(フル) / {r}(戻す)";
    }

    private void InitializeNotifyIcon()
    {
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("ウィンドウを開く", null, (_, _) => ShowFromTray());
        menu.Items.Add("ホットキー設定...", null, (_, _) => OpenHotkeySettingsDialog());

        _trayHotkeyToggleItem = new System.Windows.Forms.ToolStripMenuItem("グローバルホットキー有効")
        {
            Checked = _settings.HotkeysEnabled,
            CheckOnClick = true
        };
        _trayHotkeyToggleItem.Click += (_, _) =>
        {
            HotkeyEnabledCheckBox.IsChecked = _trayHotkeyToggleItem.Checked;
        };
        menu.Items.Add(_trayHotkeyToggleItem);

        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("フォアグラウンドをウィンドウ化", null, (_, _) => ApplyModeToTarget(WindowMode.Windowed, preferForeground: true));
        menu.Items.Add("フォアグラウンドを仮想ウィンドウ化", null, (_, _) => ApplyModeToTarget(WindowMode.Borderless, preferForeground: true));
        menu.Items.Add("フォアグラウンドをフルスクリーン化", null, (_, _) => ApplyModeToTarget(WindowMode.Fullscreen, preferForeground: true));
        menu.Items.Add("フォアグラウンドを元に戻す", null, (_, _) => RestoreTarget(preferForeground: true));
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("終了（解像度復元）", null, (_, _) => ExitApplication());

        _notifyIcon = new System.Windows.Forms.NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "WindowModeHelper",
            Visible = true,
            ContextMenuStrip = menu
        };
        _notifyIcon.DoubleClick += (_, _) => ShowFromTray();
    }

    private void OpenHotkeySettingsDialog()
    {
        ShowFromTray();
        var dialog = new HotkeySettingsWindow(_settings.Hotkeys)
        {
            Owner = this
        };

        if (dialog.ShowDialog() == true)
        {
            _settings.Hotkeys = [.. dialog.ResultBindings];
            _settingsService.Save(_settings);
            ApplyHotkeyRegistration();
            SetStatus("ホットキー設定を更新しました。");
        }
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == HotkeyManager.WmHotkey && _hotkeyManager.TryGetAction(wParam.ToInt32(), out var action))
        {
            switch (action)
            {
                case HotkeyAction.Windowed:
                    ApplyModeToTarget(WindowMode.Windowed, preferForeground: true);
                    handled = true;
                    break;
                case HotkeyAction.Borderless:
                    ApplyModeToTarget(WindowMode.Borderless, preferForeground: true);
                    handled = true;
                    break;
                case HotkeyAction.Fullscreen:
                    ApplyModeToTarget(WindowMode.Fullscreen, preferForeground: true);
                    handled = true;
                    break;
                case HotkeyAction.Restore:
                    RestoreTarget(preferForeground: true);
                    handled = true;
                    break;
            }
        }

        return 0;
    }

    private void RefreshMonitors()
    {
        var monitors = _monitorService.GetMonitors();
        MonitorComboBox.Items.Clear();
        MonitorComboBox.Items.Add(new ComboBoxItem
        {
            Content = "自動（現在のウィンドウがあるモニター）",
            Tag = null
        });

        foreach (var monitor in monitors)
        {
            MonitorComboBox.Items.Add(new ComboBoxItem
            {
                Content = monitor.DisplayName,
                Tag = monitor.Handle
            });
        }

        MonitorComboBox.SelectedIndex = 0;
    }

    private void RefreshWindowList()
    {
        var selectedHandle = (WindowListBox.SelectedItem as WindowItemViewModel)?.Handle;
        var includeAll = ShowAllWindowsCheckBox.IsChecked == true;
        var windows = _windowEnumerator.GetOpenWindows(includeAll);

        _allWindows.Clear();
        foreach (var w in windows)
        {
            var icon = ExtractIcon(w.ExecutablePath);
            var isWatching = _windowWatchService.IsWatching(w.Handle);
            _allWindows.Add(new WindowItemViewModel(w, icon, isWatching));
        }

        ApplyFilter(selectedHandle);
    }

    private void ApplyFilter(nint? preferredHandle = null)
    {
        var query = SearchTextBox.Text.Trim();
        var filtered = string.IsNullOrEmpty(query)
            ? _allWindows
            : _allWindows.Where(w =>
                w.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                w.ProcessName.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

        WindowListBox.ItemsSource = null;
        WindowListBox.ItemsSource = filtered;

        if (preferredHandle is not null and not 0)
        {
            var match = filtered.FirstOrDefault(w => w.Handle == preferredHandle.Value);
            if (match is not null)
            {
                WindowListBox.SelectedItem = match;
            }
        }

        UpdateSelectionPanel();
    }

    private void UpdateSelectionPanel()
    {
        if (WindowListBox.SelectedItem is WindowItemViewModel selected)
        {
            SelectedTitleText.Text = selected.Title;
            SelectedDetailText.Text = $"プロセス: {selected.ProcessName}.exe (PID: {selected.Info.ProcessId}) / サイズ: {selected.Info.Bounds.Width}x{selected.Info.Bounds.Height}";
            RestoreButton.IsEnabled = _windowModeService.HasSnapshot(selected.Handle);
            WatchReapplyCheckBox.IsChecked = _windowWatchService.IsWatching(selected.Handle);
        }
        else
        {
            SelectedTitleText.Text = "左の一覧から対象を選択してください";
            SelectedDetailText.Text = "プロセス: - / サイズ: -";
            RestoreButton.IsEnabled = false;
            WatchReapplyCheckBox.IsChecked = false;
        }
    }

    private nint ResolveTargetHandle(bool preferForeground)
    {
        if (preferForeground)
        {
            var selfHandle = new WindowInteropHelper(this).Handle;
            var fg = HotkeyManager.GetForegroundWindowHandle();
            if (fg != 0 && fg != selfHandle)
            {
                return fg;
            }
        }

        return (WindowListBox.SelectedItem as WindowItemViewModel)?.Handle ?? 0;
    }

    private WindowApplyOptions BuildApplyOptions()
    {
        var width = int.TryParse(WidthTextBox.Text, out var w) && w >= 320 ? w : 1280;
        var height = int.TryParse(HeightTextBox.Text, out var h) && h >= 240 ? h : 720;

        nint? targetMonitor = null;
        if (MonitorComboBox.SelectedItem is ComboBoxItem { Tag: nint handle })
        {
            targetMonitor = handle;
        }

        return new WindowApplyOptions(
            WindowedWidth: width,
            WindowedHeight: height,
            UseClientSizeForWindowed: true,
            CenterWindow: true,
            ChangeDisplayResolutionOnFullscreen: ChangeResolutionCheckBox.IsChecked == true,
            KeepTopMostOnFullscreen: TopMostFullscreenCheckBox.IsChecked == true,
            TargetMonitorHandle: targetMonitor);
    }

    private void ApplyModeToTarget(WindowMode mode, bool preferForeground = false)
    {
        var hwnd = ResolveTargetHandle(preferForeground);
        if (hwnd == 0)
        {
            SetStatus("対象のウィンドウが選択されていません。");
            return;
        }

        SaveSettingsFromUi();
        var options = BuildApplyOptions();
        var (success, message) = _windowModeService.ApplyMode(hwnd, mode, options);

        if (success && WatchReapplyCheckBox.IsChecked == true)
        {
            _windowWatchService.SetWatch(hwnd, mode, options);
        }
        else if (!success || WatchReapplyCheckBox.IsChecked != true)
        {
            _windowWatchService.RemoveWatch(hwnd);
        }

        SetStatus(message);
        RefreshWindowList();
    }

    private void RestoreTarget(bool preferForeground = false)
    {
        var hwnd = ResolveTargetHandle(preferForeground);
        if (hwnd == 0)
        {
            SetStatus("復元対象のウィンドウが選択されていません。");
            return;
        }

        _windowWatchService.RemoveWatch(hwnd);
        var (_, message) = _windowModeService.RestoreWindow(hwnd);
        SetStatus(message);
        RefreshWindowList();
    }

    private ImageSource? ExtractIcon(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath))
            return null;

        return _iconCache.GetOrAdd(exePath, path =>
        {
            try
            {
                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (icon is null)
                    return null;

                var source = Imaging.CreateBitmapSourceFromHIcon(
                    icon.Handle,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            catch
            {
                return null;
            }
        });
    }

    private void SetStatus(string message)
    {
        StatusTextBlock.Text = $"[{DateTime.Now:HH:mm:ss}] {message}";
    }

    private void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }
        Activate();
    }

    private void ExitApplication()
    {
        SaveSettingsFromUi();
        _isExitRequested = true;
        Close();
    }

    private void HotkeySettingsButton_OnClick(object sender, RoutedEventArgs e)
    {
        OpenHotkeySettingsDialog();
    }

    private void RefreshButton_OnClick(object sender, RoutedEventArgs e)
    {
        RefreshMonitors();
        RefreshWindowList();
        SetStatus("ウィンドウ一覧を更新しました。");
    }

    private void ShowAllWindowsCheckBox_OnChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitialized)
        {
            RefreshWindowList();
        }
    }

    private void SearchTextBox_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isInitialized)
        {
            ApplyFilter((WindowListBox.SelectedItem as WindowItemViewModel)?.Handle);
        }
    }

    private void WindowListBox_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateSelectionPanel();
    }

    private void WindowedButton_OnClick(object sender, RoutedEventArgs e) => ApplyModeToTarget(WindowMode.Windowed);
    private void BorderlessButton_OnClick(object sender, RoutedEventArgs e) => ApplyModeToTarget(WindowMode.Borderless);
    private void FullscreenButton_OnClick(object sender, RoutedEventArgs e) => ApplyModeToTarget(WindowMode.Fullscreen);
    private void RestoreButton_OnClick(object sender, RoutedEventArgs e) => RestoreTarget();

    private void AltEnterButton_OnClick(object sender, RoutedEventArgs e)
    {
        var hwnd = ResolveTargetHandle(preferForeground: false);
        if (hwnd == 0)
        {
            SetStatus("送信先のウィンドウを選択してください。");
            return;
        }

        var (_, message) = _windowModeService.SendAltEnter(hwnd);
        SetStatus(message);
    }

    private void ResolutionPresetComboBox_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized || ResolutionPresetComboBox.SelectedItem is not ComboBoxItem { Tag: string tag })
            return;

        if (tag == "custom")
            return;

        var parts = tag.Split('x');
        if (parts.Length == 2)
        {
            WidthTextBox.Text = parts[0];
            HeightTextBox.Text = parts[1];
        }
    }

    private void WatchReapplyCheckBox_OnChanged(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized)
            return;

        if (WindowListBox.SelectedItem is not WindowItemViewModel selected)
            return;

        if (WatchReapplyCheckBox.IsChecked != true)
        {
            _windowWatchService.RemoveWatch(selected.Handle);
            SetStatus($"「{selected.Title}」の強制維持を解除しました。");
            RefreshWindowList();
        }
    }

    private void HotkeyEnabledCheckBox_OnChanged(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized)
            return;

        _settings.HotkeysEnabled = HotkeyEnabledCheckBox.IsChecked == true;
        _settingsService.Save(_settings);
        ApplyHotkeyRegistration();

        SetStatus(_settings.HotkeysEnabled
            ? "グローバルホットキーを有効化しました。"
            : "グローバルホットキーを無効化しました。");
    }

    private void MainWindow_OnClosing(object? sender, CancelEventArgs e)
    {
        SaveSettingsFromUi();
        if (!_isExitRequested && MinimizeToTrayCheckBox.IsChecked == true)
        {
            e.Cancel = true;
            Hide();
            _notifyIcon?.ShowBalloonTip(1500, "WindowModeHelper", "システムトレイに格納されました。右クリックメニューから設定・終了できます。", System.Windows.Forms.ToolTipIcon.Info);
        }
    }

    private void MainWindow_OnClosed(object? sender, EventArgs e)
    {
        _windowWatchService.Dispose();
        _hotkeyManager.Dispose();
        _hwndSource?.RemoveHook(WndProc);
        _windowModeService.RestoreAll();

        if (_notifyIcon is not null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
        }
    }

    private sealed class WindowItemViewModel
    {
        public WindowInfo Info { get; }
        public nint Handle => Info.Handle;
        public string Title => Info.Title;
        public string ProcessName => Info.ProcessName;
        public ImageSource? Icon { get; }
        public string SubInfo { get; }
        public string ModeLabel { get; }
        public Visibility WatchVisibility { get; }

        public WindowItemViewModel(WindowInfo info, ImageSource? icon, bool isWatching)
        {
            Info = info;
            Icon = icon;
            SubInfo = info.IsMinimized
                ? $"{info.ProcessName}.exe  |  最小化中"
                : $"{info.ProcessName}.exe  |  {info.Bounds.Width}×{info.Bounds.Height}";
            ModeLabel = info.IsMinimized
                ? "最小化"
                : info.EstimatedMode switch
                {
                    WindowMode.Windowed => "ウィンドウ",
                    WindowMode.Borderless => "仮想窓",
                    WindowMode.Fullscreen => "フル画面",
                    _ => "不明"
                };
            WatchVisibility = isWatching ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
