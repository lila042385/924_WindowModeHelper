using System.IO;
using System.Text.Json;
using WindowModeHelper.Core.Models;

namespace WindowModeHelper.App.Services;

/// <summary>
/// アプリケーション設定モデル。
/// </summary>
public sealed class AppSettings
{
    public bool HotkeysEnabled { get; set; } = true;
    public bool MinimizeToTray { get; set; } = true;
    public bool ChangeDisplayResolutionOnFullscreen { get; set; } = true;
    public bool KeepTopMostOnFullscreen { get; set; } = true;
    public int WindowedWidth { get; set; } = 1280;
    public int WindowedHeight { get; set; } = 720;
    public List<HotkeyBinding> Hotkeys { get; set; } = [.. HotkeyBinding.CreateDefaults()];
}

/// <summary>
/// 設定ファイルを %LocalAppData%\WindowModeHelper\settings.json に永続化します。
/// </summary>
public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _settingsPath;

    public SettingsService(string? customDirectory = null)
    {
        var dir = customDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WindowModeHelper");
        _settingsPath = Path.Combine(dir, "settings.json");
    }

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(_settingsPath))
                return new AppSettings();

            var json = File.ReadAllText(_settingsPath);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (loaded is null)
                return new AppSettings();

            if (loaded.Hotkeys is null || loaded.Hotkeys.Count == 0)
            {
                loaded.Hotkeys = [.. HotkeyBinding.CreateDefaults()];
            }
            return loaded;
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        try
        {
            var dir = Path.GetDirectoryName(_settingsPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(_settingsPath, json);
        }
        catch
        {
            // 設定保存失敗時はアプリ動作を継続
        }
    }
}
