using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Input;

namespace SnipTranslate;

internal sealed record LangOption(string Code, string Name)
{
    public override string ToString() => Name;
    public static readonly LangOption[] Sources =
    [
        new("auto", "自动识别"), new("en", "英语"), new("ja", "日语"), new("ko", "韩语"),
        new("fr", "法语"), new("de", "德语"), new("es", "西班牙语"), new("ru", "俄语"),
        new("it", "意大利语"), new("pt", "葡萄牙语"), new("vi", "越南语"), new("id", "印尼语"),
        new("uk", "乌克兰语"), new("zh-CN", "简体中文"), new("zh-TW", "繁体中文")
    ];
    public static readonly LangOption[] Targets = [..Sources[^2..], ..Sources[1..^2]];
    public static string Label(string code)
    {
        var lang = Sources.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));
        if (lang != null) return lang.Name;
        try { return System.Globalization.CultureInfo.GetCultureInfo(code).NativeName; }
        catch (ArgumentException) { return code; }
    }
}

internal sealed record Shortcut(ModifierKeys Mods, Key Key)
{
    public static readonly Shortcut Default = new(ModifierKeys.Control | ModifierKeys.Alt, Key.Q);
    public bool Valid() => (Mods & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift | ModifierKeys.Windows)) == Mods
        && (Key >= Key.F1 && Key <= Key.F24 ||
            Mods != ModifierKeys.None && (Key >= Key.A && Key <= Key.Z || Key >= Key.D0 && Key <= Key.D9));
    public override string ToString() => string.Join(" + ", new[] {
        Mods.HasFlag(ModifierKeys.Control) ? "Ctrl" : null,
        Mods.HasFlag(ModifierKeys.Alt) ? "Alt" : null,
        Mods.HasFlag(ModifierKeys.Shift) ? "Shift" : null,
        Mods.HasFlag(ModifierKeys.Windows) ? "Win" : null,
        Key >= Key.D0 && Key <= Key.D9 ? (Key - Key.D0).ToString() : Key.ToString()
    }.Where(k => k != null));
}

internal sealed class Settings
{
    public Shortcut Hotkey { get; set; } = Shortcut.Default;
    public string Source { get; set; } = "auto";
    public string Target { get; set; } = "zh-CN";
    public bool UseLocalAi { get; set; } = true;

    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnipTranslate");
    private static readonly string FileName = Path.Combine(Folder, "settings.json");

    public static Settings Load()
    {
        try
        {
            var prefs = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FileName)) ?? new();
            if (prefs.Hotkey?.Valid() != true) prefs.Hotkey = Shortcut.Default;
            if (!LangOption.Sources.Any(x => x.Code == prefs.Source)) prefs.Source = "auto";
            if (!LangOption.Targets.Any(x => x.Code == prefs.Target)) prefs.Target = "zh-CN";
            return prefs;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        { return new(); }
    }

    public bool Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FileName + ".tmp", JsonSerializer.Serialize(this));
            File.Move(FileName + ".tmp", FileName, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
