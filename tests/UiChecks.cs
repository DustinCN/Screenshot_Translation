using System;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;
using SnipTranslate;

internal static partial class Checks
{
    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint hwnd, uint msg, nint wParam, nint lParam);

    private static void Render(Window window, string file)
    {
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.Show();
        window.UpdateLayout();
        var view = (FrameworkElement)window.Content;
        var png = new PngBitmapEncoder();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth * 1.5),
            (int)Math.Ceiling(view.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
        bitmap.Render(view);
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(Path.Combine(AppContext.BaseDirectory, file));
        png.Save(output);
        window.Hide();
    }

    static partial void InspectUi()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources = new ResourceDictionary { Source = new Uri("/截译;component/Theme.xaml", UriKind.Relative) };
        using var keys = new Hotkeys();
        var home = new HomeWindow(new Settings(), keys);
        Check(home.Status.Text == "快捷键已就绪", "Ctrl + Alt + Q registered");
        using (var conflict = new Hotkeys())
            Check(!conflict.TrySet(Shortcut.Default), "conflict detection");
        Check(home.AiMode.IsChecked == true && home.Privacy.Text.Contains(LocalTranslator.Available ? "本机" : "模型"), "offline selected");
        var editor = home.Editor;
        Check(!editor.Original.IsReadOnly && !editor.Retry.IsEnabled && !editor.ReadOriginal.IsEnabled, "empty manual editor");
        editor.Original.Text = "   \r\n";
        Check(!editor.Retry.IsEnabled && !editor.SlowOriginal.IsEnabled, "ignore whitespace");
        editor.Original.Text = "Good morning!";
        Check(editor.Retry.IsEnabled && editor.ReadOriginal.IsEnabled && editor.SlowOriginal.IsEnabled
            && !editor.ReadAnswer.IsEnabled, "pronunciation available before translation");
        editor.ClearOriginal.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Check(editor.Original.Text == "" && !editor.ClearOriginal.IsEnabled, "clear manual input");
        Render(home, "home.png");
        home.Exiting = true;
        home.Close();
        var result = new ResultWindow("auto","zh-CN");
        var panel = result.Panel;
        panel.Original.Text = "Your party is full. Remove a player before entering the dungeon.";
        panel.Answer.Text = "你的队伍已满。请移除一名玩家后再进入地下城。";
        panel.SceneLabel.Text = "自动 · 游戏";
        panel.ReadAnswer.IsEnabled = panel.SlowAnswer.IsEnabled = panel.CopyAnswer.IsEnabled = true;
        panel.Retry.Content = "重新翻译";
        panel.Feedback.Text = "选中文字可单独朗读";
        result.Status.Text = "本地 AI · 翻译完成";
        Render(result, "result.png");
        result.Close();
        var online = new ResultWindow("auto","zh-CN",false);
        Check(online.Panel.SceneButton.Visibility == Visibility.Collapsed && online.Status.Text.Contains("Google"), "online mode visible");
        online.Close();

        using var sample = new Bitmap(860,360);
        using (var g = Graphics.FromImage(sample))
        using (var f = new Font("Segoe UI", 20))
        {
            g.Clear(System.Drawing.Color.White);
            g.DrawString("Welcome to screenshot translation!", f, System.Drawing.Brushes.Black, 120,100);
        }
        foreach (bool cancel in new [] { false, true })
        {
            using var overlay = new CaptureOverlay(sample, new Rectangle(-860,0,sample.Width,sample.Height));
            void Mouse(uint msg, int x, int y) => SendMessage(overlay.Handle, msg, 0, (y << 16) | x);
            Mouse(0x201,100,80);
            Mouse(0x200,600,175);
            Mouse(0x202,600,175);
            Check(overlay.DialogResult == Forms.DialogResult.None, "mouse release does not translate");
            Check(overlay.ScreenArea == new Rectangle(-760,80,500,95), "negative monitor origin");
            if (cancel)
            {
                Mouse(0x204,180,123);
                Check(overlay.DialogResult == Forms.DialogResult.Cancel, "right button cancels");
                continue;
            }
            using var preview = new Bitmap(sample.Width, sample.Height);
            overlay.DrawToBitmap(preview, new Rectangle(0,0,sample.Width,sample.Height));
            preview.Save(Path.Combine(AppContext.BaseDirectory, "selection.png"));
            Mouse(0x201,180,123);
            Mouse(0x202,180,123);
            Check(overlay.DialogResult == Forms.DialogResult.OK, "click inside confirms");
            using var crop = overlay.Crop();
            Check(crop.Width == 500 && crop.Height == 95 && crop.GetPixel(0,0).ToArgb() == System.Drawing.Color.White.ToArgb(),
                "exact crop from original, no overlay");
        }
        app.Shutdown();
    }
}
