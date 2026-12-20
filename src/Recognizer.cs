using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Sdcb.SimdPaddleOCR;
using Sdcb.SimdPaddleOCR.Models.ChineseV6Small;
using Sdcb.SimdPaddleOCR.Models.EastSlavicV5;
using Sdcb.SimdPaddleOCR.Models.KoreanV5;

namespace SnipTranslate;

internal sealed class Recognizer : IDisposable
{
    // Only one capture is processed at once. Keep reusable models off the UI thread.
    private readonly Dictionary<string, PaddleOcrAll> models = new();
    private PaddleOcrAll Model(string mode)
    {
        if (models.TryGetValue(mode, out var cached)) return cached;
        var options = new PaddleOcrOptions
        {
            UseDirectionClassification = false,
            Detector = new() { Backend = OcrBackend.Cpu, LimitSideLength = 1920, MinSideLength = 0, MaxPooledSessions = 1 },
            Recognizer = new() { Backend = OcrBackend.Cpu },
            Classifier = new() { Backend = OcrBackend.Cpu },
            LineWorkerCount = 3,
            DetIntraOpThreads = 4
        };
        if (mode == "main") return models[mode] = PaddleOcrAll.Load(ChineseV6SmallModels.Default, options);
        using var detector = ChineseV6SmallModel.Detection.OpenRead();
        using var recognizer = mode == "ko" ? KoreanV5Model.OpenRead() : EastSlavicV5Model.OpenRead();
        using var dictionary = mode == "ko" ? KoreanV5Model.OpenDictionary() : EastSlavicV5Model.OpenDictionary();
        return models[mode] = PaddleOcrAll.Load(detector, null, recognizer, dictionary, options);
    }

    public string Read(Bitmap crop, string source, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // Leave breathing room around tightly cropped text and enlarge small UI labels.
        const int padding = 16;
        double scale = Math.Min(2.0, 1888.0 / Math.Max(crop.Width, crop.Height));
        int w = Math.Max(1, (int)Math.Round(crop.Width * scale)), h = Math.Max(1, (int)Math.Round(crop.Height * scale));
        using var image = new Bitmap(w + 2 * padding, h + 2 * padding, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(image))
        using (var attributes = new ImageAttributes())
        {
            g.Clear(crop.GetPixel(0, 0));
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            attributes.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(crop, new Rectangle(padding, padding, w, h), 0, 0, crop.Width, crop.Height, GraphicsUnit.Pixel, attributes);
        }
        var data = image.LockBits(new(0, 0, image.Width, image.Height), ImageLockMode.ReadOnly, image.PixelFormat);
        int stride = data.Stride;
        byte[] pixels = new byte[stride * image.Height];
        try { Marshal.Copy(data.Scan0, pixels, 0, pixels.Length); }
        finally { image.UnlockBits(data); }

        PaddleOcrLine[] Run(string mode)
        {
            token.ThrowIfCancellationRequested();
            var result = Model(mode).Run(pixels, image.Width, image.Height, stride);
            return result.Lines.Where(x => !string.IsNullOrWhiteSpace(x.Text)).ToArray();
        }
        var best = Run(source switch { "ko" => "ko", "ru" or "uk" => "ru", _ => "main" });
        if (source == "auto" && best.Length > 0 && Confidence(best) < .86)
        {
            // Only prefer a specialist when its script is present and confidence improves.
            foreach (string mode in new[] { "ko", "ru" })
            {
                var alternate = Run(mode);
                if (alternate.Any(x => x.Text.Any(c => mode == "ko" ? c is >= '가' and <= '힣' : c is >= 'Ѐ' and <= 'ӿ'))
                    && Confidence(alternate) > Confidence(best) + .04)
                {
                    best = alternate;
                    if (Confidence(best) > .9) break;
                }
            }
        }
        token.ThrowIfCancellationRequested();
        return JoinLines(best.Where(x => x.RecognitionScore >= .42f));
    }

    private static double Confidence(PaddleOcrLine[] lines) =>
        lines.Sum(l => (double)l.RecognitionScore * l.Text.Length) / Math.Max(1, lines.Sum(l => l.Text.Length));

    private static string JoinLines(IEnumerable<PaddleOcrLine> lines)
    {
        var text = new StringBuilder();
        PaddleOcrLine? previous = null;
        foreach (var line in lines)
        {
            var part = line.Text.Trim();
            if (previous is { } prev)
            {
                // Restore wrapped sentences while preserving paragraphs and distinct UI labels.
                var p = prev.Box;
                var b = line.Box;
                double height = Math.Max(1, Math.Abs(p.Y4 - p.Y1));
                bool wrap = b.Y1 - p.Y1 > height * .45 && b.Y1 - p.Y1 < height * 1.65
                    && Math.Abs(p.X1 - b.X1) < height && prev.Text.Length >= 12
                    && !"。！？.!?:：".Contains(text[^1]);
                if (!wrap) text.Append('\n');
                else if (text[^1] == '-' && char.IsLower(part[0])) text.Length--;
                else if (text[^1] < '\u3000' && part[0] < '\u3000') text.Append(' ');
            }
            text.Append(part);
            previous = line;
        }
        return text.ToString();
    }

    public void Dispose()
    {
        foreach (var model in models.Values) model.Dispose();
        models.Clear();
    }
}
