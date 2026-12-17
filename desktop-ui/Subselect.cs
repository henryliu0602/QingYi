using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QingYi
{
    // No new screen capture. The transparent strip receives input only for the
    // lifetime of this modal operation. Pixels are relative to the saved image.
    internal static class Subselect
    {
        internal static Rectangle Pick(Rectangle originalScreenRect)
        {
            if (originalScreenRect.Width < 3 || originalScreenRect.Height < 3)
                return Rectangle.Empty;
            using (var layer = new Layer(originalScreenRect))
            {
                return layer.ShowDialog() == DialogResult.OK ? layer.Choice : Rectangle.Empty;
            }
        }

        private sealed class Layer : Form
        {
            [DllImport("user32.dll")]
            private static extern bool SetWindowPos(IntPtr window, IntPtr after,
                int left, int top, int width, int height, uint flags);

            private readonly Rectangle original;
            private readonly int thickness;
            private Point start;
            private bool armed, dragging, done;
            internal Rectangle Choice { get; private set; }

            internal Layer(Rectangle region)
            {
                original = region;
                thickness = Outline.Thickness(region);
                FormBorderStyle = FormBorderStyle.None;
                AutoScaleMode = AutoScaleMode.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                TopMost = true;
                DoubleBuffered = true;
                BackColor = Color.FromArgb(28, 44, 69);
                // Tint, rather than cutting a hole that also passes mouse events
                // through to the app during this short, interactive operation.
                Opacity = Outline.DragAlpha / 255.0;
                Cursor = Cursors.Cross;
                Bounds = region;
            }

            protected override void OnShown(EventArgs e)
            {
                base.OnShown(e);
                // Reassert physical bounds after the per-monitor DPI transition.
                if (!SetWindowPos(Handle, new IntPtr(-1), original.X, original.Y,
                    original.Width, original.Height, 0x0010) ||
                    PointToScreen(Point.Empty) != original.Location || ClientSize != original.Size)
                {
                    Finish(false);
                    return;
                }
                Activate();
                armed = true;
            }

            private void Finish(bool accept)
            {
                if (done) return;
                done = true;
                dragging = false;
                Capture = false;
                DialogResult = accept ? DialogResult.OK : DialogResult.Cancel;
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (done || !armed) return;
                if (e.Button == MouseButtons.Right) { Finish(false); return; }
                if (e.Button != MouseButtons.Left) return;
                start = e.Location;
                dragging = true;
                Capture = true;
                Choice = Rectangle.Empty;
                Invalidate();
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (!dragging) return;
                Choice = Snip.RegionBetween(start, e.Location, original.Size);
                Invalidate();
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (!dragging || e.Button != MouseButtons.Left) return;
                Choice = Snip.RegionBetween(start, e.Location, original.Size);
                dragging = false;
                Capture = false;
                if (Choice.Width >= 3 && Choice.Height >= 3) Finish(true);
                else { Choice = Rectangle.Empty; Invalidate(); }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g = e.Graphics;
                if (dragging && !Choice.IsEmpty)
                {
                    Outline.DrawDrag(g, Choice, thickness, true);
                    return;
                }
                // Mark the limits of the original crop before the next drag.
                var r = ClientRectangle;
                if (r.Width <= 1 || r.Height <= 1) return;
                r.Width--; r.Height--;
                using (var stroke = new Pen(Color.FromArgb(68, 142, 255), 3 * thickness))
                    g.DrawRectangle(stroke, r);
                using (var corners = new SolidBrush(Color.White))
                {
                    int n = Math.Min(4 * thickness, Math.Min(ClientSize.Width, ClientSize.Height) / 3);
                    g.FillRectangle(corners, 0, 0, n, n);
                    g.FillRectangle(corners, ClientSize.Width - n, 0, n, n);
                    g.FillRectangle(corners, 0, ClientSize.Height - n, n, n);
                    g.FillRectangle(corners, ClientSize.Width - n, ClientSize.Height - n, n, n);
                }
            }

            protected override bool ProcessCmdKey(ref Message msg, Keys keys)
            {
                if ((keys & Keys.KeyCode) != Keys.Escape) return base.ProcessCmdKey(ref msg, keys);
                Finish(false);
                return true;
            }

            protected override void OnDeactivate(EventArgs e)
            {
                base.OnDeactivate(e);
                if (armed) Finish(false);
            }

            protected override void WndProc(ref Message m)
            {
                // Cancel rather than applying a shifted crop after a display change.
                if (armed && (m.Msg == 0x007E || m.Msg == 0x001F || m.Msg == 0x02E0))
                    Finish(false);
                base.WndProc(ref m);
            }
        }
    }
}
