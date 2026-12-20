using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SnipTranslate;

internal record Translation(string Source, string Text);

internal static class Translator
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(14) };

    public static async Task<Translation> Translate(string text, string source, string target, CancellationToken token)
    {
        var detected = source;
        var output = new StringBuilder();
        foreach (string piece in Split(text.Trim()))
        {
            token.ThrowIfCancellationRequested();
            string url = $"https://translate.googleapis.com/translate_a/single?client=gtx&dt=t&dj=1&sl={Uri.EscapeDataString(source)}&tl={Uri.EscapeDataString(target)}";
            using var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["q"] = piece.Trim() });
            using var response = await Client.PostAsync(url, form, token);
            response.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(token));
            var root = doc.RootElement;
            if (detected == "auto" && root.TryGetProperty("src", out var src))
                detected = src.GetString() ?? source;
            if (!root.TryGetProperty("sentences", out var sentences)) throw new JsonException();
            string translated = string.Concat(sentences.EnumerateArray().Select(s =>
                s.TryGetProperty("trans", out var part) ? part.GetString() : null));
            if (string.IsNullOrWhiteSpace(translated)) throw new JsonException();
            output.Append(translated.Trim());
            if (piece.EndsWith('\n')) output.AppendLine();
            else if (char.IsWhiteSpace(piece[^1]) && target is not ("zh-CN" or "zh-TW" or "ja")) output.Append(' ');
        }
        return new(detected, output.ToString().Trim());
    }

    internal static IEnumerable<string> Split(string text, int limit = 1600)
    {
        for (int index = 0; index < text.Length;)
        {
            int end = Math.Min(index + limit, text.Length);
            if (end < text.Length)
            {
                int cut = text.LastIndexOfAny(['\n', '。', '！', '？', '.', '?', '!'], end - 1, limit / 2);
                if (cut == -1) cut = text.LastIndexOf(' ', end - 1, limit / 2);
                if (cut != -1) end = cut + 1;
                if (char.IsHighSurrogate(text[end - 1])) end--;
            }
            var part = text[index..end];
            if (!string.IsNullOrWhiteSpace(part)) yield return part;
            index = end;
        }
    }
}
