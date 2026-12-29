using System;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace SnipTranslate;

internal partial class TranslationPanel : UserControl
{
    private string source = "auto";
    private string detected = "auto";
    private string target = "zh-CN";
    private bool local;
    private bool capture;
    private string scene = "自动";
    private CancellationTokenSource? request;
    private CancellationTokenSource? speech;
    private static TranslationPanel? speaking;
    private Button? playing;
    internal event Action<string>? StatusChanged;
    private string Engine => local ? "本地 AI" : "Google";

    public TranslationPanel() => InitializeComponent();

    internal void Configure(string from, string to, bool useLocal, bool screenshot = false)
    {
        Cancel();
        source = from;
        target = to;
        local = useLocal;
        capture = screenshot;
        Grid.SetRow(SourceCard, capture ? 2 : 0);
        Grid.SetRow(AnswerCard, capture ? 0 : 2);
        TargetName.Text = "译文  ·  " + LangOption.Label(target);
        SceneButton.Visibility = local ? Visibility.Visible : Visibility.Collapsed;
        Reset();
        if (capture)
        {
            StatusChanged?.Invoke(Engine + " · 正在识别文字…");
            Original.IsReadOnly = true;
            Progress.Visibility = Visibility.Visible;
            Hint.Visibility = Visibility.Collapsed;
        }
    }

    private void Reset()
    {
        StopSpeech();
        scene = "自动";
        SceneLabel.Text = "自动判断";
        detected = source;
        SourceName.Text = LangOption.Label(source);
        Answer.Clear();
        Feedback.Text = "按 Ctrl + Enter 翻译";
        UpdateButtons();
    }

    private void UpdateButtons(bool translated = false)
    {
        bool busy = request != null;
        bool hasText = !string.IsNullOrWhiteSpace(Original.Text);
        Progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        Hint.Visibility = Original.Text.Length == 0 && !busy ? Visibility.Visible : Visibility.Collapsed;
        Original.IsReadOnly = busy;
        Retry.Content = busy && !capture ? "取消" : capture || translated ? "重新翻译" : "翻译";
        Retry.IsEnabled = busy ? !capture : hasText;
        SceneButton.IsEnabled = local && !busy && hasText;
        ClearOriginal.IsEnabled = !busy && Original.Text.Length > 0;
        ReadOriginal.IsEnabled = SlowOriginal.IsEnabled = CopyOriginal.IsEnabled = hasText;
        ReadAnswer.IsEnabled = SlowAnswer.IsEnabled = CopyAnswer.IsEnabled = translated;
    }

    private void Report(string title, string message)
    {
        StatusChanged?.Invoke(title);
        Feedback.Text = title;
        Answer.Foreground = new SolidColorBrush(Color.FromRgb(153,69,26));
        Answer.Text = message;
    }

