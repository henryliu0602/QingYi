using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QingYi
{
    internal static class Snip
    {
        [DllImport("dwmapi.dll")] private static extern int DwmFlush();
        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dest, int dx, int dy,
            int width, int height, IntPtr source, int sx, int sy, uint op);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after,
            int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point point, int flags);
        [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type,
            out uint dx, out uint dy);

        // Call on the UI thread after hiding the main window. The caller owns the cropped bitmap.
        public static Bitmap Capture()
        {
            Rectangle ignored;
            return Capture(out ignored);
        }

        // Physical screen coordinates, including negative origins on a multi-monitor desktop.
        internal static Bitmap Capture(out Rectangle bounds)
        {
            bounds = Rectangle.Empty;
            try
            {
                DwmFlush();
                Rectangle screen = new Rectangle(GetSystemMetrics(76), GetSystemMetrics(77),
                    GetSystemMetrics(78), GetSystemMetrics(79));
                if (screen.Width < 2 || screen.Height < 2) return null;
                using (Bitmap frame = new Bitmap(screen.Width, screen.Height, PixelFormat.Format32bppRgb))
                {
                    if (!ReadPixels(frame, screen)) return null;
                    Rectangle crop;
                    using (Overlay ui = new Overlay(frame, screen))
                    {
                        if (ui.ShowDialog() != DialogResult.OK) return null;
                        crop = ui.Selection;
                    }
                    Bitmap result = frame.Clone(crop, PixelFormat.Format32bppRgb);
                    crop.Offset(screen.Location);
                    bounds = crop;
                    return result;
                }
            }
            catch (Exception) { bounds = Rectangle.Empty; return null; }
        }

        internal static bool ReadPixels(Bitmap frame, Rectangle rect)
        {
            IntPtr src = GetDC(IntPtr.Zero);
            if (src == IntPtr.Zero) return false;
            try
            {
                using (Graphics g = Graphics.FromImage(frame))
                {
                    IntPtr dst = g.GetHdc();
                    try
                    {
                        const uint SRCCOPY = 0x00CC0020, CAPTUREBLT = 0x40000000;
                        return BitBlt(dst, 0, 0, rect.Width, rect.Height, src, rect.Left, rect.Top, SRCCOPY | CAPTUREBLT);
                    }
                    finally { g.ReleaseHdc(dst); }
                }
            }
            finally { ReleaseDC(IntPtr.Zero, src); }
        }

        // Corners are inclusive pixels. The returned rectangle is relative to the bitmap,
        // including when the desktop origin is to the left of or above the primary display.
        internal static Rectangle RegionBetween(Point a, Point b, Size size)
        {
            Rectangle area = Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
                Math.Max(a.X, b.X) + 1, Math.Max(a.Y, b.Y) + 1);
            return Rectangle.Intersect(area, new Rectangle(Point.Empty, size));
        }

        private sealed class Overlay : Form
        {
            private readonly Bitmap frame;
            private readonly Rectangle screen;
            private Point first, pointer;
            private bool dragging, finished, ready;
            private Rectangle monitor;
            private float scale = 1f;
            public Rectangle Selection { get; private set; }

            internal Overlay(Bitmap image, Rectangle bounds)
            {
                frame = image;
                screen = bounds;
                AutoScaleMode = AutoScaleMode.None;
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                TopMost = true;
                DoubleBuffered = true;
                SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint, true);
                Cursor = Cursors.Cross;
                Bounds = screen;
                Point mouse = Cursor.Position;
                UpdatePointer(new Point(mouse.X - screen.X, mouse.Y - screen.Y));
            }

            protected override void OnLoad(EventArgs e)
            {
                base.OnLoad(e);
                // Set the final physical bounds after WinForms has applied its startup DPI.
                if (!SetWindowPos(Handle, new IntPtr(-1), screen.X, screen.Y, screen.Width, screen.Height, 0x10))
                    Finish(false);
            }

            protected override void OnShown(EventArgs e)
            {
                base.OnShown(e);
                Activate();
                ready = true;
                if (ClientSize != screen.Size || PointToScreen(Point.Empty) != screen.Location) Finish(false);
            }

            private void UpdatePointer(Point p)
            {
                pointer = p;
                if (monitor.Contains(p)) return;
                Point global = new Point(p.X + screen.X, p.Y + screen.Y);
                monitor = Screen.FromPoint(global).Bounds;
                monitor.Offset(-screen.X, -screen.Y);
                uint x, y;
                try
                {
                    scale = GetDpiForMonitor(MonitorFromPoint(global, 2), 0, out x, out y) == 0
                        ? Math.Max(1f, Math.Min(4f, x / 96f)) : 1f;
                }
                catch (DllNotFoundException) { scale = 1f; }
                catch (EntryPointNotFoundException) { scale = 1f; }
            }

            private void Finish(bool accept)
            {
                if (finished) return;
                finished = true;
                dragging = false;
                Capture = false;
                DialogResult = accept ? DialogResult.OK : DialogResult.Cancel;
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button == MouseButtons.Right) { Finish(false); return; }
                if (e.Button != MouseButtons.Left || finished) return;
                UpdatePointer(e.Location);
                first = pointer;
                dragging = true;
                Capture = true;
                Invalidate();
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (finished || e.Location == pointer) return;
                UpdatePointer(e.Location);
                Invalidate();
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (finished || !dragging || e.Button != MouseButtons.Left) return;
                Selection = RegionBetween(first, e.Location, frame.Size);
                dragging = false;
                Capture = false;
                if (Selection.Width >= 3 && Selection.Height >= 3) Finish(true);
                else Invalidate();
            }

            protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
            {
                if ((keyData & Keys.KeyCode) != Keys.Escape) return base.ProcessCmdKey(ref msg, keyData);
                Finish(false);
                return true;
            }

            protected override void OnDeactivate(EventArgs e)
            {
                base.OnDeactivate(e);
                if (ready) Finish(false);
            }

            protected override void WndProc(ref Message m)
            {
                // Cancel on a display change or a system interruption, never return shifted pixels.
                if (ready && (m.Msg == 0x007E || m.Msg == 0x001F || m.Msg == 0x02E0)) Finish(false);
                base.WndProc(ref m);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Rectangle selection = dragging ? RegionBetween(first, pointer, frame.Size) : Rectangle.Empty;
                DrawOverlay(e.Graphics, frame, pointer, monitor, selection, scale);
            }
        }

        internal static void DrawOverlay(Graphics g, Bitmap frame, Point cursor, Rectangle monitor,
            Rectangle selection, float scale)
        {
            g.DrawImageUnscaled(frame, 0, 0);
            GraphicsState state = g.Save();
            if (!selection.IsEmpty) g.ExcludeClip(selection);
            using (Brush shade = new SolidBrush(Color.FromArgb(51, 28, 44, 69)))
                g.FillRectangle(shade, 0, 0, frame.Width, frame.Height);
            g.Restore(state);
            string text = "拖动框选    ·    Esc 或右键取消";
            state = g.Save();
            if (!selection.IsEmpty)
            {
                int thickness = Math.Max(1, Math.Min(4, (int)Math.Round(scale, MidpointRounding.AwayFromZero)));
                Outline.DrawDrag(g, selection, thickness, false);
                text = selection.Width + " × " + selection.Height + "    ·    松开翻译";
            }
            using (Font font = new Font("Microsoft YaHei UI", 14 * scale, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Brush panel = new SolidBrush(Color.FromArgb(242, 48, 65, 93)))
            using (Brush accent = new SolidBrush(Color.FromArgb(181, 211, 255)))
            using (Pen indicator = new Pen(Color.FromArgb(115, 255, 255, 255), scale))
            using (GraphicsPath outline = new GraphicsPath())
            {
                SizeF size = g.MeasureString(text, font);
                float width = size.Width + 46 * scale, height = size.Height + 18 * scale;
                float gap = 15 * scale, d = 20 * scale;
                PointF pos = HintPosition(cursor, monitor, selection, width, height, gap);
                float x = pos.X, y = pos.Y;
                outline.AddArc(x, y, d, d, 180, 90);
                outline.AddArc(x + width - d, y, d, d, 270, 90);
                outline.AddArc(x + width - d, y + height - d, d, d, 0, 90);
                outline.AddArc(x, y + height - d, d, d, 90, 90);
                outline.CloseFigure();
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillPath(panel, outline);
                g.DrawPath(indicator, outline);
                float cx = x + 19 * scale, cy = y + height / 2;
                g.DrawEllipse(indicator, cx - 7 * scale, cy - 7 * scale, 14 * scale, 14 * scale);
                g.FillEllipse(accent, cx - 4 * scale, cy - 4 * scale, 8 * scale, 8 * scale);
                g.DrawString(text, font, Brushes.White, x + 32 * scale, y + 9 * scale);
            }
            g.Restore(state);
        }

        // Keep the hint outside a drag at a monitor edge whenever any side fits.
        internal static PointF HintPosition(Point cursor, Rectangle monitor, Rectangle selection,
            float width, float height, float gap)
        {
            float right = monitor.Right - width - gap, bottom = monitor.Bottom - height - gap;
            float left = monitor.Left + gap, top = monitor.Top + gap;
            float x = Math.Max(left, Math.Min(cursor.X + gap, right));
            float y = Math.Max(top, Math.Min(cursor.Y + gap, bottom));
            if (!selection.IsEmpty)
            {
                float above = selection.Top - height - gap, below = selection.Bottom + gap;
                if (below <= bottom && (cursor.Y >= selection.Top + selection.Height / 2 || above < top))
                    return new PointF(x, below);
                if (above >= top) return new PointF(x, above);
                if (selection.Right + gap <= right) return new PointF(selection.Right + gap, y);
                if (selection.Left - gap - width >= left) return new PointF(selection.Left - gap - width, y);
            }
            // Full-screen regions have no free side. Stay away from the pointer.
            if (cursor.Y + gap > bottom) y = Math.Max(top, cursor.Y - height - gap);
            return new PointF(x, y);
        }
    }
}
