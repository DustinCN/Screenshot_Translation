using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;
using System.Threading;
using SnipTranslate;

internal static partial class Checks
{
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        Console.WriteLine("PASS " + label);
    }

    [STAThread]
    private static void Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var select = new Selection();
        select.Down(new(150,80));
        select.Move(new(41,41));
        Check(!select.Up(new(25,25)) && select.Area == new Rectangle(25,25,125,55)
              && select.State == Phase.Selected, "reverse drag only locks selection");
        select.Down(new(10,10));
        Check(!select.Up(new(10,10)) && select.State == Phase.Corner, "outside click starts a new rectangle");
        select.Move(new(220,100));
        select.Down(new(220,100));
        Check(!select.Up(new(220,100)) && select.State == Phase.Selected, "click-to-click selection");
        select.Down(new(110,50));
        Check(!select.Up(new(130,85)), "dragging inside doesn't confirm");
        select.Down(new(120,72));
        Check(select.Up(new(120,73)), "single click confirms");
        var longText = new string('A', 1599) + "😀 日本語\n" + new string('b', 2350);
        var parts = Translator.Split(longText).ToArray();
        Check(string.Concat(parts) == longText && parts.All(p => !char.IsHighSurrogate(p[^1]) && p.Length <= 1600), "long translation segmentation");
        Check(Speech.LanguageFor("auto", "Hello!") == "en" && Speech.LanguageFor("auto", "早上好") == "zh-CN"
            && Speech.LanguageFor("auto", "今日はいい天気") == "ja" && Speech.LanguageFor("auto", "안녕하세요") == "ko"
            && Speech.LanguageFor("fr", "message") == "fr", "speech language from script or user selection");
        Check(Speech.MatchLanguage("en", ["zh-CN","en-GB"]) == "en-GB"
            && Speech.MatchLanguage("zh-Hant", ["zh-CN","zh-TW"]) == "zh-TW"
            && Speech.MatchLanguage("ja", ["en-GB","zh-CN"]) == null, "voice selection respects requested language");
        if (args.Contains("speech")) { CheckSpeech().GetAwaiter().GetResult(); return; }
        if (args.Length > 0 && args[0] is "manual" or "playback" or "online") { CheckManual(args[0]); return; }
        if (args.Contains("ai")) { LocalChecks().GetAwaiter().GetResult(); return; }
        if (args.Contains("ui")) { InspectUi(); return; }
        if (args.Contains("flow")) { CheckFlow(); return; }
        using var ocr = new Recognizer();
        foreach (var (input, face, language, keyword) in new[]
        {
            ("Hello world!", "Segoe UI", "en", "Hello"),
            ("こんにちは、世界！", "Yu Gothic Medium", "ja", "こんにちは"),
            ("Bonjour tout le monde !", "Segoe UI", "fr", "Bonjour"),
            ("안녕하세요 세계", "Malgun Gothic", "ko", "안녕"),
            ("Привет, мир!", "Segoe UI", "ru", "Привет"),
            ("Guten Morgen!", "Segoe UI", "de", "Morgen")
        })
        {
            using var bmp = new Bitmap(415,60);
            using (var g = Graphics.FromImage(bmp))
            using (var font = new Font(face, 24, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                bool dark = language is "fr" or "ja";
                g.Clear(dark ? Color.FromArgb(30,34,44) : Color.White);
                g.DrawString(input, font, dark ? Brushes.White : Brushes.Black, 8,12);
            }
            var timer = Stopwatch.StartNew();
            string text = ocr.Read(bmp,"auto",default);
            Console.WriteLine($"{input} => {text}  ({timer.ElapsedMilliseconds}ms)");
            Check(text.Contains(keyword), language + " automatic OCR");
            if (args.Contains("network") && text.Length > 0)
            {
                var result = Translator.Translate(text,"auto","zh-CN",CancellationToken.None).GetAwaiter().GetResult();
                Console.WriteLine($"{result.Source} => {result.Text}");
                Check(result.Text.Any(c => c >= '一' && c <= '龥'), "translated to Chinese");
            }
        }
    }
    static partial void InspectUi();
}
