using System;
using System.Drawing;
using System.Net.Http;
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
    internal event Action? CaptureRequested;

    internal ResultWindow(string source, string target)
    {
        InitializeComponent();
        this.source = source;
        this.target = target;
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
        Status.Text = "正在翻译…";
        Feedback.Text = "仅上传识别出的文字";
        Answer.Clear();
        Busy(true);
        try
        {
            Translation result = await Translator.Translate(Original.Text, source, target, token);
            if (token.IsCancellationRequested) return;
            SourceName.Text = LangOption.Label(result.Source);
            Status.Text = "翻译完成";
            Answer.Foreground = (System.Windows.Media.Brush)FindResource("Ink");
            Answer.Text = result.Text;
            Busy(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        catch (Exception e)
        {
            if (token.IsCancellationRequested) return;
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
