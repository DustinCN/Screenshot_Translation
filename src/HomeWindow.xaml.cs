using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SnipTranslate;

internal partial class HomeWindow : Window
{
    private readonly Settings settings;
    private readonly Hotkeys keys;
    private bool ready;
    private bool bound;
    internal bool Recording { get; private set; }
    internal bool Exiting { get; set; }
    internal event Action? CaptureRequested;
    internal event Action? ShortcutChanged;
    internal event Action? ExitRequested;

    internal HomeWindow(Settings settings, Hotkeys keys)
    {
        this.settings = settings;
        this.keys = keys;
        InitializeComponent();
        SourceLanguage.ItemsSource = LangOption.Sources;
        TargetLanguage.ItemsSource = LangOption.Targets;
        SourceLanguage.SelectedValue = settings.Source;
        TargetLanguage.SelectedValue = settings.Target;
        (settings.UseLocalAi ? AiMode : OnlineMode).IsChecked = true;
        UpdateMode();
        ready = true;
        bound = keys.TrySet(settings.Hotkey);
        UpdateCaps();
        Warn(bound ? null : "快捷键已被占用。点击上方组合键换一个，或点击「开始截图」。");
    }

    private void Warn(string? message)
    {
        Notice.Text = message;
        Notice.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
        // Keep the action row accessible on small displays and at high scaling.
        Editor.Height = Math.Clamp(SystemParameters.WorkArea.Height - (message == null ? 310 : 354), 206, 308);
    }

    private void UpdateCaps()
    {
        Caps.Children.Clear();
        Status.Text = bound ? "快捷键已就绪" : "快捷键不可用";
        StatusLight.Fill = bound ? new SolidColorBrush(Color.FromRgb(33,173,130)) : Brushes.DarkOrange;
        Pencil.Visibility = Recording ? Visibility.Collapsed : Visibility.Visible;
        string[] labels = Recording ? ["按下新组合键  ·  Esc 取消"] : settings.Hotkey.ToString().Split(" + ");
        foreach (var key in labels)
        {
            if (Caps.Children.Count > 0)
                Caps.Children.Add(new TextBlock { Text = "+", Margin = new Thickness(6,0,6,0),
                    VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.SlateGray });
            Caps.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1,1,1,2),
                BorderBrush = new SolidColorBrush(Color.FromRgb(193,222,217)),
                Background = Brushes.White,
                Padding = new Thickness(9,4,9,5),
                MinWidth = 30,
                Child = new TextBlock { Text = key, FontSize = 13, FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource("Ink"), HorizontalAlignment = HorizontalAlignment.Center }
            });
        }
    }

    private void RecordKey(object sender, RoutedEventArgs e)
    {
        Recording = !Recording;
        Warn(null);
        UpdateCaps();
    }

    internal void StopRecording()
    {
        if (!Recording) return;
        Recording = false;
        UpdateCaps();
    }

    private async void KeyPressed(object sender, KeyEventArgs e)
    {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (!Recording)
        {
            if (key == Key.Escape && !SourceLanguage.IsDropDownOpen && !TargetLanguage.IsDropDownOpen) Hide();
            if (key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                await Editor.Translate();
            }
            return;
        }
        e.Handled = true;
        if (key == Key.Escape) { StopRecording(); Warn(null); return; }
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin) return;
        var shortcut = new Shortcut(Keyboard.Modifiers, key);
        if (!shortcut.Valid()) { Warn("请按修饰键加字母或数字，也可以直接使用功能键。"); return; }
        if (!keys.TrySet(shortcut)) { Warn("该组合键已被占用，请换一个。"); return; }
        settings.Hotkey = shortcut;
        bound = true;
        StopRecording();
        Save();
        ShortcutChanged?.Invoke();
    }

    private void LanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ready) return;
        settings.Source = (string)SourceLanguage.SelectedValue;
        settings.Target = (string)TargetLanguage.SelectedValue;
        StopRecording();
        Save();
        UpdateMode();
    }

    private void EngineChanged(object sender, RoutedEventArgs e)
    {
        if (!ready) return;
        settings.UseLocalAi = sender == AiMode;
        if (!settings.UseLocalAi) LocalTranslator.Shared.Unload();
        StopRecording();
        Save();
        UpdateMode();
    }

    private void UpdateMode()
    {
        Editor.Configure(settings.Source, settings.Target, settings.UseLocalAi);
        Privacy.Text = settings.UseLocalAi
            ? (LocalTranslator.Available ? "识别、翻译和朗读均在本机完成" : "缺少本地翻译模型，仍可朗读原文")
            : "仅翻译时向 Google 发送原文，朗读在本机完成";
    }

    private void Save() => Warn(settings.Save() ? null : "无法保存设置，本次更改只在退出前有效。");
    private void DragBar(object sender, MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); }
    private void ResetRecording(object? sender, EventArgs e) => StopRecording();
    private void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void HideWindow(object sender, RoutedEventArgs e) => Hide();
    private void ExitApp(object sender, RoutedEventArgs e) => ExitRequested?.Invoke();
    private void BeginSnip(object sender, RoutedEventArgs e) { StopRecording(); CaptureRequested?.Invoke(); }
    private void ClosingHome(object? sender, CancelEventArgs e)
    {
        if (!Exiting) { e.Cancel = true; Hide(); }
    }
}
