using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Windows.Media.SpeechSynthesis;
using SnipTranslate;

internal static partial class Checks
{
    private static async Task CheckSpeech()
    {
        string[] tags = SpeechSynthesizer.AllVoices.Select(v => v.Language).Distinct().ToArray();
        Console.WriteLine("Windows voices: " + string.Join(", ", tags));
        Check(tags.Length != 0, "installed voices");
        Check(Speech.LanguageFor("auto", "Good morning!") == "en", "automatic English");
        Check(Speech.LanguageFor("auto", "Bonjour tout le monde, comment allez-vous aujourd'hui ?") == "fr", "automatic French");
        foreach (var (language, text) in new[] { ("en", "Good morning! How are you today?"), ("zh-CN", "早上好，今天过得怎么样？") })
        {
            if (Speech.MatchLanguage(language, tags) == null) continue;
            using var normal = Speech.CreateVoice(language, false);
            using var slow = Speech.CreateVoice(language, true);
            using var first = await normal.SynthesizeTextToStreamAsync(text);
            using var second = await slow.SynthesizeTextToStreamAsync(text);
            Console.WriteLine($"{normal.Voice.DisplayName}: {first.ContentType}, {first.Size} / {second.Size} bytes");
            Check(first.Size > 1000 && second.Size > first.Size, language + " slow audio longer than normal");
        }
        try
        {
            using var unexpected = Speech.CreateVoice("xx", false);
            throw new Exception("Unexpected voice");
        }
        catch (MissingVoiceException) { Check(true, "no unrelated voice used for missing language"); }
    }

    private static void CheckManual(string mode)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources = new ResourceDictionary { Source = new Uri("/截译;component/Theme.xaml", UriKind.Relative) };
        using var keys = new Hotkeys();
        var home = new HomeWindow(new Settings { UseLocalAi = mode != "online" }, keys) { ShowActivated = false, ShowInTaskbar = false };
        var editor = home.Editor;
        Exception? failure = null;
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        app.Startup += async (_, _) =>
        {
            try
            {
                home.Show();
                if (mode == "online")
                {
                    editor.Original.Text = "Good morning!";
                    await editor.Translate();
                    Console.WriteLine(editor.Original.Text + " => " + editor.Answer.Text);
                    Check(editor.Original.Text == "Good morning!" && editor.ReadOriginal.IsEnabled &&
                        !editor.Original.IsReadOnly && editor.Retry.IsEnabled, "online retains editable, pronounceable source");
                    if (editor.CopyAnswer.IsEnabled)
                        Check(editor.ReadAnswer.IsEnabled && editor.SourceName.Text == "英语" && editor.Answer.Text.Contains('早'),
                            "online detection and translated speech");
                    else
                        Check(!editor.ReadAnswer.IsEnabled && !editor.SlowAnswer.IsEnabled && editor.Feedback.Text == "翻译失败",
                            "online error cannot be read as a translation");
                    return;
                }
                if (mode == "playback")
                {
                    editor.Original.Text = "Good morning! This part should not be spoken.";
                    editor.Original.Select(5, 7);
                    Click(editor.SlowOriginal);
                    Check(Equals(editor.SlowOriginal.Content, "停止"), "slow speech starts");
                    Click(editor.SlowOriginal);
                    Check(Equals(editor.SlowOriginal.Content, "慢读"), "click again stops playback");
                    Click(editor.ReadOriginal);
                    var duration = Stopwatch.StartNew();
                    while (editor.SpeechMessage.IsVisible && duration.Elapsed.TotalSeconds < 8)
                    {
                        if (!Equals(editor.ReadOriginal.Content, "停止")) throw new Exception(editor.SpeechMessage.Text);
                        await Task.Delay(50);
                    }
                    Console.WriteLine($"Playback {duration.ElapsedMilliseconds} ms");
                    Check(!editor.SpeechMessage.IsVisible && Equals(editor.ReadOriginal.Content, "朗读"), "selected word played to completion");
                    Click(editor.SlowOriginal);
                    editor.Original.Clear();
                    Check(!editor.SpeechMessage.IsVisible && Equals(editor.SlowOriginal.Content, "慢读"), "editing stops speech");
                    return;
                }
                editor.Original.Text = "Good morning!";
                var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(home)!, 0, Key.Enter)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                home.RaiseEvent(key);
                Check(!key.Handled && !editor.Progress.IsVisible, "Enter reserved for multiline input");
                Click(editor.Retry);
                Check(editor.Progress.IsVisible && editor.Original.IsReadOnly, "manual translate button starts translation");
                var timer = Stopwatch.StartNew();
                while (editor.Progress.IsVisible && timer.Elapsed.TotalSeconds < 75) await Task.Delay(75);
                Console.WriteLine(editor.Original.Text + " => " + editor.Answer.Text);
                Check(editor.Answer.Text.Contains('早') && editor.ReadAnswer.IsEnabled && editor.SlowAnswer.IsEnabled,
                    "manual translation with answer pronunciation");
                Check(!editor.Original.IsReadOnly && editor.CopyAnswer.IsEnabled && editor.SceneButton.IsEnabled, "manual controls restored");
                Render(home, "manual.png");
                home.Show();
                editor.Original.Text = "How are you today?";
                Check(editor.Answer.Text == "" && !editor.ReadAnswer.IsEnabled && !editor.CopyAnswer.IsEnabled, "edit invalidates previous answer");
                var pending = editor.Translate();
                Click(editor.Retry);
                await pending;
                Check(!editor.Progress.IsVisible && !editor.Original.IsReadOnly && editor.Answer.Text == "", "cancel manual translation");
                editor.Configure("en", "ja", false);
                Check(editor.Original.Text == "How are you today?" && !editor.SceneButton.IsVisible
                    && editor.TargetName.Text.Contains("日语"), "switching languages or engine preserves input");
                var popup = new ResultWindow("auto","zh-CN") { ShowActivated = false };
                popup.Show();
                using var blank = new System.Drawing.Bitmap(10,10);
                await popup.Process(blank, (_, _, _) => Task.FromResult(""));
                Check(popup.Panel.Original.IsReadOnly == false && !popup.Panel.ReadAnswer.IsEnabled
                    && !popup.Panel.CopyAnswer.IsEnabled, "never speak or copy an OCR error");
                popup.Close();
            }
            catch (Exception ex) { failure = ex; }
            finally
            {
                home.Exiting = true;
                home.Close();
                LocalTranslator.Shared.Unload();
                app.Shutdown();
            }
        };
        app.Run();
        if (failure != null) throw failure;
    }
}
