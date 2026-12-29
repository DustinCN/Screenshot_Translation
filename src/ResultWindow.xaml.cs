using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace SnipTranslate;

internal partial class ResultWindow : Window
{
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);

    internal event Action? CaptureRequested;

    internal ResultWindow(string source, string target, bool local = true)
    {
        InitializeComponent();
        Panel.StatusChanged += text => Status.Text = text;
        Panel.Configure(source, target, local, screenshot: true);
        Closed += (_, _) => Panel.Cancel();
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

    internal Task Process(Bitmap crop, Func<Bitmap, string, CancellationToken, Task<string>> read)
        => Panel.Translate((source, token) => read(crop, source, token));

    private void DragBar(object sender, MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); }
    private void Dismiss(object sender, RoutedEventArgs e) => Close();
    private void BeginSnip(object sender, RoutedEventArgs e) => CaptureRequested?.Invoke();
    private async void KeyPressed(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            await Panel.Translate();
        }
    }
}
