using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows.Forms;

namespace CoreTune
{
    static class Theme
    {
        public static float Scale = 1f;

        public static readonly Color Bg = Color.FromArgb(12, 14, 20);
        public static readonly Color Sidebar = Color.FromArgb(17, 20, 28);
        public static readonly Color Card = Color.FromArgb(22, 26, 36);
        public static readonly Color Elevated = Color.FromArgb(32, 37, 50);
        public static readonly Color Hover = Color.FromArgb(40, 46, 62);
        public static readonly Color Border = Color.FromArgb(36, 42, 56);
        public static readonly Color Line = Color.FromArgb(32, 37, 50);
        public static readonly Color Track = Color.FromArgb(40, 46, 62);
        public static readonly Color Text = Color.FromArgb(232, 236, 244);
        public static readonly Color TextDim = Color.FromArgb(138, 148, 168);
        public static readonly Color TextFaint = Color.FromArgb(92, 102, 122);
        public static readonly Color Accent = Color.FromArgb(0, 198, 255);
        public static readonly Color Accent2 = Color.FromArgb(142, 92, 255);
        public static readonly Color Good = Color.FromArgb(56, 218, 138);
        public static readonly Color Warn = Color.FromArgb(255, 178, 56);
        public static readonly Color Bad = Color.FromArgb(255, 84, 102);

        public static Font Title, H2, Body, BodyBold, Small, Tiny, Big, Mono, IconFont, IconSmall, Logo;

