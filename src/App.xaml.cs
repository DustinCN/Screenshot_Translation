using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Forms = System.Windows.Forms;

namespace SnipTranslate;

public partial class App : Application
{
    private readonly Settings settings = Settings.Load();
    private readonly Recognizer recognizer = new();
    private readonly SemaphoreSlim modelLock = new(1);
    private EventWaitHandle? wake;
    private RegisteredWaitHandle? listener;
    private Hotkeys? hotkeys;
    private HomeWindow? home;
    private ResultWindow? result;
    private Forms.NotifyIcon? tray;
    private Icon? icon;
    private bool capturing;
    private bool quitting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\SnipTranslate.Panel.813A6E", out bool first);
        if (!first) { wake.Set(); Shutdown(); return; }
        listener = ThreadPool.RegisterWaitForSingleObject(wake,
            (_, _) => Dispatcher.InvokeAsync(OpenPanel), null, Timeout.Infinite, false);
        Forms.Application.EnableVisualStyles();
        hotkeys = new Hotkeys();
        home = new HomeWindow(settings, hotkeys);
        MainWindow = home;
        hotkeys.Invoked += () =>
        {
            if (home.Recording) home.StopRecording();
            else Capture();
        };
        home.CaptureRequested += Capture;
        home.ExitRequested += Quit;
        home.ShortcutChanged += UpdateTray;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("开始截图", null, (_, _) => Capture());
        menu.Items.Add("打开截译", null, (_, _) => OpenPanel());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => Quit());
        icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? SystemIcons.Application;
        tray = new Forms.NotifyIcon { Icon = icon, ContextMenuStrip = menu, Visible = true };
        tray.MouseClick += (_, mouse) => { if (mouse.Button == Forms.MouseButtons.Left) OpenPanel(); };
        UpdateTray();
        OpenPanel();
    }

    private void UpdateTray()
    {
        if (tray == null) return;
        tray.Text = $"截译  ·  {settings.Hotkey}";
        tray.ContextMenuStrip!.Items[0].Text = $"开始截图     {settings.Hotkey}";
    }

    private void OpenPanel()
    {
        if (quitting || capturing || home == null) return;
        home.Show();
        home.WindowState = WindowState.Normal;
        home.Activate();
        home.Editor.Original.Focus();
    }

    private async void Capture()
    {
        if (capturing || quitting || home == null) return;
        capturing = true;
        bool ownsCapture = true;
        bool wasOpen = home.IsVisible && home.WindowState != WindowState.Minimized;
        bool restore = false;
        try
        {
            home.Hide();
            result?.Close();
            // Wait for the compositor to remove our own windows before freezing the desktop.
            await Task.Delay(125);
            if (quitting) return;
            var bounds = Forms.SystemInformation.VirtualScreen;
            Bitmap crop;
            Rectangle area;
            using (var frame = CaptureOverlay.Freeze(bounds))
            using (var overlay = new CaptureOverlay(frame, bounds))
            {
                if (overlay.ShowDialog() != Forms.DialogResult.OK)
                {
                    restore = wasOpen;
                    return;
                }
                crop = overlay.Crop();
                area = overlay.ScreenArea;
            }
            using (crop)
            {
                var popup = new ResultWindow(settings.Source, settings.Target, settings.UseLocalAi);
                result = popup;
                popup.Closed += (_, _) => { if (result == popup) result = null; };
                popup.CaptureRequested += Capture;
                popup.ShowNear(area);
                // A new hotkey may supersede this request without waiting for OCR or the network.
                capturing = false;
                ownsCapture = false;
                await popup.Process(crop, ReadAsync);
            }
        }
        catch (Exception ex)
        {
            if (!quitting)
            {
                MessageBox.Show("无法完成截图，请重试。\n" + ex.Message, "截译", MessageBoxButton.OK, MessageBoxImage.Warning);
                restore = true;
            }
        }
        finally
        {
            if (ownsCapture) capturing = false;
            if (restore) OpenPanel();
        }
    }

    private async Task<string> ReadAsync(Bitmap crop, string source, CancellationToken token)
    {
        await modelLock.WaitAsync(token);
        try { return await Task.Run(() => recognizer.Read(crop, source, token), token); }
        finally { modelLock.Release(); }
    }

    private void Quit()
    {
        quitting = true;
        if (home != null) home.Exiting = true;
        result?.Close();
        Shutdown();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        if (home != null) home.Exiting = true;
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        quitting = true;
        if (tray != null)
        {
            tray.Visible = false;
            tray.ContextMenuStrip?.Dispose();
            tray.Dispose();
        }
        icon?.Dispose();
        hotkeys?.Dispose();
        listener?.Unregister(null);
        wake?.Dispose();
        LocalTranslator.Shared.Unload();
        if (modelLock.Wait(0)) recognizer.Dispose();
        base.OnExit(e);
    }
}
