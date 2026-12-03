using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace DcsShaderCacheCleaner
{
    static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(18, 22, 28);
        public static readonly Color HeaderBg = Color.FromArgb(24, 30, 39);
        public static readonly Color Card = Color.FromArgb(28, 34, 43);
        public static readonly Color CardHover = Color.FromArgb(34, 41, 52);
        public static readonly Color Border = Color.FromArgb(44, 52, 64);
        public static readonly Color Text = Color.FromArgb(230, 234, 240);
        public static readonly Color Dim = Color.FromArgb(139, 149, 164);
        public static readonly Color Green = Color.FromArgb(63, 185, 80);
        public static readonly Color Amber = Color.FromArgb(232, 166, 54);
        public static readonly Color Red = Color.FromArgb(240, 84, 84);
        public static readonly Color Blue = Color.FromArgb(88, 166, 255);
        public static readonly Color Accent = Color.FromArgb(47, 129, 247);
        public static readonly Color AccentHover = Color.FromArgb(74, 148, 255);

        public static readonly Font Small = new Font("Segoe UI", 8.25f);
        public static readonly Font SmallBold = new Font("Segoe UI Semibold", 8.25f);
        public static readonly Font Normal = new Font("Segoe UI", 9.75f);
        public static readonly Font NormalBold = new Font("Segoe UI Semibold", 9.75f);
        public static readonly Font Heading = new Font("Segoe UI Semibold", 11.25f);
        public static readonly Font Big = new Font("Segoe UI Semibold", 13f);
        public static readonly Font Title = new Font("Segoe UI Semibold", 16f);

        public static float S = 1f;
        public static int D(float v) { return (int)Math.Round(v * S); }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = rad * 2;
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Text1(Graphics g, string s, Font f, Color c, Rectangle r, TextFormatFlags extra = 0)
        {
            TextRenderer.DrawText(g, s, f, r, c, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | extra);
        }

        public static string Bytes(long b)
        {
            if (b < 1024) return b + " B";
            double v = b; string[] u = { "KB", "MB", "GB", "TB" }; int i = -1;
            do { v /= 1024; i++; } while (v >= 1024 && i < u.Length - 1);
            return v.ToString(v >= 100 ? "0" : v >= 10 ? "0.0" : "0.00") + " " + u[i];
        }
    }

    /// <summary>App logo: rounded square with a "refresh" arrow.</summary>
    static class Logo
    {
        public static void Draw(Graphics g, RectangleF r)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = r.Width;
            using (var path = Theme.Round(r, s * 0.22f))
            using (var br = new LinearGradientBrush(r, Color.FromArgb(47, 129, 247), Color.FromArgb(20, 184, 166), 45f))
                g.FillPath(br, path);

            float cx = r.X + s / 2, cy = r.Y + s / 2, rad = s * 0.27f;
            float w = Math.Max(1.5f, s * 0.10f);
            using (var pen = new Pen(Color.White, w))
            {
                pen.StartCap = LineCap.Round;
                g.DrawArc(pen, cx - rad, cy - rad, rad * 2, rad * 2, 40, 270);
            }
            // arrow head at the end of the arc (angle 310 degrees), pointing clockwise
            double a = 310 * Math.PI / 180;
            float ex = cx + rad * (float)Math.Cos(a), ey = cy + rad * (float)Math.Sin(a);
            float dx = -(float)Math.Sin(a), dy = (float)Math.Cos(a);   // tangent
            float px = (float)Math.Cos(a), py = (float)Math.Sin(a);    // radial
            float h = s * 0.17f, hw = s * 0.13f;
            var tri = new[]
            {
                new PointF(ex + dx * h, ey + dy * h),
                new PointF(ex + px * hw - dx * h * 0.25f, ey + py * hw - dy * h * 0.25f),
                new PointF(ex - px * hw - dx * h * 0.25f, ey - py * hw - dy * h * 0.25f),
            };
            using (var br = new SolidBrush(Color.White)) g.FillPolygon(br, tri);
            // small "shader" dot in the centre
            float dr = s * 0.07f;
            using (var br = new SolidBrush(Color.FromArgb(235, 255, 255, 255))) g.FillEllipse(br, cx - dr, cy - dr, dr * 2, dr * 2);
        }

        /// <summary>Writes a multi-size PNG-compressed .ico (used by build.ps1).</summary>
        public static void WriteIcon(string file)
        {
            int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
            var pngs = new List<byte[]>();
            foreach (int s in sizes)
            {
                using (var bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Transparent);
                        Draw(g, new RectangleF(0, 0, s, s));
                    }
                    using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); pngs.Add(ms.ToArray()); }
                }
            }
            using (var fs = File.Create(file))
            using (var w = new BinaryWriter(fs))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    w.Write((byte)0); w.Write((byte)0);
                    w.Write((short)1); w.Write((short)32);
                    w.Write(pngs[i].Length); w.Write(offset);
                    offset += pngs[i].Length;
                }
                foreach (var p in pngs) w.Write(p);
            }
        }
    }

    class Header : Control
    {
        public Header() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var br = new LinearGradientBrush(ClientRectangle, Theme.HeaderBg, Theme.Bg, 90f)) g.FillRectangle(br, ClientRectangle);
            int pad = Theme.D(20), ls = Theme.D(48);
            Logo.Draw(g, new RectangleF(pad, (Height - ls) / 2f, ls, ls));
            int x = pad + ls + Theme.D(16);
            Theme.Text1(g, "DCS Shader Cache Cleaner", Theme.Title, Theme.Text, new Rectangle(x, Theme.D(16), Width - x - pad, Theme.D(32)));
            Theme.Text1(g, "Empties the fxo and metashaders2 shader caches after a DCS or graphics driver update",
                Theme.Normal, Theme.Dim, new Rectangle(x, Theme.D(48), Width - x - pad, Theme.D(22)));
            using (var p = new Pen(Theme.Border)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
        }
    }

    class Card : Control
    {
        public string Title;
        public Color Stripe = Color.Empty;

        public Card()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Theme.Bg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = Theme.Round(r, Theme.D(10)))
            {
                using (var br = new SolidBrush(Theme.Card)) g.FillPath(br, path);
                if (Stripe != Color.Empty)
                {
                    var clip = g.Clip;
                    g.SetClip(path);
                    using (var br = new SolidBrush(Stripe)) g.FillRectangle(br, 0, 0, Theme.D(5), Height);
                    g.Clip = clip;
                }
                using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, path);
            }
            g.SmoothingMode = SmoothingMode.None;
            if (!string.IsNullOrEmpty(Title))
                Theme.Text1(g, Title.ToUpperInvariant(), Theme.SmallBold, Theme.Dim, new Rectangle(Theme.D(16), Theme.D(12), Width - Theme.D(32), Theme.D(18)));
        }
    }

    class Banner : Card
    {
        public string Heading = "", Body = "";
        public char Glyph = 'i';

        int TextLeft { get { return Theme.D(64); } }
        int TextWidth { get { return Width - TextLeft - Theme.D(18); } }

        public int MeasureHeight(int width)
        {
            int tw = width - TextLeft - Theme.D(18);
            var hs = TextRenderer.MeasureText(Heading, Theme.Heading, new Size(tw, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            var bs = TextRenderer.MeasureText(Body, Theme.Normal, new Size(tw, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return Math.Max(Theme.D(72), Theme.D(14) + hs.Height + Theme.D(4) + bs.Height + Theme.D(16));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int cs = Theme.D(30);
            var c = new Rectangle(Theme.D(20), Theme.D(16), cs, cs);
            using (var br = new SolidBrush(Color.FromArgb(48, Stripe))) g.FillEllipse(br, c);
            using (var pen = new Pen(Stripe, Math.Max(1.5f, Theme.S * 1.5f))) g.DrawEllipse(pen, c);
            TextRenderer.DrawText(g, Glyph.ToString(), Theme.NormalBold, c, Stripe, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            var hs = TextRenderer.MeasureText(Heading, Theme.Heading, new Size(TextWidth, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            var hr = new Rectangle(TextLeft, Theme.D(14), TextWidth, hs.Height);
            TextRenderer.DrawText(g, Heading, Theme.Heading, hr, Theme.Text, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            var brc = new Rectangle(TextLeft, hr.Bottom + Theme.D(4), TextWidth, Height - hr.Bottom - Theme.D(4));
            TextRenderer.DrawText(g, Body, Theme.Normal, brc, Theme.Dim, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }

    class InfoRow
    {
        public string Name, Value, Note;
        public Color NoteColor = Theme.Dim;
    }

    class InfoCard : Card
    {
        public readonly List<InfoRow> Rows = new List<InfoRow>();
        static int RowH { get { return Theme.D(68); } }

        public int PreferredHeight { get { return Theme.D(38) + Math.Max(1, Rows.Count) * RowH + Theme.D(6); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            int x = Theme.D(16), w = Width - Theme.D(32), y = Theme.D(36);
            for (int i = 0; i < Rows.Count; i++)
            {
                var r = Rows[i];
                if (i > 0) using (var p = new Pen(Theme.Border)) g.DrawLine(p, x, y - Theme.D(4), x + w, y - Theme.D(4));
                Theme.Text1(g, r.Name, Theme.Small, Theme.Dim, new Rectangle(x, y, w, Theme.D(18)));
                Theme.Text1(g, r.Value, Theme.Big, Theme.Text, new Rectangle(x - Theme.D(1), y + Theme.D(16), w, Theme.D(28)));
                Theme.Text1(g, r.Note, Theme.SmallBold, r.NoteColor, new Rectangle(x, y + Theme.D(44), w, Theme.D(18)));
                y += RowH;
            }
        }
    }

    class FlatButton : Control
    {
        public bool Primary;
        bool hover, down;

        public FlatButton()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Theme.Bg;
            Cursor = Cursors.Hand;
            Font = Theme.NormalBold;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fill, border, text;
            if (!Enabled) { fill = Theme.Card; border = Theme.Border; text = Color.FromArgb(90, 100, 114); }
            else if (Primary) { fill = down ? Theme.Accent : hover ? Theme.AccentHover : Theme.Accent; border = fill; text = Color.White; }
            else { fill = hover ? Theme.CardHover : Theme.Card; border = hover ? Theme.Dim : Theme.Border; text = Theme.Text; }
            using (var path = Theme.Round(r, Theme.D(7)))
            {
                using (var br = new SolidBrush(fill)) g.FillPath(br, path);
                using (var pen = new Pen(border)) g.DrawPath(pen, path);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    class ProgressLine : Control
    {
        float value;
        public float Value { get { return value; } set { this.value = Math.Max(0, Math.Min(1, value)); Invalidate(); } }

        public ProgressLine() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true); BackColor = Theme.Bg; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float rad = Height / 2f;
            using (var p = Theme.Round(new RectangleF(0, 0, Width - 1, Height - 1), rad))
            using (var br = new SolidBrush(Theme.Border)) g.FillPath(br, p);
            float w = (Width - 1) * value;
            if (w >= Height)
                using (var p = Theme.Round(new RectangleF(0, 0, w, Height - 1), rad))
                using (var br = new SolidBrush(Theme.Accent)) g.FillPath(br, p);
        }
    }

    /// <summary>One cache folder line with a checkbox and an "Open" link.</summary>
    class FolderRow : Control
    {
        public CacheInfo Info;
        public string Caption;
        public bool First;
        public bool Stale;   // contains files older than the latest DCS / driver update
        bool isChecked = true, hover, hoverOpen;
        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return isChecked && Info.Exists && Info.Files > 0; }
            set { isChecked = value; Invalidate(); }
        }

        public FolderRow()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
            Cursor = Cursors.Hand;
        }

        bool Selectable { get { return Info.Exists && Info.Files > 0; } }
        Rectangle OpenRect { get { return new Rectangle(Width - Theme.D(60), 0, Theme.D(48), Height); } }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool ho = Info.Exists && OpenRect.Contains(e.Location);
            if (!hover || ho != hoverOpen) { hover = true; hoverOpen = ho; Invalidate(); }
            Cursor = (ho || Selectable) ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hover = false; hoverOpen = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            if (Info.Exists && OpenRect.Contains(e.Location))
            {
                try { System.Diagnostics.Process.Start("explorer.exe", "\"" + Info.Path + "\""); } catch { }
                return;
            }
            if (!Selectable || !Enabled) return;
            isChecked = !isChecked;
            Invalidate();
            if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(hover && Selectable ? Theme.CardHover : Theme.Card);
            if (!First) using (var p = new Pen(Theme.Border)) g.DrawLine(p, Theme.D(12), 0, Width - Theme.D(12), 0);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            int bs = Theme.D(18);
            var box = new RectangleF(Theme.D(16), (Height - bs) / 2f, bs, bs);
            using (var path = Theme.Round(box, Theme.D(4)))
            {
                if (Checked)
                {
                    using (var br = new SolidBrush(Theme.Accent)) g.FillPath(br, path);
                    using (var pen = new Pen(Color.White, Math.Max(1.6f, Theme.S * 2f)))
                    {
                        pen.StartCap = pen.EndCap = LineCap.Round;
                        g.DrawLines(pen, new[]
                        {
                            new PointF(box.X + bs * 0.24f, box.Y + bs * 0.52f),
                            new PointF(box.X + bs * 0.43f, box.Y + bs * 0.70f),
                            new PointF(box.X + bs * 0.77f, box.Y + bs * 0.32f),
                        });
                    }
                }
                else
                    using (var pen = new Pen(Selectable ? Theme.Dim : Theme.Border, Math.Max(1f, Theme.S * 1.3f))) g.DrawPath(pen, path);
            }
            g.SmoothingMode = SmoothingMode.None;

            int x = Theme.D(46), right = Width - Theme.D(68), sizeW = Theme.D(250);
            Color main = Info.Exists ? Theme.Text : Theme.Dim;
            Theme.Text1(g, Caption, Theme.NormalBold, main, new Rectangle(x, Theme.D(7), right - sizeW - x, Theme.D(20)));
            Theme.Text1(g, Info.Path, Theme.Small, Theme.Dim, new Rectangle(x, Theme.D(27), right - sizeW - x, Theme.D(16)), TextFormatFlags.PathEllipsis);

            var sr = new Rectangle(right - sizeW, Theme.D(7), sizeW, Theme.D(20));
            var fr = new Rectangle(right - sizeW, Theme.D(27), sizeW, Theme.D(16));
            if (!Info.Exists)
                Theme.Text1(g, "not present", Theme.Normal, Theme.Dim, sr, TextFormatFlags.Right);
            else if (Info.Files == 0)
                Theme.Text1(g, "empty", Theme.Normal, Theme.Green, sr, TextFormatFlags.Right);
            else
            {
                Theme.Text1(g, Theme.Bytes(Info.Bytes), Theme.NormalBold, Theme.Text, sr, TextFormatFlags.Right);
                string line = Info.Files.ToString("N0") + (Info.Files == 1 ? " file" : " files");
                if (Info.Oldest.HasValue) line += "  ·  oldest " + Info.Oldest.Value.ToString("yyyy-MM-dd HH:mm");
                Theme.Text1(g, line, Stale ? Theme.SmallBold : Theme.Small, Stale ? Theme.Amber : Theme.Dim, fr, TextFormatFlags.Right);
            }
            if (Info.Exists)
            {
                var f = hoverOpen ? new Font(Theme.Normal, FontStyle.Underline) : Theme.Normal;
                Theme.Text1(g, "Open", f, hoverOpen ? Theme.AccentHover : Theme.Blue, OpenRect, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                if (hoverOpen) f.Dispose();
            }
        }
    }
}
