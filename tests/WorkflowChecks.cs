using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Interop;
using SnipTranslate;
using Forms = System.Windows.Forms;

internal static partial class Checks
{
    private static T Field<T>(object instance, string field)
        => (T)instance.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(instance)!;

    // Sends events only to our own in-process controls. The confirmed crop must match
    // the synthetic sample pixel-for-pixel before a live translation can be requested.
    private static void CheckFlow()
    {
        var app = new App();
        app.InitializeComponent();
        var settings = Field<Settings>(app, "settings");
        settings.Source = "auto";
        settings.Target = "zh-CN";
        settings.UseLocalAi = true;
        using var sample = new Bitmap(480,112);
        using (var g = Graphics.FromImage(sample))
        using (var font = new Font("Segoe UI", 36, GraphicsUnit.Pixel))
        {
            g.Clear(Color.White);
            g.DrawString("Good morning!", font, Brushes.Black, 45,25);
        }
        using var surface = new Forms.Form
        {
            AutoScaleMode = Forms.AutoScaleMode.None,
            FormBorderStyle = Forms.FormBorderStyle.None,
            StartPosition = Forms.FormStartPosition.CenterScreen,
            BackgroundImage = sample,
            BackgroundImageLayout = Forms.ImageLayout.None,
            TopMost = true,
            ShowInTaskbar = false,
            ClientSize = sample.Size
        };
        using var timer = new Forms.Timer { Interval = 280 };
        int phase = 0;
        var timeout = Stopwatch.StartNew();
        Exception? failure = null;
        HomeWindow? home = null;
        void Finish()
        {
            timer.Stop();
            surface.Hide();
            if (home != null) home.Exiting = true;
            app.Shutdown();
        }
        void Trigger()
        {
            var keys = Field<Hotkeys>(app, "hotkeys");
            var hwnd = Field<HwndSource>(keys, "window").Handle;
            SendMessage(hwnd, 0x0312, Field<int>(keys, "currentId"), (0x51 << 16) | 3);
        }
        timer.Tick += (_, _) =>
        {
            var overlay = Forms.Application.OpenForms.OfType<CaptureOverlay>().FirstOrDefault();
            try
            {
                if (timeout.Elapsed.TotalSeconds > 75) throw new TimeoutException("phase " + phase);
                switch (phase)
                {
                    case 0:
                        home = (HomeWindow)app.MainWindow!;
                        Check(home.Status.Text == "快捷键已就绪", "hotkey ready in running app");
                        surface.Show();
                        phase++;
                        break;
                    case 1:
                    case 3:
                        phase++;
                        Trigger();
                        break;
                    case 2 when overlay != null:
                        phase++;
                        SendMessage(overlay.Handle, 0x204, 0, (30 << 16) | 30);
                        break;
                    case 4 when overlay != null:
                        Check(home!.IsVisible == false, "panel hidden before capture");
                        var p = overlay.PointToClient(surface.PointToScreen(Point.Empty));
                        void Mouse(uint msg, int x, int y) => SendMessage(overlay.Handle, msg, 0, ((p.Y+y) << 16) | (p.X+x));
                        Mouse(0x201,0,0);
                        Mouse(0x200,480,112);
                        Mouse(0x202,480,112);
                        using (var crop = overlay.Crop())
                        {
                            for (int y=0;y<112;y++)
                                for (int x=0;x<480;x++)
                                    if (crop.GetPixel(x,y).ToArgb() != sample.GetPixel(x,y).ToArgb())
                                        throw new Exception($"Unexpected screen pixels at {x}, {y}, aborting before confirmation.");
                        }
                        Console.WriteLine("PASS screen pixels match synthetic sample");
                        phase++;
                        Mouse(0x201,42,44);
                        Mouse(0x202,42,44);
                        break;
                    case 5:
                        var popup = app.Windows.OfType<ResultWindow>().FirstOrDefault();
                        if (popup == null || popup.Panel.Progress.IsVisible) break;
                        var panel = popup.Panel;
                        Console.WriteLine(popup.Status.Text + " " + panel.Original.Text + " => " + panel.Answer.Text);
                        Check(popup.Status.Text.Contains("本地 AI") && panel.SceneButton.IsEnabled, "local mode and scene selector");
                        Check(panel.Answer.Text.Contains('早') && panel.CopyAnswer.IsEnabled, "complete capture-to-translation flow");
                        Check(panel.ReadAnswer.IsEnabled && panel.SlowOriginal.IsEnabled, "pronunciation after capture");
                        popup.Close();
                        Finish();
                        break;
                }
            }
            catch (Exception ex)
            {
                failure = ex;
                if (overlay != null) overlay.DialogResult = Forms.DialogResult.Cancel;
                Finish();
            }
        };
        app.Startup += (_, _) => timer.Start();
        app.Run();
        if (failure != null) throw failure;
        Check(phase == 5, "closed test app");
    }
}
