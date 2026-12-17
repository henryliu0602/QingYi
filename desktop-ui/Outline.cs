using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QingYi
{
    // The desktop remains visible and interactive. No bitmap is kept by this outline.
    // All calls run on the same UI thread as the translation bar.
    internal sealed class Outline : IDisposable
    {
        // A translucent wash reads as a selection even against a white document.
        // Draw it separately from both the source bitmap and the solid edges.
        internal static readonly Color MistBlue = Color.FromArgb(42, 116, 235);
        internal static readonly Color Frame = Color.FromArgb(147, 170, 204);
        internal static readonly Color Tip = Color.FromArgb(88, 116, 168);
        internal const byte SelectedAlpha = 18, DragAlpha = 31;
        private readonly Strip[] strips = new Strip[4];
        private Strip wash=null;
        private bool disposed;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeBox
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromRect(ref NativeBox box, uint flags);
        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr monitor, int kind, out uint x, out uint y);

        // Coordinates from the snipping overlay are already physical pixels. Scale
        // only the line width, using the monitor with the largest intersection.
        internal static int Thickness(Rectangle r)
        {
            var box = new NativeBox { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom };
            uint x, y;
            if (GetDpiForMonitor(MonitorFromRect(ref box, 2), 0, out x, out y) != 0) return 1;
            return Math.Max(1, Math.Min(4, (int)Math.Round(x / 96.0, MidpointRounding.AwayFromZero)));
        }

        internal static Rectangle[] Edges(Rectangle r, int thickness)
        {
            int t = thickness;
            if (r.Width <= 0 || r.Height <= 0 || t <= 0) return new Rectangle[0];
            return new[] {
                new Rectangle(r.Left - t, r.Top - t, r.Width + 2*t, t),
                new Rectangle(r.Left - t, r.Bottom, r.Width + 2*t, t),
                new Rectangle(r.Left - t, r.Top, t, r.Height),
                new Rectangle(r.Right, r.Top, t, r.Height)
            };
        }

        // Darker tips distinguish the four corners even on busy backgrounds.
        private static Rectangle[] Tips(Rectangle edge)
        {
            bool horizontal = edge.Width >= edge.Height;
            int length = Math.Max(edge.Width, edge.Height);
            int tip = Math.Min(length / 3, 10 * Math.Min(edge.Width, edge.Height));
            if (tip < 1) return new Rectangle[0];
            return horizontal
                ? new[] { new Rectangle(edge.Left, edge.Top, tip, edge.Height),
                          new Rectangle(edge.Right-tip, edge.Top, tip, edge.Height) }
                : new[] { new Rectangle(edge.Left, edge.Top, edge.Width, tip),
                          new Rectangle(edge.Left, edge.Bottom-tip, edge.Width, tip) };
        }

        internal static System.Windows.Media.SolidColorBrush Brush(Color c, byte alpha=255)
        {
            var brush = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromArgb(alpha, c.R, c.G, c.B));
            brush.Freeze();
            return brush;
        }

#if QA
        internal static void DrawPreview(System.Windows.Media.DrawingContext g, Rectangle selected, int thickness)
        {
            Func<Rectangle, System.Windows.Rect> toRect = r => new System.Windows.Rect(r.X,r.Y,r.Width,r.Height);
            g.DrawRectangle(Brush(MistBlue, SelectedAlpha), null, toRect(selected));
            foreach (var edge in Edges(selected, thickness))
            {
                g.DrawRectangle(Brush(Frame), null, toRect(edge));
                foreach (var tip in Tips(edge)) g.DrawRectangle(Brush(Tip), null, toRect(tip));
            }
        }
