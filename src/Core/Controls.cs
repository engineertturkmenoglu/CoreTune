using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CoreTune
{
    /// <summary>Yuvarlatılmış köşeli, başlıklı içerik kartı.</summary>
    public class Card : Panel
    {
        public string Title = "";
        public string Subtitle = "";
        public Action Arrange;

        public Card()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
            ForeColor = Theme.Text;
        }

        public int HeaderHeight { get { return string.IsNullOrEmpty(Title) ? Theme.S(14) : Theme.S(50); } }
        public int Pad { get { return Theme.S(18); } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Arrange != null) Arrange();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var b = new SolidBrush(Parent != null ? Parent.BackColor : Theme.Bg)) g.FillRectangle(b, ClientRectangle);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            // Düz kart rengi (içteki kontroller aynı rengi kullanır) + üst kenarda ince ışık çizgisi: hafif derinlik
            Gfx.FillRound(g, r, Theme.Sf(12), Theme.Card);
            Gfx.DrawRound(g, r, Theme.Sf(12), Theme.Border);
            using (var hl = new Pen(Color.FromArgb(14, 255, 255, 255)))
                g.DrawLine(hl, r.X + Theme.Sf(12), r.Y + 1, r.Right - Theme.Sf(12), r.Y + 1);
            g.SmoothingMode = SmoothingMode.None;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!string.IsNullOrEmpty(Title))
            {
                var g = e.Graphics;
                int x = Pad;
                TextRenderer.DrawText(g, Title, Theme.H2, new Point(x, Theme.S(15)), Theme.Text, TextFormatFlags.NoPrefix);
                if (!string.IsNullOrEmpty(Subtitle))
                {
                    var sz = TextRenderer.MeasureText(Title, Theme.H2, Size.Empty, TextFormatFlags.NoPrefix);
                    TextRenderer.DrawText(g, Subtitle, Theme.Small, new Point(x + sz.Width + Theme.S(4), Theme.S(18)), Theme.TextDim, TextFormatFlags.NoPrefix);
                }
            }
            PaintContent(e.Graphics);
        }

        protected virtual void PaintContent(Graphics g) { }
    }

    public class ToggleSwitch : Control
    {
        bool on, hover;
        public event EventHandler CheckedChanged;

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Size = new Size(Theme.S(46), Theme.S(24));
            Cursor = Cursors.Hand;
        }

        public bool Checked
        {
            get { return on; }
            set { if (on != value) { on = value; Invalidate(); } }
        }

        protected override void OnClick(EventArgs e)
        {
            if (!Enabled) return;
            on = !on;
            Invalidate();
            if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            base.OnClick(e);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(1, 1, Width - 2, Height - 2);
            Color track = on ? Theme.Accent : (hover ? Theme.Hover : Theme.Track);
            if (!Enabled) track = Gfx.Mix(track, Theme.Card, 0.6f);
            Gfx.FillRound(g, r, r.Height / 2, track);
            float k = r.Height - Theme.Sf(6);
            float kx = on ? r.Right - k - Theme.Sf(3) : r.X + Theme.Sf(3);
            using (var b = new SolidBrush(on ? Theme.Bg : Theme.TextDim))
                g.FillEllipse(b, kx, r.Y + Theme.Sf(3), k, k);
        }
    }

    public class FlatButton : Control
    {
        public bool Primary;
        public string Glyph;
        public Color? Tint;
        bool hover, down;

        public FlatButton(string text, bool primary, string glyph)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Text = text;
            Primary = primary;
            Glyph = glyph;
            Font = Theme.BodyBold;
            Height = Theme.S(36);
            Cursor = Cursors.Hand;
            AutoWidth();
        }

        public FlatButton AutoWidth()
        {
            int w = TextRenderer.MeasureText(Text, Font).Width + Theme.S(30);
            if (!string.IsNullOrEmpty(Glyph)) w += Theme.S(24);
            Width = w;
            return this;
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnClick(EventArgs e)
        {
            if (!Enabled) return;
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color accent = Tint.HasValue ? Tint.Value : Theme.Accent;
            Color fill, fg;
            if (Primary)
            {
                fill = down ? Gfx.Mix(accent, Color.Black, 0.2f) : (hover ? Gfx.Mix(accent, Color.White, 0.15f) : accent);
                fg = Theme.Bg;
            }
            else
            {
                fill = down ? Theme.Elevated : (hover ? Theme.Hover : Theme.Elevated);
                fg = Tint.HasValue ? accent : Theme.Text;
            }
            if (!Enabled) { fill = Gfx.Mix(fill, Theme.Card, 0.55f); fg = Gfx.Mix(fg, Theme.Card, 0.5f); }
            Gfx.FillRound(g, r, Theme.Sf(8), fill);
            if (!Primary) Gfx.DrawRound(g, r, Theme.Sf(8), Theme.Border);

            int x = Theme.S(15);
            int textW = TextRenderer.MeasureText(Text, Font).Width;
            int total = textW + (string.IsNullOrEmpty(Glyph) ? 0 : Theme.S(24));
            x = (Width - total) / 2;
            if (!string.IsNullOrEmpty(Glyph))
            {
                TextRenderer.DrawText(g, Glyph, Theme.IconSmall, new Rectangle(x, 0, Theme.S(20), Height), fg, Gfx.C);
                x += Theme.S(24);
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, Width - x, Height), fg, Gfx.L);
        }
    }

    public class SidebarButton : Control
    {
        public string Glyph;
        public bool Selected;
        bool hover;

        public SidebarButton(string glyph, string text)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Glyph = glyph;
            Text = text;
            Height = Theme.S(44);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(Theme.S(10), 1, Width - Theme.S(20), Height - 2);
            if (Selected) Gfx.FillRound(g, r, Theme.Sf(8), Theme.Elevated);
            else if (hover) Gfx.FillRound(g, r, Theme.Sf(8), Color.FromArgb(26, 30, 42));
            if (Selected)
                Gfx.FillRound(g, new RectangleF(Theme.S(10), Theme.S(12), Theme.S(4), Height - Theme.S(24)), Theme.Sf(2), Theme.Accent);
            Color fg = Selected ? Theme.Text : (hover ? Theme.Text : Theme.TextDim);
            TextRenderer.DrawText(g, Glyph, Theme.IconFont, new Rectangle(Theme.S(24), 0, Theme.S(26), Height), Selected ? Theme.Accent : fg, Gfx.C);
            TextRenderer.DrawText(g, Text, Selected ? Theme.BodyBold : Theme.Body, new Rectangle(Theme.S(60), 0, Width - Theme.S(66), Height), fg, Gfx.L);
        }
    }

    /// <summary>Kayan çizgi grafiği (birden fazla seri).</summary>
    public class LineGraph : Control
    {
        public class Series
        {
            public string Name;
            public Color Color;
            public float[] Data;
            public int Count;
            public string Format = "0";
            public string Suffix = "%";
        }

        public List<Series> SeriesList = new List<Series>();
        public int Capacity = 60;
        public float Max = 100f;
        public bool AutoMax;
        public bool ShowLegend = true;

        public LineGraph()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        public Series Add(string name, Color c)
        {
            var s = new Series();
            s.Name = name; s.Color = c; s.Data = new float[Capacity];
            SeriesList.Add(s);
            return s;
        }

        public void Push(Series s, float v)
        {
            Array.Copy(s.Data, 1, s.Data, 0, Capacity - 1);
            s.Data[Capacity - 1] = v;
            if (s.Count < Capacity) s.Count++;
        }

        public void Clear()
        {
            foreach (var s in SeriesList) { Array.Clear(s.Data, 0, s.Data.Length); s.Count = 0; }
            Invalidate();
        }

        /// <summary>Eksen üst sınırı: 4 aralığa bölündüğünde her çizgi tam sayı olur (10 → 2,5 yerine 8 / 12 gibi).</summary>
        static float NiceMax(float v)
        {
            float[] steps = { 4, 8, 12, 16, 20, 40, 60, 80, 100, 120, 160, 200, 300, 400, 500, 600, 800, 1000, 1200, 1600, 2000, 3000, 4000, 6000, 8000 };
            foreach (var s in steps) if (v <= s) return s;
            return (float)(Math.Ceiling(v / 4000) * 4000);
        }

        static string AxisLabel(float v)
        {
            if (v >= 10000) return (v / 1000f).ToString("0") + "k";
            return v.ToString("0");
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            int left = Theme.S(38), top = ShowLegend ? Theme.S(28) : Theme.S(6), right = Theme.S(6), bottom = Theme.S(6);
            var plot = new Rectangle(left, top, Width - left - right, Height - top - bottom);
            if (plot.Width < 10 || plot.Height < 10) return;

            float max = AutoMax ? 4 : (Max > 0 ? Max : 4);
            if (AutoMax)
            {
                float m = 0;
                foreach (var s in SeriesList)
                    for (int i = Capacity - s.Count; i < Capacity; i++) if (s.Data[i] > m) m = s.Data[i];
                max = NiceMax(m * 1.15f);
            }

            using (var pen = new Pen(Theme.Line))
            {
                pen.DashStyle = DashStyle.Dot;
                for (int i = 0; i <= 4; i++)
                {
                    int y = plot.Bottom - (int)(plot.Height * i / 4f);
                    g.DrawLine(pen, plot.Left, y, plot.Right, y);
                    string lbl = AxisLabel(max * i / 4f);
                    TextRenderer.DrawText(g, lbl, Theme.Small, new Rectangle(0, y - Theme.S(9), left - Theme.S(6), Theme.S(18)), Theme.TextFaint, Gfx.R);
                }
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (var s in SeriesList)
            {
                if (s.Count < 2) continue;
                var pts = new List<PointF>();
                for (int i = Capacity - s.Count; i < Capacity; i++)
                {
                    float x = plot.Left + plot.Width * i / (float)(Capacity - 1);
                    float v = Math.Max(0, Math.Min(max, s.Data[i]));
                    float y = plot.Bottom - plot.Height * v / max;
                    pts.Add(new PointF(x, y));
                }
                var area = new List<PointF>(pts);
                area.Add(new PointF(pts[pts.Count - 1].X, plot.Bottom));
                area.Add(new PointF(pts[0].X, plot.Bottom));
                using (var br = new LinearGradientBrush(new Rectangle(plot.X, plot.Y - 1, plot.Width, plot.Height + 2),
                    Color.FromArgb(70, s.Color), Color.FromArgb(0, s.Color), LinearGradientMode.Vertical))
                    g.FillPolygon(br, area.ToArray());
                using (var pen = new Pen(s.Color, Theme.Sf(2f)))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, pts.ToArray());
                }
            }
            g.SmoothingMode = SmoothingMode.None;

            if (ShowLegend)
            {
                int x = left;
                foreach (var s in SeriesList)
                {
                    string val = s.Count > 0 ? s.Data[Capacity - 1].ToString(s.Format) + s.Suffix : "—";
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var b = new SolidBrush(s.Color)) g.FillEllipse(b, x, Theme.S(8), Theme.S(9), Theme.S(9));
                    g.SmoothingMode = SmoothingMode.None;
                    string txt = s.Name + "  " + val;
                    TextRenderer.DrawText(g, txt, Theme.Small, new Point(x + Theme.S(14), Theme.S(4)), Theme.TextDim, TextFormatFlags.NoPrefix);
                    x += TextRenderer.MeasureText(txt, Theme.Small).Width + Theme.S(30);
                }
            }
        }
    }

    /// <summary>Halka gösterge + küçük geçmiş grafiği içeren kart.</summary>
    public class GaugeCard : Card
    {
        public float Value = -1;
        public string Line1 = "", Line2 = "";
        /// <summary>Başlığın sağında gösterilen sıcaklık (ör. "62 °C"); boşsa gösterilmez.</summary>
        public string Temp = "";
        public Color TempColor = Theme.Text;
        public string TempHint = "";
        float[] hist = new float[40];
        int histCount;

        public void SetTemp(string text, Color color, string hint)
        {
            if (text == Temp && color == TempColor && hint == TempHint) return;
            Temp = text; TempColor = color; TempHint = hint;
            Invalidate();
        }

        public void Set(float v, string l1, string l2)
        {
            Value = v; Line1 = l1; Line2 = l2;
            Array.Copy(hist, 1, hist, 0, hist.Length - 1);
            hist[hist.Length - 1] = Math.Max(0, v);
            if (histCount < hist.Length) histCount++;
            Invalidate();
        }

        protected override void PaintContent(Graphics g)
        {
            if (!string.IsNullOrEmpty(Temp))
            {
                var tf = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                var tsz = TextRenderer.MeasureText(g, Temp, Theme.H2, Size.Empty, tf);
                int tx0 = Width - Pad - tsz.Width;
                TextRenderer.DrawText(g, Temp, Theme.H2, new Point(tx0, Theme.S(15)), TempColor, tf);
                if (!string.IsNullOrEmpty(TempHint))
                {
                    var hsz = TextRenderer.MeasureText(g, TempHint, Theme.Small, Size.Empty, tf);
                    var tsz2 = TextRenderer.MeasureText(Title, Theme.H2);
                    int hx = tx0 - hsz.Width - Theme.S(6);
                    if (hx > Pad + tsz2.Width + Theme.S(6))
                        TextRenderer.DrawText(g, TempHint, Theme.Small, new Point(hx, Theme.S(19)), Theme.TextDim, tf);
                }
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int d = Theme.S(80);
            float pw = Theme.Sf(8);
            var ring = new RectangleF(Pad + pw / 2, Theme.S(52) + pw / 2, d - pw, d - pw);
            Color c = Gfx.Level(Value);
            using (var pen = new Pen(Theme.Track, pw)) { pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; g.DrawArc(pen, ring, 135, 270); }
            if (Value > 0.5f)
            {
                using (var pen = new Pen(c, pw))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    g.DrawArc(pen, ring, 135, 270f * Math.Min(Value, 100f) / 100f);
                }
            }
            g.SmoothingMode = SmoothingMode.None;
            string vt = Value < 0 ? "—" : ((int)Math.Round(Value)).ToString() + "%";
            TextRenderer.DrawText(g, vt, Theme.Big, new Rectangle(Pad, Theme.S(52), d, d), Theme.Text, Gfx.C);

            int tx = Pad + d + Theme.S(14);
            int tw = Width - tx - Pad;
            // Dar kartta yazı "…" ile kesilmesin: 1. satır sığmazsa küçük yazıyla, 2. satır gerekirse iki satıra kayar.
            var f1 = TextRenderer.MeasureText(Line1, Theme.BodyBold).Width <= tw ? Theme.BodyBold : Theme.Small;
            TextRenderer.DrawText(g, Line1, f1, new Rectangle(tx, Theme.S(54), tw, Theme.S(20)), Theme.Text, Gfx.L);
            var l2f = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis;
            int l2h = Math.Min(Theme.S(32), TextRenderer.MeasureText(Line2, Theme.Small, new Size(tw, 1000), l2f).Height);
            TextRenderer.DrawText(g, Line2, Theme.Small, new Rectangle(tx, Theme.S(75), tw, l2h), Theme.TextDim, l2f);

            int spTop = Theme.S(75) + Math.Max(Theme.S(18), l2h) + Theme.S(8);
            var sp = new Rectangle(tx, spTop, tw, Height - spTop - Theme.S(16));
            if (histCount > 1 && sp.Width > 10 && sp.Height > 6)
            {
                var pts = new List<PointF>();
                for (int i = hist.Length - histCount; i < hist.Length; i++)
                {
                    float x = sp.Left + sp.Width * i / (float)(hist.Length - 1);
                    float y = sp.Bottom - sp.Height * Math.Min(100, hist[i]) / 100f;
                    pts.Add(new PointF(x, y));
                }
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var area = new List<PointF>(pts);
                area.Add(new PointF(pts[pts.Count - 1].X, sp.Bottom));
                area.Add(new PointF(pts[0].X, sp.Bottom));
                using (var br = new SolidBrush(Color.FromArgb(35, c))) g.FillPolygon(br, area.ToArray());
                using (var pen = new Pen(c, Theme.Sf(1.5f))) g.DrawLines(pen, pts.ToArray());
                g.SmoothingMode = SmoothingMode.None;
            }
        }
    }

    /// <summary>Anahtar / değer satırları gösteren bilgi kartı.</summary>
    public class InfoCard : Card
    {
        public List<string[]> Rows = new List<string[]>();
        public string Empty = "Yükleniyor…";
        public float KeyRatio = 0.38f;

        public int RowH { get { return Theme.S(26); } }
        public int PreferredHeight { get { return HeaderHeight + Math.Max(1, Rows.Count) * RowH + Theme.S(12); } }

        public void Add(string k, string v) { Rows.Add(new[] { k, string.IsNullOrEmpty(v) ? "—" : v }); }

        protected override void PaintContent(Graphics g)
        {
            int y = HeaderHeight - Theme.S(4);
            int x = Pad, w = Width - Pad * 2, kw = (int)(w * KeyRatio);
            // Anahtar sütunu en uzun anahtara göre genişler (kartın %58'ine kadar) — "CPU sıcaklığı (ACPI, yakl…" gibi kesilmeler olmaz
            int need = 0;
            foreach (var row in Rows) need = Math.Max(need, TextRenderer.MeasureText(row[0], Theme.Body).Width + Theme.S(14));
            kw = Math.Max(kw, Math.Min(need, (int)(w * 0.58f)));
            if (Rows.Count == 0)
            {
                TextRenderer.DrawText(g, Empty, Theme.Body, new Rectangle(x, y, w, RowH), Theme.TextDim, Gfx.L);
                return;
            }
            using (var pen = new Pen(Theme.Line))
            {
                for (int i = 0; i < Rows.Count; i++)
                {
                    var row = Rows[i];
                    TextRenderer.DrawText(g, row[0], Theme.Body, new Rectangle(x, y, kw, RowH), Theme.TextDim, Gfx.L);
                    Color vc = Theme.Text;
                    if (row.Length > 2 && row[2] == "good") vc = Theme.Good;
                    else if (row.Length > 2 && row[2] == "warn") vc = Theme.Warn;
                    else if (row.Length > 2 && row[2] == "bad") vc = Theme.Bad;
                    TextRenderer.DrawText(g, row[1], Theme.Body, new Rectangle(x + kw, y, w - kw, RowH), vc, Gfx.L);
                    if (i < Rows.Count - 1) g.DrawLine(pen, x, y + RowH - 1, x + w, y + RowH - 1);
                    y += RowH;
                }
            }
        }
    }

    /// <summary>Etiket, değer ve yatay çubuktan oluşan liste (bölge pingleri, DNS testi, diskler).</summary>
    public class BarList : Control
    {
        public class Item
        {
            public string Label, Sub, Value;
            public float Fraction;
            public Color Color = Theme.Accent;
            public bool Highlight;
        }

        public List<Item> Items = new List<Item>();
        public int RowH { get { return Theme.S(40); } }
        public int PreferredHeight { get { return Math.Max(1, Items.Count) * RowH; } }

        public BarList()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            int y = 0;
            int vw = Theme.S(120);
            foreach (var it in Items)
            {
                Color lc = it.Highlight ? Theme.Good : Theme.Text;
                string lbl = it.Label + (it.Highlight ? "  ★" : "");
                TextRenderer.DrawText(g, lbl, it.Highlight ? Theme.BodyBold : Theme.Body, new Rectangle(0, y, Width - vw, Theme.S(22)), lc, Gfx.L);
                if (!string.IsNullOrEmpty(it.Sub))
                {
                    int lw = TextRenderer.MeasureText(lbl, it.Highlight ? Theme.BodyBold : Theme.Body).Width;
                    TextRenderer.DrawText(g, it.Sub, Theme.Small, new Rectangle(lw + Theme.S(4), y, Width - vw - lw, Theme.S(22)), Theme.TextFaint, Gfx.L);
                }
                TextRenderer.DrawText(g, it.Value, Theme.BodyBold, new Rectangle(Width - vw, y, vw, Theme.S(22)), it.Color, Gfx.R);
                var bar = new RectangleF(0, y + Theme.S(25), Width, Theme.S(6));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Gfx.FillRound(g, bar, bar.Height / 2, Theme.Track);
                if (it.Fraction > 0)
                    Gfx.FillRound(g, new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, bar.Width * Math.Min(1f, it.Fraction)), bar.Height), bar.Height / 2, it.Color);
                g.SmoothingMode = SmoothingMode.None;
                y += RowH;
            }
        }
    }

    /// <summary>Yan yana küçük istatistik kutucukları.</summary>
    public class StatStrip : Control
    {
        public string[] Labels = new string[0];
        public string[] Values = new string[0];
        public Color[] Colors = new Color[0];

        public StatStrip()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            int n = Labels.Length;
            if (n == 0) return;
            int gap = Theme.S(10);
            float w = (Width - gap * (n - 1)) / (float)n;
            for (int i = 0; i < n; i++)
            {
                var r = new RectangleF(i * (w + gap), 0, w, Height - 1);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Gfx.FillRound(g, r, Theme.Sf(8), Theme.Elevated);
                g.SmoothingMode = SmoothingMode.None;
                var ri = Rectangle.Round(r);
                TextRenderer.DrawText(g, Labels[i], Theme.Small, new Rectangle(ri.X, ri.Y + Theme.S(6), ri.Width, Theme.S(18)), Theme.TextDim, Gfx.C);
                Color c = i < Colors.Length && Colors[i] != Color.Empty ? Colors[i] : Theme.Text;
                string v = i < Values.Length ? Values[i] : "—";
                TextRenderer.DrawText(g, v, Theme.H2, new Rectangle(ri.X, ri.Y + Theme.S(24), ri.Width, ri.Height - Theme.S(28)), c, Gfx.C);
            }
        }
    }

    /// <summary>İşaret kutusu, başlık, açıklama ve sağda değer içeren satır.</summary>
    public class CheckRow : Control
    {
        public bool Checked;
        public string Desc = "";
        public string Value = "";
        public bool First;
        bool hover;
        public event EventHandler CheckedChanged;

        public CheckRow(string title, string desc, bool chk)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Text = title; Desc = desc; Checked = chk;
            Height = Theme.S(58);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e)
        {
            Checked = !Checked; Invalidate();
            if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            int pad = Theme.S(18);
            if (!First) using (var pen = new Pen(Theme.Line)) g.DrawLine(pen, pad, 0, Width - pad, 0);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int bs = Theme.S(20);
            var box = new RectangleF(pad, (Height - bs) / 2f, bs, bs);
            if (Checked) Gfx.FillRound(g, box, Theme.Sf(5), Theme.Accent);
            else { Gfx.FillRound(g, box, Theme.Sf(5), hover ? Theme.Hover : Theme.Elevated); Gfx.DrawRound(g, box, Theme.Sf(5), Theme.Border); }
            if (Checked)
            {
                using (var pen = new Pen(Theme.Bg, Theme.Sf(2.2f)))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    g.DrawLines(pen, new[] {
                        new PointF(box.X + bs * 0.25f, box.Y + bs * 0.52f),
                        new PointF(box.X + bs * 0.43f, box.Y + bs * 0.7f),
                        new PointF(box.X + bs * 0.76f, box.Y + bs * 0.32f) });
                }
            }
            g.SmoothingMode = SmoothingMode.None;
            int tx = pad + bs + Theme.S(14);
            int vw = string.IsNullOrEmpty(Value) ? 0 : Theme.S(110);
            TextRenderer.DrawText(g, Text, Theme.BodyBold, new Rectangle(tx, Theme.S(9), Width - tx - vw - pad, Theme.S(20)), Theme.Text, Gfx.L);
            TextRenderer.DrawText(g, Desc, Theme.Small, new Rectangle(tx, Theme.S(29), Width - tx - vw - pad, Theme.S(20)), Theme.TextDim, Gfx.L);
            TextRenderer.DrawText(g, Value, Theme.BodyBold, new Rectangle(Width - vw - pad, 0, vw, Height), Theme.Accent, Gfx.R);
        }
    }

    /// <summary>Basit, koyu temalı metin etiketi.</summary>
    public class TextBlock : Control
    {
        public Color Color = Theme.TextDim;
        public bool Wrap = true;

        public TextBlock(string text)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Text = text;
            Font = Theme.Body;
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        public int MeasureHeight(int width)
        {
            var sz = TextRenderer.MeasureText(Text, Font, new Size(width, 10000), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return sz.Height + Theme.S(2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            var fl = TextFormatFlags.NoPrefix | (Wrap ? TextFormatFlags.WordBreak : (TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter));
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Color, fl);
        }
    }

    /// <summary>
    /// Koyu temalı açılır liste. Windows'un yerleşik ComboBox'ı koyu renk ayarına uymaz (beyaz kutu); yüzeyi, oku ve açılan
    /// listeyi kendimiz çizeriz. Düzenlenebilir modda (yazı kutusu içerir) yalnızca çerçeve ve ok düğmesi çizilir.
    /// </summary>
    public class DarkComboBox : ComboBox
    {
        bool hover;

        public DarkComboBox()
        {
            DrawMode = DrawMode.OwnerDrawFixed;
            FlatStyle = FlatStyle.Flat;
            BackColor = Theme.Elevated;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            ItemHeight = Theme.S(24);
            IntegralHeight = false;
            MaxDropDownItems = 12;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnDropDownClosed(EventArgs e) { Invalidate(); base.OnDropDownClosed(e); }
        protected override void OnSelectedIndexChanged(EventArgs e) { Invalidate(); base.OnSelectedIndexChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool sel = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
            using (var b = new SolidBrush(sel ? Gfx.Mix(Theme.Accent, Theme.Elevated, 0.72f) : Theme.Elevated)) e.Graphics.FillRectangle(b, e.Bounds);
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font,
                new Rectangle(e.Bounds.X + Theme.S(8), e.Bounds.Y, e.Bounds.Width - Theme.S(10), e.Bounds.Height), sel ? Color.White : Theme.Text, Gfx.L);
        }

        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern int SetTextColor(IntPtr hdc, int color);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern int SetBkColor(IntPtr hdc, int color);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr CreateSolidBrush(int color);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        IntPtr editBrush = IntPtr.Zero;

        protected override void Dispose(bool disposing)
        {
            if (editBrush != IntPtr.Zero) { DeleteObject(editBrush); editBrush = IntPtr.Zero; }
            base.Dispose(disposing);
        }

        protected override void WndProc(ref Message m)
        {
            // Düzenlenebilir modda içteki yazı kutusu rengini WM_CTLCOLOREDIT ile sorar: koyu arka plan + açık yazı ver
            if (m.Msg == 0x0133 /* WM_CTLCOLOREDIT */ && m.WParam != IntPtr.Zero)
            {
                SetTextColor(m.WParam, ColorTranslator.ToWin32(Theme.Text));
                SetBkColor(m.WParam, ColorTranslator.ToWin32(Theme.Elevated));
                if (editBrush == IntPtr.Zero) editBrush = CreateSolidBrush(ColorTranslator.ToWin32(Theme.Elevated));
                m.Result = editBrush;
                return;
            }
            base.WndProc(ref m);
            if (!IsHandleCreated) return;
            if (m.Msg == 0x000F /* WM_PAINT */) { try { using (var g = Graphics.FromHwnd(Handle)) PaintFace(g); } catch { } }
            else if ((m.Msg == 0x0317 || m.Msg == 0x0318) && m.WParam != IntPtr.Zero) { try { using (var g = Graphics.FromHdc(m.WParam)) PaintFace(g); } catch { } }
        }

        void PaintFace(Graphics g)
        {
            {
                var parentBg = Parent != null ? Parent.BackColor : Theme.Card;
                int bw = Theme.S(28);
                var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color fill = !Enabled ? Gfx.Mix(Theme.Elevated, Theme.Card, 0.5f) : (hover || DroppedDown ? Theme.Hover : Theme.Elevated);
                Color border = Focused || DroppedDown ? Gfx.Mix(Theme.Accent, Theme.Border, 0.35f) : Theme.Border;
                if (DropDownStyle == ComboBoxStyle.DropDownList)
                {
                    using (var b = new SolidBrush(parentBg)) g.FillRectangle(b, ClientRectangle);
                    Gfx.FillRound(g, r, Theme.Sf(7), fill);
                    Gfx.DrawRound(g, r, Theme.Sf(7), border);
                    g.SmoothingMode = SmoothingMode.None;
                    string txt = SelectedIndex >= 0 ? GetItemText(SelectedItem) : Text;
                    TextRenderer.DrawText(g, txt, Font, new Rectangle(Theme.S(10), 0, Width - bw - Theme.S(12), Height), Enabled ? Theme.Text : Theme.TextFaint, Gfx.L);
                }
                else
                {
                    // Yazı kutusuna dokunmadan: dış çerçeve + sağdaki ok bölümü
                    using (var pen = new Pen(parentBg, Theme.Sf(2))) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                    using (var b = new SolidBrush(fill)) g.FillRectangle(b, Width - bw, 1, bw - 1, Height - 2);
                    Gfx.DrawRound(g, r, Theme.Sf(4), border);
                    g.SmoothingMode = SmoothingMode.None;
                }
                // ok (chevron)
                float cx = Width - bw / 2f, cy = Height / 2f, s = Theme.Sf(3.5f);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(Enabled ? Theme.TextDim : Theme.TextFaint, Theme.Sf(1.6f)))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, new[] { new PointF(cx - s, cy - s / 2), new PointF(cx, cy + s / 2), new PointF(cx + s, cy - s / 2) });
                }
            }
        }
    }

    /// <summary>
    /// Koyu temalı liste görünümü. Yerleşik ListView, satırların bittiği yerden aşağısında sütun ayırıcılarını açık renkle
    /// çizer; bu alan her boyamadan sonra arka plan rengiyle kapatılır.
    /// </summary>
    public class DarkListView : ListView
    {
        public DarkListView()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (!IsHandleCreated || View != View.Details) return;
            // WM_PAINT: ekrandaki pencere; WM_PRINT / WM_PRINTCLIENT: ekran görüntüsü / DrawToBitmap (verilen HDC'ye)
            if (m.Msg == 0x000F) { try { using (var g = Graphics.FromHwnd(Handle)) CoverEmpty(g); } catch { } }
            else if ((m.Msg == 0x0317 || m.Msg == 0x0318) && m.WParam != IntPtr.Zero) { try { using (var g = Graphics.FromHdc(m.WParam)) CoverEmpty(g); } catch { } }
        }

        void CoverEmpty(Graphics g)
        {
            int top;
            if (Items.Count > 0) top = GetItemRect(Items.Count - 1).Bottom;
            else top = Font.Height + Theme.S(10); // yalnızca başlık
            if (top >= ClientSize.Height) return;
            using (var b = new SolidBrush(BackColor))
                g.FillRectangle(b, 0, Math.Max(0, top), ClientSize.Width, ClientSize.Height - top);
        }
    }

    /// <summary>Kenar çubuğunda bölüm başlığı (İZLEME, OYUN, SİSTEM…).</summary>
    public class SidebarHeader : Control
    {
        public SidebarHeader(string text)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Text = text;
            Height = Theme.S(26);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            TextRenderer.DrawText(e.Graphics, Text, Theme.Tiny, new Rectangle(Theme.S(26), 0, Width - Theme.S(30), Height), Theme.TextFaint, Gfx.L | TextFormatFlags.Bottom);
        }
    }

    static class DarkInput
    {
        public static ComboBox Combo(bool editable)
        {
            var cb = new DarkComboBox();
            cb.DropDownStyle = editable ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList;
            return cb;
        }

        public static TextBox Log()
        {
            var tb = new TextBox();
            tb.Multiline = true;
            tb.ReadOnly = true;
            tb.ScrollBars = ScrollBars.Vertical;
            tb.BorderStyle = BorderStyle.None;
            tb.BackColor = Theme.Bg;
            tb.ForeColor = Theme.TextDim;
            tb.Font = Theme.Mono;
            tb.HandleCreated += (s, e) => Native.DarkScroll(tb);
            return tb;
        }
    }
}
