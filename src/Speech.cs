using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.SpeechSynthesis;

namespace SnipTranslate;

internal static class Speech
{
    internal static string LanguageFor(string language, string text)
    {
        if (language != "auto") return language;
        if (text.Any(c => c is >= 'ぁ' and <= 'ヿ')) return "ja";
        if (text.Any(c => c is >= '가' and <= '힣')) return "ko";
        if (text.Any(c => c is >= '一' and <= '鿿')) return "zh-CN";
        if (text.Any(c => c is >= 'Ѐ' and <= 'ӿ'))
            return text.IndexOfAny(['ї','і','є','ґ','Ї','І','Є','Ґ']) >= 0 ? "uk" : "ru";

        // Short isolated words often get a spurious language from Windows.
        if (text.All(char.IsAscii) && !text.Trim().Any(char.IsWhiteSpace)) return "en";
        return LanguageDetection.Detect(text) ?? "en";
    }

    internal static string? MatchLanguage(string language, IEnumerable<string> installed)
    {
        string code = language.ToLowerInvariant() switch
        {
            "zh" or "zh-hans" => "zh-CN",
            "zh-hant" => "zh-TW",
            "in" => "id",
            _ => language
        };
        string family = code.Split('-')[0] + "-";
        return installed.FirstOrDefault(tag => tag.Equals(code, StringComparison.OrdinalIgnoreCase))
            ?? installed.FirstOrDefault(tag => tag.StartsWith(family, StringComparison.OrdinalIgnoreCase)
                && !tag.Equals("zh-HK", StringComparison.OrdinalIgnoreCase));
    }

    internal static SpeechSynthesizer CreateVoice(string language, bool slow)
    {
        var voices = SpeechSynthesizer.AllVoices;
        var tag = MatchLanguage(language, voices.Select(v => v.Language));
        var voice = voices.FirstOrDefault(v => v.Language == tag);
        if (voice == null)
            throw new MissingVoiceException(LangOption.Label(language));

        var synth = new SpeechSynthesizer { Voice = voice };
        synth.Options.SpeakingRate = slow ? 0.7 : 1.0;
        return synth;
    }

    internal static async Task Play(string text, string language, bool slow, CancellationToken token)
    {
        using var synth = CreateVoice(language, slow);
        // Keep audio in memory and bound the wait before the first sound on long passages.
        foreach (var part in Translator.Split(text, 500))
        {
            token.ThrowIfCancellationRequested();
            using var stream = await synth.SynthesizeTextToStreamAsync(part).AsTask(token);
            token.ThrowIfCancellationRequested();
            using var source = MediaSource.CreateFromStream(stream, stream.ContentType);
            using var player = new MediaPlayer { AutoPlay = false, CommandManager = { IsEnabled = false } };
            var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            player.MediaEnded += (_, _) => finished.TrySetResult();
            player.MediaFailed += (_, e) => finished.TrySetException(new InvalidOperationException(e.ErrorMessage));
            player.Source = source;
            player.Play();
            await finished.Task.WaitAsync(token);
        }
    }
}

internal sealed class MissingVoiceException(string language) : Exception($"请在 Windows 语音设置中添加{language}语音。");