#endif

        // In the live sub-selection layer the window itself applies DragAlpha.
        // In the first snip, alpha is composed only onto the preview surface.
        internal static void DrawDrag(Graphics g, Rectangle selection, int t, bool layered)
        {
            using (var tint = new SolidBrush(Color.FromArgb(layered ? 255 : DragAlpha, MistBlue)))
                g.FillRectangle(tint, selection);
            using (var white = new Pen(Color.White, Math.Max(1, t / 2f)))
                g.DrawRectangle(white, Rectangle.Inflate(selection, t, t));
            using (var frame = new SolidBrush(layered ? Color.FromArgb(0, 48, 142) : Frame))
            using (var accent = new SolidBrush(layered ? Color.FromArgb(0, 16, 65) : Tip))
            {
                foreach (var edge in Edges(selection, t))
                {
                    g.FillRectangle(frame, edge);
                    foreach (var tip in Tips(edge)) g.FillRectangle(accent, tip);
                }
            }
        }

        internal void Place(Rectangle desktopRegion, IntPtr translation = default(IntPtr))
        {
            if (disposed) return;
            if (desktopRegion.Width <= 0 || desktopRegion.Height <= 0) { Hide(); return; }
            Rectangle[] edges = Edges(desktopRegion, Thickness(desktopRegion));
#if QA
            if (edges.Length != 4) throw new InvalidOperationException("Invalid outline geometry");
#else
            try
            {
                // Keep the translation above the wash if a full-screen or dragged
                // selection leaves no free space for the result.
                IntPtr after = translation == IntPtr.Zero ? new IntPtr(-1) : translation;
                if (wash == null) wash = new Strip(true);
                wash.Place(desktopRegion, after);
                for (int i = 0; i < strips.Length; ++i)
                {
                    if (strips[i] == null) strips[i] = new Strip(false);
                    strips[i].Place(edges[i], after);
                }
            }
            catch (Win32Exception)
            {
                // A restricted desktop can deny overlay creation. Keep the translation available.
                Hide();
            }
#endif
        }

        internal void Hide()
        {
            if (wash != null) wash.Hide();
            foreach (Strip s in strips) if (s != null) s.Hide();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (wash != null) wash.DestroyHandle();
            foreach (Strip s in strips) if (s != null) s.DestroyHandle();
        }

        private sealed class Strip : NativeWindow
        {
            private const int WS_POPUP = unchecked((int)0x80000000);
            private const int WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80, WS_EX_TOPMOST = 0x8;
            private const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20;
            private const uint SWP_NOACTIVATE = 16, SWP_SHOWWINDOW = 64, SWP_HIDEWINDOW = 128;
            private const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4;
            private readonly bool isWash;
            private Rectangle surface;

            [StructLayout(LayoutKind.Sequential)]
            private struct PaintData
            {
                public IntPtr Dc;
                public int Erase;
                public NativeBox Area;
                public int Restore, IncUpdate;
                public uint Reserved0, Reserved1, Reserved2, Reserved3;
                public uint Reserved4, Reserved5, Reserved6, Reserved7;
            }

            [DllImport("user32.dll", SetLastError = true)]
            private static extern bool SetWindowPos(IntPtr h, IntPtr order, int x, int y, int w, int height, uint flags);
            [DllImport("user32.dll", SetLastError = true)]
            private static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
            [DllImport("user32.dll")]
            private static extern IntPtr BeginPaint(IntPtr h, out PaintData p);
            [DllImport("user32.dll")]
            private static extern bool EndPaint(IntPtr h, ref PaintData p);
            [DllImport("user32.dll")]
            private static extern bool UpdateWindow(IntPtr h);
            [DllImport("user32.dll")]
            private static extern bool InvalidateRect(IntPtr h, IntPtr area, bool erase);

            internal Strip(bool fill)
            {
                isWash = fill;
                CreateHandle(new CreateParams {
                    Style = WS_POPUP,
                    ExStyle = WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOPMOST
                });
                if (!SetLayeredWindowAttributes(Handle, 0, isWash ? SelectedAlpha : (byte)255, 2))
                {
                    int error = Marshal.GetLastWin32Error();
                    DestroyHandle();
                    throw new Win32Exception(error);
                }
            }

            internal void Place(Rectangle r, IntPtr after)
            {
                bool resize = surface.Size != r.Size;
                surface = new Rectangle(Point.Empty, r.Size);
                if (!SetWindowPos(Handle, after, r.X, r.Y, r.Width, r.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                if (resize) InvalidateRect(Handle, IntPtr.Zero, false);
                UpdateWindow(Handle);
            }

            internal void Hide()
            {
                if (Handle != IntPtr.Zero)
                    SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0,
                        SWP_NOSIZE | SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_HIDEWINDOW);
            }

            protected override void WndProc(ref Message msg)
            {
                switch (msg.Msg)
                {
                    case 0x0084: msg.Result = new IntPtr(-1); return; // HTTRANSPARENT
                    case 0x0021: msg.Result = new IntPtr(3); return;  // MA_NOACTIVATE
                    case 0x0014: msg.Result = new IntPtr(1); return;  // WM_ERASEBKGND
                    case 0x000F: // WM_PAINT
                        PaintData paint;
                        IntPtr dc = BeginPaint(msg.HWnd, out paint);
                        try
                        {
                            if (dc != IntPtr.Zero)
                                using (Graphics g = Graphics.FromHdc(dc))
                                {
                                    g.Clear(isWash ? MistBlue : Frame);
                                    if (!isWash)
                                        using (var accent = new SolidBrush(Tip))
                                            foreach (var r in Tips(surface)) g.FillRectangle(accent, r);
                                }
                        }
                        finally { EndPaint(msg.HWnd, ref paint); }
                        return;
                }
                base.WndProc(ref msg);
            }
        }
    }
}