        public static void Init()
        {
            try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) Scale = g.DpiX / 96f; }
            catch { Scale = 1f; }
            Title = new Font("Segoe UI Semibold", 17f);
            H2 = new Font("Segoe UI Semibold", 11f);
            Body = new Font("Segoe UI", 9.5f);
            BodyBold = new Font("Segoe UI Semibold", 9.5f);
            Small = new Font("Segoe UI", 8.5f);
            Tiny = new Font("Segoe UI Semibold", 7f);
            Big = new Font("Segoe UI Semibold", 15f);
            Mono = new Font("Consolas", 9f);
            Logo = new Font("Segoe UI Black", 15f);
            string fam = IconFamily();
            IconFont = new Font(fam, 13f);
            IconSmall = new Font(fam, 10f);
        }

        static string IconFamily()
        {
            using (var fc = new InstalledFontCollection())
            {
                foreach (var f in fc.Families) if (f.Name == "Segoe Fluent Icons") return f.Name;
            }
            return "Segoe MDL2 Assets";
        }

        public static int S(int px) { return (int)Math.Round(px * Scale); }
        public static float Sf(float px) { return px * Scale; }
    }

    static class Gfx
    {
        public const TextFormatFlags L = TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
        public const TextFormatFlags R = L | TextFormatFlags.Right;
        public const TextFormatFlags C = TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine;

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = rad * 2;
            if (d > r.Height) d = r.Height;
            if (d > r.Width) d = r.Width;
            if (d < 1) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, RectangleF r, float rad, Color c)
        {
            using (var p = Round(r, rad)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }

        public static void DrawRound(Graphics g, RectangleF r, float rad, Color c)
        {
            using (var p = Round(r, rad)) using (var pen = new Pen(c)) g.DrawPath(pen, p);
        }

        public static Color Mix(Color a, Color b, float t)
        {
            if (t < 0) t = 0; if (t > 1) t = 1;
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        public static Color Level(float pct)
        {
            if (pct < 0) return Theme.TextFaint;
            if (pct < 60) return Theme.Accent;
            if (pct < 85) return Theme.Warn;
            return Theme.Bad;
        }

        public static Color PingColor(double ms)
        {
            if (ms < 0) return Theme.Bad;
            if (ms < 45) return Theme.Good;
            if (ms < 90) return Theme.Warn;
            return Theme.Bad;
        }

        public static string Size(double bytes)
        {
            string[] u = { "B", "KB", "MB", "GB", "TB" };
            int i = 0;
            while (bytes >= 1024 && i < u.Length - 1) { bytes /= 1024; i++; }
            string f = i == 0 ? "0" : (bytes >= 100 ? "0" : "0.0");
            return bytes.ToString(f) + " " + u[i];
        }

        public static string Speed(double bps) { return Size(bps < 0 ? 0 : bps) + "/s"; }

        /// <summary>"12,7 / 31,6 GB" — iki boyut aynı birimdeyse birim bir kez yazılır (dar kartlarda kısa ve kesilmez).</summary>
        public static string SizePair(double used, double total)
        {
            string a = Size(used), b = Size(total);
            int ia = a.LastIndexOf(' '), ib = b.LastIndexOf(' ');
            if (ia > 0 && ib > 0 && a.Substring(ia) == b.Substring(ib)) return a.Substring(0, ia) + " / " + b;
            return a + " / " + b;
        }

        public static void Text(Graphics g, string s, Font f, Color c, Rectangle r, TextFormatFlags fl)
        {
            TextRenderer.DrawText(g, s ?? "", f, r, c, fl | TextFormatFlags.NoPrefix);
        }

        public static void Pill(Graphics g, string text, Color c, int x, int y)
        {
            var sz = TextRenderer.MeasureText(text, Theme.Tiny);
            var r = new Rectangle(x, y, sz.Width + Theme.S(4), Theme.S(18));
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            FillRound(g, r, Theme.Sf(9), Color.FromArgb(40, c));
            g.SmoothingMode = old;
            TextRenderer.DrawText(g, text, Theme.Tiny, r, c, C);
        }

        public static int PillWidth(string text)
        {
            return TextRenderer.MeasureText(text, Theme.Tiny).Width + Theme.S(4);
        }
    }

    static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public class MEMORYSTATUSEX
        {
            public uint dwLength = 64;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX m);

        [DllImport("kernel32.dll")]
        public static extern ulong GetTickCount64();

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr h, string app, string idList);

        [StructLayout(LayoutKind.Sequential)]
        public struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHQueryRecycleBin(string root, ref SHQUERYRBINFO info);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHEmptyRecycleBin(IntPtr h, string root, uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SystemParametersInfo(uint action, uint param, int[] pv, uint winIni);

        public static void DarkTitle(IntPtr h, Color caption)
        {
            try
            {
                int v = 1;
                if (DwmSetWindowAttribute(h, 20, ref v, 4) != 0) DwmSetWindowAttribute(h, 19, ref v, 4);
                int c = caption.R | (caption.G << 8) | (caption.B << 16);
                DwmSetWindowAttribute(h, 35, ref c, 4);
            }
            catch { }
        }

        public static void DarkScroll(Control c)
        {
            try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { }
        }

        public static bool IsAdmin()
        {
            try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
            catch { return false; }
        }

        public static long RecycleBinSize()
        {
            var info = new SHQUERYRBINFO();
            info.cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO));
            if (SHQueryRecycleBin(null, ref info) == 0) return info.i64Size;
            return 0;
        }

        public static void EmptyRecycleBin()
        {
            SHEmptyRecycleBin(IntPtr.Zero, null, 0x7);
        }

        public static void SetMouse(int speed, int t1, int t2)
        {
            // SPI_SETMOUSE = 0x0004, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE = 3
            try { SystemParametersInfo(0x0004, 0, new int[] { t1, t2, speed }, 3); } catch { }
        }

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        static extern bool SpiInts(uint action, uint param, [In, Out] uint[] data, uint winIni);

        /// <summary>
        /// Yapışkan / Filtre / İki Durumlu Tuşlar ayarlarını kayıt defterindeki Flags değerlerinden okuyup oturuma
        /// hemen uygular (yeniden oturum açmadan). Yalnızca dwFlags alanı değişir; süreler korunur.
        /// </summary>
        public static void ApplyAccessibilityFlags()
        {
            // (GET, SET, yapı boyutu: uint sayısı, kayıt yolu)
            var items = new[] {
                new object[] { 0x003Au, 0x003Bu, 2, @"Control Panel\Accessibility\StickyKeys" },        // STICKYKEYS
                new object[] { 0x0032u, 0x0033u, 6, @"Control Panel\Accessibility\Keyboard Response" }, // FILTERKEYS
                new object[] { 0x0034u, 0x0035u, 2, @"Control Panel\Accessibility\ToggleKeys" },        // TOGGLEKEYS
            };
            foreach (var it in items)
            {
                try
                {
                    uint get = (uint)it[0], set = (uint)it[1];
                    int n = (int)it[2];
                    object v; // Theme.cs kurulum sihirbazında da derlenir: ayar motoruna bağlanmadan doğrudan okunur
                    using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey((string)it[3])) v = k == null ? null : k.GetValue("Flags");
                    uint flags;
                    if (v == null || !uint.TryParse(v.ToString(), out flags)) continue;
                    var data = new uint[n];
                    data[0] = (uint)(n * 4); // cbSize
                    if (!SpiInts(get, (uint)(n * 4), data, 0)) continue;
                    data[0] = (uint)(n * 4);
                    data[1] = flags;
                    SpiInts(set, (uint)(n * 4), data, 2); // SPIF_SENDCHANGE (kayıt defteri zaten yazıldı)
                }
                catch { }
            }
        }
    }
}
