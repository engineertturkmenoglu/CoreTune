using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CoreTune
{
    public static class WidgetConfig
    {
        public static readonly string[][] AllItems = {
            new[] { "cpu", "CPU kullanımı" }, new[] { "gpu", "GPU kullanımı" }, new[] { "ram", "RAM kullanımı" },
            new[] { "cpu_temp", "CPU sıcaklığı" }, new[] { "gpu_temp", "GPU sıcaklığı" },
            new[] { "net_down", "İndirme hızı" }, new[] { "net_up", "Yükleme hızı" },
        };
        public static bool Enabled { get { return Settings.Bool("widget", false); } set { Settings.Set("widget", value); } }
        public static int Mode { get { return Settings.Int("widgetMode", 0); } set { Settings.Set("widgetMode", value); } } // 0 saat yanı, 1 görev çubuğu üstü
        public static int SizeIdx { get { return Settings.Int("widgetSize", 1); } set { Settings.Set("widgetSize", value); } }
        public static bool HideInFullscreen { get { return Settings.Bool("widgetHideFs", true); } set { Settings.Set("widgetHideFs", value); } }
        public static List<string> Items
        {
            get
            {
                var s = Settings.Get("widgetItems", "cpu,gpu,ram,cpu_temp").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                return AllItems.Select(a => a[0]).Where(k => s.Contains(k)).ToList();
            }
            set { Settings.Set("widgetItems", string.Join(",", value.ToArray())); }
        }
    }

    /// <summary>Görev çubuğu widget'ının çizimi (widget ve önizleme ortak kullanır).</summary>
    public static class WidgetRenderer
    {
        public static bool LightTaskbar()
        {
            object v = TweakEngine.Read(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme");
            return v is int && (int)v == 1;
        }

        static string Short(double bps)
        {
            if (bps >= 1e6) return (bps / 1e6).ToString(bps >= 1e7 ? "0" : "0.0") + "M";
            if (bps >= 1e3) return (bps / 1e3).ToString("0") + "K";
            return ((int)bps).ToString();
        }

        public static Bitmap Render(Snapshot s, int height, bool light)
        {
            s = s ?? new Snapshot();
            var cells = new List<string[]>(); // etiket, değer, renk kodu
            foreach (var k in WidgetConfig.Items)
            {
                switch (k)
                {
                    case "cpu": cells.Add(new[] { "CPU", s.CpuPct < 0 ? "—" : ((int)s.CpuPct) + "%", Lvl(s.CpuPct, 85) }); break;
                    case "gpu": cells.Add(new[] { "GPU", s.GpuPct < 0 ? "—" : ((int)s.GpuPct) + "%", Lvl(s.GpuPct, 95) }); break;
                    case "ram": cells.Add(new[] { "RAM", ((int)s.RamPct) + "%", Lvl(s.RamPct, 85) }); break;
                    case "cpu_temp": cells.Add(new[] { "CPU", s.CpuTemp > 0 ? (HwMonitor.CpuTempReal ? "" : "~") + (int)s.CpuTemp + "°" : "—", Lvl(s.CpuTemp, 85) }); break;
                    case "gpu_temp": cells.Add(new[] { "GPU", s.GpuTemp > 0 ? (int)s.GpuTemp + "°" : "—", Lvl(s.GpuTemp, 83) }); break;
                    case "net_down": cells.Add(new[] { "↓", Short(s.NetDown), "" }); break;
                    case "net_up": cells.Add(new[] { "↑", Short(s.NetUp), "" }); break;
                }
            }
            if (cells.Count == 0) cells.Add(new[] { "CoreTune", "", "" });
            float px = height * new[] { 0.24f, 0.28f, 0.33f }[Math.Max(0, Math.Min(2, WidgetConfig.SizeIdx))];
            bool twoRows = cells.Count > 1;
            int cols = twoRows ? (cells.Count + 1) / 2 : 1;
            var fam = new FontFamily("Segoe UI");
            var fmt = StringFormat.GenericTypographic;
            float lw, vw;
            using (var mb = new Bitmap(1, 1)) using (var g = Graphics.FromImage(mb))
            using (var fl = new Font(fam, px, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var fv = new Font(fam, px, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                lw = cells.Max(c => g.MeasureString(c[0], fl, 500, fmt).Width);
                vw = Math.Max(g.MeasureString("100%", fv, 500, fmt).Width, cells.Max(c => g.MeasureString(c[1], fv, 500, fmt).Width));
            }
            float colW = lw + px * 0.35f + vw, gap = px * 0.9f;
            int W = (int)Math.Ceiling(cols * colW + (cols - 1) * gap + px * 0.6f);
            var bmp = new Bitmap(Math.Max(10, W), height, PixelFormat.Format32bppPArgb);
            Color lab = light ? Color.FromArgb(90, 95, 105) : Color.FromArgb(185, 192, 205);
            Color val = light ? Color.FromArgb(20, 22, 26) : Color.White;
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float lineH = px * 1.25f;
                float top = twoRows ? (height - lineH * 2) / 2f : (height - lineH) / 2f;
                for (int i = 0; i < cells.Count; i++)
                {
                    int col = twoRows ? i / 2 : 0, row = twoRows ? i % 2 : 0;
                    float x = px * 0.3f + col * (colW + gap), y = top + row * lineH;
                    Color vc = val;
                    if (cells[i][2] == "warn") vc = Color.FromArgb(255, 190, 50);
                    else if (cells[i][2] == "bad") vc = Color.FromArgb(255, 85, 85);
                    Text(g, cells[i][0], fam, FontStyle.Regular, px, x, y, lab, light, fmt);
                    Text(g, cells[i][1], fam, FontStyle.Bold, px, x + lw + px * 0.35f, y, vc, light, fmt);
                }
            }
            return bmp;
        }

        static string Lvl(float v, float bad) { return v < 0 ? "" : v >= bad ? "bad" : v >= bad - 12 ? "warn" : ""; }

        static void Text(Graphics g, string t, FontFamily fam, FontStyle st, float px, float x, float y, Color c, bool light, StringFormat fmt)
        {
            using (var path = new GraphicsPath())
            {
                path.AddString(t, fam, (int)st, px, new PointF(x, y), fmt);
                if (!light) using (var pen = new Pen(Color.FromArgb(110, 0, 0, 0), Math.Max(1.5f, px * 0.13f)) { LineJoin = LineJoin.Round }) g.DrawPath(pen, path);
                using (var b = new SolidBrush(c)) g.FillPath(b, path);
            }
        }
    }

    /// <summary>
    /// Görev çubuğunda saatin solunda (veya sağ alt köşede) duran, her zaman üstte, tıklamaları geçiren mini izleyici.
    /// Tam ekran oyun / video sırasında otomatik gizlenir.
    /// </summary>
    public class TaskbarWidget : Form
    {
        static TaskbarWidget instance;
        readonly Timer timer;
        int tick;

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct SZ { public int W, H; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
        [DllImport("user32.dll")] static extern IntPtr FindWindow(string c, string n);
        [DllImport("user32.dll")] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string n);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref PT pos, ref SZ size, IntPtr src, ref PT srcPos, int key, ref BLEND blend, int flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);

        /// <summary>Ayarlara göre widget'ı gösterir / gizler.</summary>
        public static void Apply()
        {
            if (WidgetConfig.Enabled)
            {
                if (instance == null || instance.IsDisposed) instance = new TaskbarWidget();
                if (!instance.Visible) instance.Show();
                instance.Redraw();
            }
            else if (instance != null && !instance.IsDisposed) instance.Hide();
        }

        TaskbarWidget()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            timer = new Timer { Interval = 500 };
            timer.Tick += (s, e) => { tick++; Redraw(); };
            VisibleChanged += (s, e) => { if (Visible) timer.Start(); else timer.Stop(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8000000 | 0x8;
                return cp;
            }
        }

        static bool FullscreenForeground()
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            var sb = new System.Text.StringBuilder(64);
            GetClassName(fg, sb, 64);
            string c = sb.ToString();
            if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd") return false;
            RECT r;
            if (!GetWindowRect(fg, out r)) return false;
            var sc = Screen.FromHandle(fg).Bounds;
            return r.L <= sc.Left && r.T <= sc.Top && r.R >= sc.Right && r.B >= sc.Bottom;
        }

        void Redraw()
        {
            if (!IsHandleCreated) return;
            if (WidgetConfig.HideInFullscreen && FullscreenForeground())
            {
                // Görünmez yap ama zamanlayıcı çalışmaya devam etsin
                using (var empty = new Bitmap(1, 1, PixelFormat.Format32bppPArgb)) Apply(empty, -10, -10);
                return;
            }
            IntPtr tray = FindWindow("Shell_TrayWnd", null);
            RECT tb;
            int x, y, h;
            bool light = WidgetRenderer.LightTaskbar();
            var sc = Screen.PrimaryScreen.Bounds;
            bool bottomBar = tray != IntPtr.Zero && GetWindowRect(tray, out tb) && tb.T > sc.Top + 10 && (tb.R - tb.L) > (tb.B - tb.T);
            if (WidgetConfig.Mode == 0 && bottomBar)
            {
                GetWindowRect(tray, out tb);
                h = tb.B - tb.T;
                RECT nr;
                IntPtr notify = FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
                int right = notify != IntPtr.Zero && GetWindowRect(notify, out nr) && nr.L > tb.L ? nr.L : tb.R - Theme.S(220);
                using (var bmp = WidgetRenderer.Render(HwMonitor.Latest, h, light))
                {
                    x = right - bmp.Width - Theme.S(4);
                    y = tb.T;
                    Apply(bmp, x, y);
                }
            }
            else
            {
                var wa = Screen.PrimaryScreen.WorkingArea;
                h = Theme.S(44);
                using (var bmp = WidgetRenderer.Render(HwMonitor.Latest, h, false))
                using (var bg = new Bitmap(bmp.Width + Theme.S(12), h, PixelFormat.Format32bppPArgb))
                {
                    using (var g = Graphics.FromImage(bg))
                    {
                        g.Clear(Color.Transparent);
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        using (var path = Gfx.Round(new RectangleF(0, 0, bg.Width - 1, bg.Height - 1), Theme.Sf(8)))
                        using (var br = new SolidBrush(Color.FromArgb(200, 16, 18, 24))) g.FillPath(br, path);
                        g.DrawImageUnscaled(bmp, Theme.S(6), 0);
                    }
                    Apply(bg, wa.Right - bg.Width - Theme.S(8), wa.Bottom - bg.Height - Theme.S(8));
                }
            }
            if (tick % 2 == 0) SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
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
                var blend = new BLEND { Op = 0, Flags = 0, Alpha = 255, Format = 1 };
                UpdateLayeredWindow(Handle, screen, ref pos, ref size, mem, ref src, 0, ref blend, 2);
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, screen);
                if (hbmp != IntPtr.Zero) { SelectObject(mem, old); DeleteObject(hbmp); }
                DeleteDC(mem);
            }
        }
    }

    /// <summary>Sıcaklık uyarıları: eşik 10 sn boyunca aşılırsa bildirim (5 dk'da bir en fazla).</summary>
    public static class Alerts
    {
        public static bool Enabled { get { return Settings.Bool("alerts", true); } set { Settings.Set("alerts", value); } }
        public static int CpuLimit { get { return Settings.Int("alertCpu", 90); } set { Settings.Set("alertCpu", value); } }
        public static int GpuLimit { get { return Settings.Int("alertGpu", 85); } set { Settings.Set("alertGpu", value); } }
        static DateTime cpuSince = DateTime.MaxValue, gpuSince = DateTime.MaxValue, cpuLast = DateTime.MinValue, gpuLast = DateTime.MinValue;

        public static void Check(Snapshot s, Action<string, string> notify)
        {
            if (!Enabled || s == null) return;
            var now = DateTime.Now;
            if (s.CpuTemp >= CpuLimit) { if (cpuSince == DateTime.MaxValue) cpuSince = now; } else cpuSince = DateTime.MaxValue;
            if (s.GpuTemp >= GpuLimit) { if (gpuSince == DateTime.MaxValue) gpuSince = now; } else gpuSince = DateTime.MaxValue;
            if (cpuSince != DateTime.MaxValue && (now - cpuSince).TotalSeconds >= 10 && (now - cpuLast).TotalMinutes >= 5)
            {
                cpuLast = now;
                notify("⚠ CPU sıcaklığı yüksek: " + (int)s.CpuTemp + " °C", "Eşik " + CpuLimit + " °C. Kasa hava akışını, soğutucuyu ve termal macunu kontrol edin." + (HwMonitor.CpuTempReal ? "" : " (yaklaşık değer)"));
            }
            if (gpuSince != DateTime.MaxValue && (now - gpuSince).TotalSeconds >= 10 && (now - gpuLast).TotalMinutes >= 5)
            {
                gpuLast = now;
                notify("⚠ GPU sıcaklığı yüksek: " + (int)s.GpuTemp + " °C", "Eşik " + GpuLimit + " °C. Fan eğrisini ve kasa hava akışını kontrol edin.");
            }
        }
    }
}