    internal async Task Translate(Func<string, CancellationToken, Task<string>>? read = null)
    {
        if (request != null || (read == null && string.IsNullOrWhiteSpace(Original.Text))) return;
        StopSpeech();
        using var current = new CancellationTokenSource();
        request = current;
        var token = current.Token;
        bool success = false;
        Answer.Clear();
        Answer.Foreground = (Brush)FindResource("Ink");
        UpdateButtons();
        try
        {
            if (read != null)
            {
                var text = await read(source, token);
                token.ThrowIfCancellationRequested();
                Original.Text = text;
                if (string.IsNullOrWhiteSpace(text))
                {
                    Report("没有识别到文字", "请重新框选清晰的文字，或在原文框输入文字。");
                    return;
                }
                UpdateButtons();
            }
            void Status(string text)
            {
                Feedback.Text = text;
                StatusChanged?.Invoke(text);
            }
            Status(Engine + (local && !LocalTranslator.Shared.Loaded ? " · 正在加载模型…" : " · 正在翻译…"));
            ShowScene("自动");
            if (local)
            {
                var progress = new Progress<LocalResult>(update =>
                {
                    if (request != current) return;
                    Status("本地 AI · 正在翻译…");
                    Answer.Text = update.Text;
                    ShowScene(update.Scene);
                });
                var translated = await LocalTranslator.Shared.Translate(Original.Text, source, target, scene, progress, token);
                token.ThrowIfCancellationRequested();
                ShowScene(translated.Scene);
                Answer.Text = translated.Text;
            }
            else
            {
                Translation result = await Translator.Translate(Original.Text, source, target, token);
                token.ThrowIfCancellationRequested();
                detected = result.Source;
                SourceName.Text = LangOption.Label(detected);
                Answer.Text = result.Text;
            }
            Answer.ScrollToHome();
            success = !string.IsNullOrWhiteSpace(Answer.Text);
            StatusChanged?.Invoke(Engine + " · 翻译完成");
            Feedback.Text = "选中文字可单独朗读";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e)
        {
            if (token.IsCancellationRequested) return;
            if (read != null && string.IsNullOrWhiteSpace(Original.Text))
            {
                Report("识别失败", "请缩小选区重试，或直接输入原文。");
                return;
            }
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
                HttpRequestException => "无法连接 Google 翻译。请检查网络后重试。",
                _ => "暂时无法获取译文，请稍后重试。"
            };
            Report("翻译失败", reason);
        }
        finally
        {
            if (request == current)
            {
                request = null;
                UpdateButtons(success);
            }
        }
    }

    internal void Cancel()
    {
        StopSpeech();
        if (request == null) return;
        var pending = request;
        request = null;
        pending.Cancel();
        Answer.Clear();
        Feedback.Text = "已取消翻译";
        UpdateButtons();
    }

    private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IsVisible) Cancel();
    }

    private void ShowScene(string detectedScene)
    {
        SceneLabel.Text = scene != "自动" ? scene : detectedScene == "自动" ? "自动判断" : "自动 · " + detectedScene;
    }

    private void PickScene(object sender, RoutedEventArgs e)
    {
        if (request != null || !local) return;
        var menu = new ContextMenu { PlacementTarget = SceneButton, Placement = PlacementMode.Bottom };
        foreach (string choice in LocalTranslator.Scenes)
        {
            var item = new MenuItem { Header = choice == "自动" ? "自动判断" : choice, IsChecked = choice == scene };
            item.Click += async (_, _) =>
            {
                if (IsVisible && SceneButton.IsEnabled && scene != choice)
                {
                    scene = choice;
                    await Translate();
                }
            };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void Edited(object sender, TextChangedEventArgs e)
    {
        if (request != null) return;
        Reset();
        StatusChanged?.Invoke("原文已修改");
    }

    private void Clear(object sender, RoutedEventArgs e)
    {
        Original.Clear();
        Original.Focus();
    }

    private async void RetryClick(object sender, RoutedEventArgs e)
    {
        if (request != null) Cancel();
        else await Translate();
    }

    private void Copy(object sender, RoutedEventArgs e)
    {
        bool original = sender == CopyOriginal;
        if (playing == null) ShowSpeechMessage(null);
        try
        {
            Clipboard.SetText(original ? Original.Text : Answer.Text);
            Feedback.Text = original ? "已复制原文" : "已复制译文";
        }
        catch (ExternalException) { Feedback.Text = "剪贴板正忙，请重试"; }
    }

    private void ShowSpeechMessage(string? text)
    {
        SpeechMessage.Text = text;
        SpeechMessage.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        Feedback.Visibility = text == null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void StopSpeech()
    {
        if (playing != null)
            playing.Content = playing == SlowOriginal || playing == SlowAnswer ? "慢读" : "朗读";
        playing = null;
        if (speaking == this) speaking = null;
        speech?.Cancel();
        speech = null;
        ShowSpeechMessage(null);
    }

    private async void Speak(object sender, RoutedEventArgs e)
    {
        bool stop = playing == sender;
        speaking?.StopSpeech();
        if (stop) return;

        bool original = sender == ReadOriginal || sender == SlowOriginal;
        bool slow = sender == SlowOriginal || sender == SlowAnswer;
        var box = original ? Original : Answer;
        string text = (box.SelectionLength > 0 ? box.SelectedText : box.Text).Trim();
        if (text.Length == 0) { ShowSpeechMessage("请选中要朗读的文字"); return; }

        using var current = new CancellationTokenSource();
        speaking = this;
        speech = current;
        playing = (Button)sender;
        playing.Content = "停止";
        string? error = null;
        try
        {
            string language = original ? Speech.LanguageFor(detected, box.Text) : target;
            ShowSpeechMessage((slow ? "慢速朗读" : "正在朗读") + " · " + LangOption.Label(language));
            await Speech.Play(text, language, slow, current.Token);
        }
        catch (OperationCanceledException) when (current.IsCancellationRequested) { }
        catch (MissingVoiceException ex) { error = ex.Message; }
        catch (Exception) { error = "朗读失败，请检查语音包和音频设备。"; }
        finally
        {
            if (speech == current)
            {
                StopSpeech();
                ShowSpeechMessage(error);
            }
        }
    }
}
