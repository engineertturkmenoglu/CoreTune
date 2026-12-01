using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CoreTune
{
    /// <summary>Ekran göstergesi (OSD) ayarları.</summary>
    public static class OsdConfig
    {
        public static readonly string[][] AllItems = {
            new[] { "fps", "FPS", "Kare hızı" },
            new[] { "frametime", "FPS", "Kare süresi (ms)" },
            new[] { "low1", "FPS", "%1 low" },
            new[] { "avg", "FPS", "Ortalama FPS" },
            new[] { "min", "FPS", "Min FPS" },
            new[] { "gpu_usage", "GPU", "GPU kullanımı" },
            new[] { "gpu_temp", "GPU", "GPU sıcaklığı" },
            new[] { "gpu_clock", "GPU", "GPU frekansı" },
            new[] { "gpu_power", "GPU", "GPU güç tüketimi" },
            new[] { "vram", "GPU", "VRAM kullanımı" },
            new[] { "cpu_usage", "CPU", "CPU kullanımı" },
            new[] { "cpu_temp", "CPU", "CPU sıcaklığı" },
            new[] { "cpu_clock", "CPU", "CPU frekansı" },
            new[] { "cpu_power", "CPU", "CPU güç tüketimi" },
            new[] { "ram_pct", "RAM", "RAM kullanım oranı" },
            new[] { "ram_used", "RAM", "Kullanılan RAM" },
            new[] { "time", "SAAT", "Saat" },
        };
        const string DefaultItems = "fps,frametime,low1,avg,min,gpu_usage,gpu_temp,gpu_clock,vram,cpu_usage,cpu_temp,cpu_clock,ram_pct,ram_used";

        public static HashSet<string> Items
        {
            get
            {
                var set = new HashSet<string>(Settings.Get("osdItems", DefaultItems).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
                // Sürüm 1.3: yeni eklenen ortalama / min FPS'i mevcut kullanıcılarda da aç
                if (Settings.Int("osdItemsVer", 1) < 2)
                {
                    set.Add("avg"); set.Add("min");
                    Settings.Set("osdItems", string.Join(",", set.ToArray()));
                    Settings.Set("osdItemsVer", 2);
                }
                return set;
            }
            set { Settings.Set("osdItems", string.Join(",", value.ToArray())); }
        }
        public static int Corner { get { return Settings.Int("overlayCorner", 0); } set { Settings.Set("overlayCorner", value); } }
        public static int SizeIdx { get { return Settings.Int("osdSize", 1); } set { Settings.Set("osdSize", value); } }
        public static int Style { get { return Settings.Int("osdStyle", 0); } set { Settings.Set("osdStyle", value); } }   // 0 saydam, 1 panel
        public static int LabelColor { get { return Settings.Int("osdLabel", 0); } set { Settings.Set("osdLabel", value); } }
        public static bool Colorize { get { return Settings.Bool("osdColorize", true); } set { Settings.Set("osdColorize", value); } }
        public static Keys HotKey { get { return (Keys)Settings.Int("osdKey", (int)Keys.F); } set { Settings.Set("osdKey", (int)value); } }
        public static int HotMods { get { return Settings.Int("osdMods", 2 | 4); } set { Settings.Set("osdMods", value); } } // MOD_ALT=1 CTRL=2 SHIFT=4

        public static string HotkeyText(Keys k, int mods)
        {
            var parts = new List<string>();
            if ((mods & 2) != 0) parts.Add("Ctrl");
            if ((mods & 4) != 0) parts.Add("Shift");
            if ((mods & 1) != 0) parts.Add("Alt");
            string ks = k.ToString();
            if (k >= Keys.D0 && k <= Keys.D9) ks = ks.Substring(1);
            else if (k >= Keys.NumPad0 && k <= Keys.NumPad9) ks = "Num " + ks.Substring(6);
            else if (k == Keys.Oemtilde) ks = "\"";
            parts.Add(ks);
            return string.Join(" + ", parts.ToArray());
        }

        public static Color LabelRgb
        {
            get
            {
                switch (LabelColor)
                {
                    case 1: return Color.FromArgb(0, 210, 255);
                    case 2: return Color.FromArgb(240, 240, 240);
                    case 3: return Color.FromArgb(120, 230, 90);
                    default: return Color.FromArgb(255, 150, 40); // Afterburner turuncusu
                }
            }
        }
    }

    /// <summary>OSD verisi: gösterge ve önizleme aynı çizimi kullanır.</summary>
    public class OsdData
    {
        public Snapshot Hw;
        public FpsStats Fps;
        public bool Sample; // önizleme için örnek değerler

        public static OsdData SampleData()
        {
            var s = new Snapshot { CpuPct = 23, CpuTemp = 58, CpuMhz = 5050, RamPct = 47, RamUsed = 8053063680UL, RamTotal = 17179869184UL, GpuPct = 97, GpuTemp = 64, GpuMhz = 2715, GpuPower = 214, VramUsed = 7759462400 };
            return new OsdData { Hw = s, Fps = new FpsStats { Valid = true, Fps = 164, FrameMs = 6.1, Low1 = 121, Name = "game" }, Sample = true };
        }
    }

    public static class OsdRenderer
    {
        class Seg { public string Text; public Color Color; public bool Unit; }

        static float FontPx { get { return new[] { 13f, 16f, 20f, 25f }[Math.Max(0, Math.Min(3, OsdConfig.SizeIdx))] * Theme.Scale; } }

        static Color Temp(float t) { if (!OsdConfig.Colorize || t <= 0) return Color.White; return t < 70 ? Color.FromArgb(120, 230, 120) : t < 85 ? Color.FromArgb(255, 200, 60) : Color.FromArgb(255, 80, 80); }
        static Color Load(float p) { if (!OsdConfig.Colorize || p < 0) return Color.White; return p < 85 ? Color.White : Color.FromArgb(255, 200, 60); }
        static Color FpsC(double f) { if (!OsdConfig.Colorize) return Color.White; return f >= 100 ? Color.FromArgb(120, 230, 120) : f >= 50 ? Color.FromArgb(255, 200, 60) : Color.FromArgb(255, 80, 80); }

        static void V(List<Seg> l, string v, string unit, Color c)
        {
            l.Add(new Seg { Text = v, Color = c });
            if (!string.IsNullOrEmpty(unit)) l.Add(new Seg { Text = unit, Color = Color.FromArgb(200, 200, 205), Unit = true });
        }

        static List<KeyValuePair<string, List<Seg>>> Lines(OsdData d)
        {
            var it = OsdConfig.Items;
            var s = d.Hw ?? new Snapshot();
            var f = d.Fps ?? new FpsStats();
            var lines = new List<KeyValuePair<string, List<Seg>>>();
            if (Benchmark.Running && !d.Sample)
                lines.Add(new KeyValuePair<string, List<Seg>>("REC", new List<Seg> {
                    new Seg { Text = ((int)Benchmark.Elapsed) + "/" + ((int)Benchmark.Duration), Color = Color.FromArgb(255, 80, 80) },
                    new Seg { Text = "sn", Color = Color.FromArgb(200, 200, 205), Unit = true } }));
            bool fl = f.Valid && f.Fps > 0;
            var L = new List<Seg>();
            if (it.Contains("fps")) V(L, fl ? f.Fps.ToString("0") : "—", "FPS", fl ? FpsC(f.Fps) : Color.White);
            if (it.Contains("frametime")) V(L, fl ? f.FrameMs.ToString("0.0") : "—", "ms", Color.White);
            if (it.Contains("low1")) V(L, fl ? f.Low1.ToString("0") : "—", "%1 low", fl ? FpsC(f.Low1) : Color.White);
            if (L.Count > 0) lines.Add(new KeyValuePair<string, List<Seg>>("FPS", L));

            L = new List<Seg>();
            double avg = d.Sample ? 158 : FpsSession.Avg, mn = d.Sample ? 112 : FpsSession.Min;
            if (it.Contains("avg")) V(L, avg > 0 ? avg.ToString("0") : "—", "ort", avg > 0 ? FpsC(avg) : Color.White);
            if (it.Contains("min")) V(L, mn > 0 ? mn.ToString("0") : "—", "min", mn > 0 ? FpsC(mn) : Color.White);
            if (L.Count > 0) lines.Add(new KeyValuePair<string, List<Seg>>("ORT", L));

            L = new List<Seg>();
            if (it.Contains("gpu_usage")) V(L, s.GpuPct < 0 ? "—" : ((int)s.GpuPct).ToString(), "%", Load(s.GpuPct));
            if (it.Contains("gpu_temp")) V(L, s.GpuTemp > 0 ? ((int)s.GpuTemp).ToString() : "—", "°C", Temp(s.GpuTemp));
            if (it.Contains("gpu_clock")) V(L, s.GpuMhz > 0 ? ((int)s.GpuMhz).ToString() : "—", "MHz", Color.White);
            if (it.Contains("gpu_power")) V(L, s.GpuPower > 0 ? s.GpuPower.ToString("0") : "—", "W", Color.White);
            if (it.Contains("vram")) V(L, s.VramUsed >= 0 ? (s.VramUsed / 1048576.0).ToString("0") : "—", "MB", Color.White);
            if (L.Count > 0) lines.Add(new KeyValuePair<string, List<Seg>>("GPU", L));

            L = new List<Seg>();
            if (it.Contains("cpu_usage")) V(L, s.CpuPct < 0 ? "—" : ((int)s.CpuPct).ToString(), "%", Load(s.CpuPct));
            // ACPI kaynaklı değer yaklaşıktır: "~" ile işaretle (LibreHardwareMonitor varsa gerçek değer, işaretsiz)
            bool approx = !d.Sample && !HwMonitor.CpuTempReal;
            if (it.Contains("cpu_temp")) V(L, s.CpuTemp > 0 ? (approx ? "~" : "") + ((int)s.CpuTemp) : "—", "°C", Temp(s.CpuTemp));
            if (it.Contains("cpu_clock")) V(L, s.CpuMhz > 0 ? ((int)s.CpuMhz).ToString() : "—", "MHz", Color.White);
            if (it.Contains("cpu_power")) V(L, s.CpuPower > 0 ? s.CpuPower.ToString("0") : (d.Sample ? "65" : "—"), "W", Color.White);
            if (L.Count > 0) lines.Add(new KeyValuePair<string, List<Seg>>("CPU", L));

            L = new List<Seg>();
            if (it.Contains("ram_pct")) V(L, ((int)s.RamPct).ToString(), "%", Load(s.RamPct));
            if (it.Contains("ram_used")) V(L, (s.RamUsed / 1048576.0).ToString("0"), "MB", Color.White);
            if (L.Count > 0) lines.Add(new KeyValuePair<string, List<Seg>>("RAM", L));

            if (it.Contains("time"))
                lines.Add(new KeyValuePair<string, List<Seg>>("SAAT", new List<Seg> { new Seg { Text = DateTime.Now.ToString("HH:mm:ss"), Color = Color.White } }));
            return lines;
        }

        /// <summary>Göstergeyi saydam (ARGB) bir bitmap'e çizer.</summary>
        public static Bitmap Render(OsdData d)
        {
            var lines = Lines(d);
            float px = FontPx, upx = px * 0.62f;
            var fam = new FontFamily("Segoe UI");
            var fmt = StringFormat.GenericTypographic;
            float gap = px * 0.45f, pad = OsdConfig.Style == 1 ? px * 0.55f : px * 0.25f, lineH = px * 1.32f;
            float labelW = 0;
            float[] widths = new float[lines.Count];
            using (var mb = new Bitmap(1, 1))
            using (var mg = Graphics.FromImage(mb))
            using (var fb = new Font(fam, px, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var fv = new Font(fam, px, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var fu = new Font(fam, upx, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                for (int i = 0; i < lines.Count; i++)
                {
                    labelW = Math.Max(labelW, mg.MeasureString(lines[i].Key, fb, 1000, fmt).Width);
                    float w = 0;
                    foreach (var sg in lines[i].Value)
                        w += mg.MeasureString(sg.Text, sg.Unit ? fu : fv, 1000, fmt).Width + (sg.Unit ? gap * 1.6f : gap * 0.35f);
                    widths[i] = w;
                }
            }
            float lw = labelW + gap * 1.8f;
            int W = (int)Math.Ceiling(pad * 2 + lw + (widths.Length == 0 ? 50 : widths.Max())) + 4;
            int H = (int)Math.Ceiling(pad * 2 + Math.Max(1, lines.Count) * lineH) + 2;
            var bmp = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                if (OsdConfig.Style == 1)
                    using (var path = Gfx.Round(new RectangleF(0, 0, W - 1, H - 1), px * 0.5f))
                    using (var br = new SolidBrush(Color.FromArgb(165, 8, 10, 14)))
                        g.FillPath(br, path);
                float stroke = Math.Max(2f, px * 0.17f);
                using (var outline = new Pen(Color.FromArgb(OsdConfig.Style == 1 ? 120 : 230, 0, 0, 0), stroke) { LineJoin = LineJoin.Round })
                {
                    for (int i = 0; i < lines.Count; i++)
                    {
                        float y = pad + i * lineH;
                        float x = pad;
                        Draw(g, lines[i].Key, fam, px, x, y, OsdConfig.LabelRgb, outline, fmt);
                        x += lw;
                        foreach (var sg in lines[i].Value)
                        {
                            float size = sg.Unit ? upx : px;
                            float yy = sg.Unit ? y + (px - upx) * 0.78f : y;
                            Draw(g, sg.Text, fam, size, x, yy, sg.Color, outline, fmt);
                            using (var f = new Font(fam, size, FontStyle.Bold, GraphicsUnit.Pixel))
                                x += g.MeasureString(sg.Text, f, 1000, fmt).Width + (sg.Unit ? gap * 1.6f : gap * 0.35f);
                        }
                    }
                }
            }
            return bmp;
        }

        static void Draw(Graphics g, string text, FontFamily fam, float px, float x, float y, Color c, Pen outline, StringFormat fmt)
        {
            using (var path = new GraphicsPath())
            {
                path.AddString(text, fam, (int)FontStyle.Bold, px, new PointF(x, y), fmt);
                g.DrawPath(outline, path);
                using (var b = new SolidBrush(c)) g.FillPath(b, path);
            }
        }
    }

    /// <summary>
    /// Oyunun üzerinde duran, tıklamaları geçiren, piksel bazında saydam ekran göstergesi (MSI Afterburner / RTSS tarzı).
    /// Kenarlıksız pencere ve pencereli tam ekran modlarında görünür.
    /// </summary>
    public class Overlay : Form
    {
        static Overlay instance;
        readonly Timer timer;
        int tick;

        [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct SZ { public int W, H; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref PT pos, ref SZ size, IntPtr src, ref PT srcPos, int key, ref BLEND blend, int flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

        public static bool IsShown { get { return instance != null && !instance.IsDisposed && instance.Visible; } }
        public static event Action VisibilityChanged;

        public static void Toggle() { if (IsShown) HideOverlay(); else ShowOverlay(); }

        public static void ShowOverlay()
        {
            if (!FpsTracker.Start()) MainForm.Status("FPS ölçümü başlatılamadı: " + FpsTracker.Error);
            if (instance == null || instance.IsDisposed) instance = new Overlay();
            FpsSession.Reset(); // ortalama / min her açılışta sıfırdan
            instance.Show();
            instance.Redraw();
            MainForm.Status("Ekran göstergesi açık (" + OsdConfig.HotkeyText(OsdConfig.HotKey, OsdConfig.HotMods) + " ile kapatın).");
            var h = VisibilityChanged; if (h != null) h();
        }

        public static void HideOverlay()
        {
            if (instance != null && !instance.IsDisposed && instance.Visible)
            {
                instance.Hide();
                var h = VisibilityChanged; if (h != null) h();
            }
        }

        public static void RefreshNow() { if (IsShown) instance.Redraw(); }

        Overlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            timer = new Timer { Interval = 500 };
            timer.Tick += (s, e) => Redraw();
            VisibleChanged += (s, e) => { if (Visible) timer.Start(); else timer.Stop(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8000000 | 0x8; // LAYERED | TRANSPARENT | TOOLWINDOW | NOACTIVATE | TOPMOST
                return cp;
            }
        }

        void Redraw()
        {
            if (!IsHandleCreated) return;
            int pid = FpsTracker.PickTarget(GameWatcher.Active != null ? GameWatcher.ActivePid : 0);
            var fs = FpsTracker.Stats(pid);
            FpsSession.Update(pid, fs.Valid ? fs.Fps : 0);
            var data = new OsdData { Hw = HwMonitor.Latest, Fps = fs };
            using (var bmp = OsdRenderer.Render(data))
            {
                // Oyun hangi monitördeyse gösterge oraya: ön plandaki pencerenin ekranı
                var fg = GetForegroundWindow();
                var sc = (fg != IntPtr.Zero ? Screen.FromHandle(fg) : Screen.PrimaryScreen).Bounds;
                int m = Theme.S(8), c = OsdConfig.Corner;
                int x = (c == 1 || c == 3) ? sc.Right - bmp.Width - m : sc.Left + m;
                int y = c >= 2 ? sc.Bottom - bmp.Height - m : sc.Top + m;
                Apply(bmp, x, y);
            }
            if (++tick % 4 == 0) SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        }

        void Apply(Bitmap bmp, int x, int y)
        {
            IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), hbmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hbmp = bmp.GetHbitmap(Color.FromArgb(0));
                old = SelectObject(mem, hbmp);
                var size = new SZ { W = bmp.Width, H = bmp.Height };
                var pos = new PT { X = x, Y = y };
                var src = new PT();
                var blend = new BLEND { Op = 0, Flags = 0, Alpha = 255, Format = 1 }; // AC_SRC_OVER, AC_SRC_ALPHA
                UpdateLayeredWindow(Handle, screen, ref pos, ref size, mem, ref src, 0, ref blend, 2); // ULW_ALPHA
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, screen);
                if (hbmp != IntPtr.Zero) { SelectObject(mem, old); DeleteObject(hbmp); }
                DeleteDC(mem);
            }
        }
    }
}
