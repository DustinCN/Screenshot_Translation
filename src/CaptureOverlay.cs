using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SnipTranslate;

internal sealed class CaptureOverlay : Form
{
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

    private readonly Bitmap frame;
    private readonly Rectangle desktop;
    private readonly Selection selection = new();
    private readonly SolidBrush dim = new(Color.FromArgb(108, 5, 16, 27));
    private readonly Color mint = Color.FromArgb(48, 232, 194);
    private readonly SolidBrush tooltip = new(Color.FromArgb(246, 18, 36, 46));
    private readonly SolidBrush accent;
    private readonly Font label;
    private readonly float scale;
    private readonly Pen outline;
    private Point pointer;
    private bool armed;

    internal Rectangle ScreenArea => new(new Point(desktop.X + selection.Area.X, desktop.Y + selection.Area.Y), selection.Area.Size);
    internal Bitmap Crop() => frame.Clone(selection.Area, PixelFormat.Format32bppRgb);

    internal static Bitmap Freeze(Rectangle bounds)
    {
        var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb);
        try
        {
            using var g = Graphics.FromImage(bitmap);
            g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
            return bitmap;
        }
        catch { bitmap.Dispose(); throw; }
    }

    internal CaptureOverlay(Bitmap frame, Rectangle desktop)
    {
        this.frame = frame;
        this.desktop = desktop;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        Cursor = Cursors.Cross;
        Bounds = desktop;
        DoubleBuffered = true;
        SetStyle(ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        pointer = Cursor.Position - (Size)desktop.Location;
        scale = Math.Clamp(DeviceDpi / 96f, 1f, 3f);
        label = new Font("Microsoft YaHei UI", 13 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        outline = new Pen(mint, Math.Max(2, 1.5f * scale));
        accent = new SolidBrush(mint);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        // WinForms can constrain a new form to one display. Restore physical desktop coordinates.
        SetWindowPos(Handle, -1, desktop.X, desktop.Y, desktop.Width, desktop.Height, 0x0040);
        Activate();
        armed = true;
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (armed && DialogResult == DialogResult.None) DialogResult = DialogResult.Cancel;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) DialogResult = DialogResult.Cancel;
        if (e.KeyCode == Keys.Enter && selection.State == Phase.Selected) DialogResult = DialogResult.OK;
        base.OnKeyDown(e);
    }

    private Point Clamp(Point pt) => new(Math.Clamp(pt.X, 0, frame.Width), Math.Clamp(pt.Y, 0, frame.Height));

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Right) { DialogResult = DialogResult.Cancel; return; }
        if (e.Button != MouseButtons.Left) return;
        pointer = Clamp(e.Location);
        selection.Down(pointer);
        Capture = true;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        pointer = Clamp(e.Location);
        selection.Move(pointer);
        Cursor = selection.Locked && selection.Area.Contains(pointer) ? Cursors.Hand : Cursors.Cross;
        if (!selection.Locked) Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        pointer = Clamp(e.Location);
        bool confirmed = selection.Up(pointer);
        Capture = false;
        if (confirmed) DialogResult = DialogResult.OK;
        else Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.DrawImageUnscaled(frame, Point.Empty);
        var r = selection.Area;
        if (r.Width > 0 && r.Height > 0)
        {
            g.ExcludeClip(r);
            g.FillRectangle(dim, ClientRectangle);
            g.ResetClip();
            g.DrawRectangle(outline, r);
            int s = (int)(4 * scale);
            foreach (int x in new[] { r.Left, r.Right })
                foreach (int y in new[] { r.Top, r.Bottom })
                {
                    g.FillRectangle(Brushes.White, x - s, y - s, 2 * s, 2 * s);
                    g.DrawRectangle(outline, x - s, y - s, 2 * s, 2 * s);
                }
        }
        else g.FillRectangle(dim, ClientRectangle);

        var monitor = Screen.FromPoint(pointer + (Size)desktop.Location).Bounds;
        monitor.Offset(-desktop.X, -desktop.Y);
        string hint = selection.State switch
        {
            Phase.Ready => "左键拖动框选     ·     右键或 Esc 取消",
            Phase.Corner => "点击对角确定范围     ·     右键取消",
            Phase.Dragging => $"{r.Width} × {r.Height}    松开锁定范围     ·     右键取消",
            _ => $"{r.Width} × {r.Height}    单击框内翻译     ·     框外重选     ·     右键取消"
        };
        int gap = (int)(14 * scale);
        var size = TextRenderer.MeasureText(hint, label);
        int width = size.Width + 3 * gap, height = size.Height + gap;
        int left = selection.Locked ? r.Left : pointer.X + gap;
        int top = selection.Locked ? r.Bottom + gap : pointer.Y + 2 * gap;
        if (top + height + gap > monitor.Bottom)
            top = (selection.Locked ? r.Top : pointer.Y) - height - gap;
        left = Math.Clamp(left, monitor.Left + gap, Math.Max(monitor.Left + gap, monitor.Right - width - gap));
        top = Math.Clamp(top, monitor.Top + gap, Math.Max(monitor.Top + gap, monitor.Bottom - height - gap));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.FillRoundedRectangle(tooltip, new Rectangle(left, top, width, height), new Size(gap / 2, gap / 2));
        g.FillEllipse(accent, left + gap, top + height / 2 - gap / 4, gap / 2, gap / 2);
        TextRenderer.DrawText(g, hint, label, new Point(left + 2 * gap, top + gap / 2), Color.White,
            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            label.Dispose();
            outline.Dispose();
            accent.Dispose();
            tooltip.Dispose();
            dim.Dispose();
        }
        base.Dispose(disposing);
    }
}
