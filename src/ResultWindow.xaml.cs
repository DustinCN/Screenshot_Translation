using System;
using System.Drawing;
using System.Net.Http;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;
using Color = System.Windows.Media.Color;

namespace SnipTranslate;

internal partial class ResultWindow : Window
{
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);

    private readonly string source;
    private readonly string target;
    private readonly CancellationTokenSource lifetime = new();
    private bool busy = true;
    private readonly bool local;
    private string scene = "自动";
    private int requestId;
    internal event Action? CaptureRequested;

    internal ResultWindow(string source, string target, bool local = true)
    {
        InitializeComponent();
        this.source = source;
        this.target = target;
        this.local = local;
        SceneButton.Visibility = local ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = (local ? "本地 AI" : "Google") + " · 正在识别文字…";
        TargetName.Text = "译文  ·  " + LangOption.Label(target);
        SourceName.Text = LangOption.Label(source);
        Closed += (_, _) => { lifetime.Cancel(); lifetime.Dispose(); };
    }

    internal void ShowNear(Rectangle area)
    {
        var screen = Forms.Screen.FromRectangle(area).WorkingArea;
        Opacity = 0;
        Show();
        var handle = new WindowInteropHelper(this).Handle;
        const uint flags = 0x0001 | 0x0004; // No resize, preserve topmost order.
        SetWindowPos(handle, 0, screen.Left, screen.Top, 0, 0, flags);
        var dpi = VisualTreeHelper.GetDpi(this);
        int w = (int)Math.Ceiling(Width * dpi.DpiScaleX), h = (int)Math.Ceiling(Height * dpi.DpiScaleY);
        int gap = (int)(12 * dpi.DpiScaleX);
        int x = area.Left, y = area.Bottom + gap;
        if (y + h > screen.Bottom)
        {
            y = area.Top - gap - h;
            if (y < screen.Top)
            {
                y = area.Top;
                x = area.Right + gap + w <= screen.Right ? area.Right + gap : area.Left - gap - w;
            }
        }
        x = Math.Clamp(x, screen.Left, Math.Max(screen.Left, screen.Right - w));
        y = Math.Clamp(y, screen.Top, Math.Max(screen.Top, screen.Bottom - h));
        SetWindowPos(handle, 0, x, y, 0, 0, flags);
        Opacity = 1;
        Activate();
    }

    internal async Task Process(Bitmap crop, Func<Bitmap, string, CancellationToken, Task<string>> read)
    {
        var token = lifetime.Token;
        try
        {
            string text = await read(crop, source, token);
            if (token.IsCancellationRequested) return;
            Original.Text = text;
            if (string.IsNullOrWhiteSpace(text))
            {
                Report("没有识别到文字", "请重新框选清晰的文字，或在下方输入原文。");
                return;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        catch (Exception)
        {
            if (!token.IsCancellationRequested) Report("识别失败", "请缩小选区重试，或直接输入原文。");
            return;
        }
        await Translate();
    }

    private void Busy(bool value)
    {
        busy = value;
        Progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        Original.IsReadOnly = busy;
        Retry.IsEnabled = !busy && !string.IsNullOrWhiteSpace(Original.Text);
        SceneButton.IsEnabled = local && Retry.IsEnabled;
        CopyOriginal.IsEnabled = !string.IsNullOrWhiteSpace(Original.Text);
        CopyAnswer.IsEnabled = !busy && Answer.Text.Length > 0;
    }

    private void Report(string title, string message)
    {
        Status.Text = title;
        Answer.Foreground = new SolidColorBrush(Color.FromRgb(153,69,26));
        Answer.Text = message;
        Busy(false);
        CopyAnswer.IsEnabled = false;
    }

    private async Task Translate()
    {
        var token = lifetime.Token;
        int id = ++requestId;
        Feedback.Text = local ? "仅在本机处理" : "仅上传识别出的文字";
        Status.Text = !local ? "Google · 正在翻译…" : LocalTranslator.Shared.Loaded ? "本地 AI · 正在翻译…" : "本地 AI · 正在加载模型…";
        SceneLabel.Text = scene == "自动" ? "自动判断" : scene;
        Answer.Foreground = (System.Windows.Media.Brush)FindResource("Ink");
        Answer.Clear();
        Busy(true);
        try
        {
            if (local)
            {
                var progress = new Progress<LocalResult>(update =>
                {
                    if (token.IsCancellationRequested || !busy || requestId != id) return;
                    Status.Text = "本地 AI · 正在翻译…";
                    Answer.Text = update.Text;
                    ShowScene(update.Scene);
                });
                var translated = await LocalTranslator.Shared.Translate(Original.Text, source, target, scene, progress, token);
                if (token.IsCancellationRequested) return;
                ShowScene(translated.Scene);
                Answer.Text = translated.Text;
                Status.Text = "本地 AI · 翻译完成";
            }
            else
            {
                Translation result = await Translator.Translate(Original.Text, source, target, token);
                if (token.IsCancellationRequested) return;
                SourceName.Text = LangOption.Label(result.Source);
                Status.Text = "Google · 翻译完成";
                Answer.Text = result.Text;
            }
            Answer.ScrollToHome();
            Busy(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        catch (Exception e)
        {
            if (token.IsCancellationRequested) return;
            if (local)
            {
                string message = e switch
                {
                    System.IO.FileNotFoundException when !LocalTranslator.Available => "未找到完整模型。请检查程序旁的 models 文件夹，或参阅使用说明。",
                    System.IO.InvalidDataException => e.Message,
                    _ => "本地模型加载或翻译失败。请关闭占用显存的程序，检查模型与运行库后重试。"
                };
                Report("本地 AI · 翻译失败", message);
                Feedback.Text = "原文未上传";
                return;
            }
            string reason = e switch
            {
                OperationCanceledException => "翻译请求超时，请稍后重试。",
                HttpRequestException { StatusCode: System.Net.HttpStatusCode.TooManyRequests } => "请求过于频繁，请稍后重试。",
                HttpRequestException => "无法连接 Google 翻译。请检查网络后点击「重新翻译」。",
                _ => "暂时无法获取译文，请稍后重试。"
            };
            Report("翻译失败", reason);
        }
        Feedback.Text = "可修改原文后重译";
    }

    private void ShowScene(string detected)
    {
        SceneLabel.Text = scene != "自动" ? scene : detected == "自动" ? "自动判断" : "自动 · " + detected;
    }

    private void PickScene(object sender, RoutedEventArgs e)
    {
        if (busy || !local) return;
        var menu = new ContextMenu { PlacementTarget = SceneButton, Placement = PlacementMode.Bottom };
        foreach (string choice in LocalTranslator.Scenes)
        {
            var item = new MenuItem { Header = choice == "自动" ? "自动判断" : choice, IsChecked = choice == scene };
            item.Click += async (_, _) =>
            {
                if (!busy && IsVisible && Retry.IsEnabled && scene != choice)
                {
                    scene = choice;
                    await Translate();
                }
            };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void Edited(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (busy) return;
        Status.Text = "原文已修改";
        Feedback.Text = "按 Ctrl + Enter 翻译";
        Answer.Clear();
        Busy(false);
    }

    private async void RetryClick(object sender, RoutedEventArgs e)
    {
        if (!busy && Retry.IsEnabled) await Translate();
    }
    private void Copy(object sender, RoutedEventArgs e)
    {
        bool original = sender == CopyOriginal;
        try
        {
            Clipboard.SetText(original ? Original.Text : Answer.Text);
            Feedback.Text = original ? "已复制原文" : "已复制译文";
        }
        catch (ExternalException) { Feedback.Text = "剪贴板正忙，请重试"; }
    }
    private void DragBar(object sender, MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); }
    private void Dismiss(object sender, RoutedEventArgs e) => Close();
    private void BeginSnip(object sender, RoutedEventArgs e) => CaptureRequested?.Invoke();
    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            RetryClick(sender, e);
        }
    }
}
