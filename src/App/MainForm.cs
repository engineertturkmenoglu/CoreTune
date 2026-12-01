using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CoreTune
{
    public abstract class PageBase : Panel
    {
        public abstract string PageTitle { get; }
        public abstract string PageSubtitle { get; }
        bool laying;

        protected int Gap { get { return Theme.S(16); } }
        protected int M { get { return Theme.S(24); } }

        protected PageBase()
        {
            AutoScroll = true;
            DoubleBuffered = true;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Dock = DockStyle.Fill;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.DarkScroll(this);
        }

        public virtual void Activated() { }
        public virtual void Deactivated() { }

        protected void Place(Control c, int x, int y, int w, int h)
        {
            c.SetBounds(x + AutoScrollPosition.X, y + AutoScrollPosition.Y, Math.Max(1, w), Math.Max(1, h));
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            // Alt sınıfın kurucusu bitmeden (alanlar henüz null iken) yerleşim yapma.
            if (laying || !IsHandleCreated) return;
            laying = true;
            try
            {
                int w0 = ClientSize.Width;
                int h = Arrange(w0);
                AutoScrollMinSize = new Size(0, h + Theme.S(20));
                AdjustFormScrollbars(true); // içerik sonradan büyüdüğünde kaydırma çubuğunu kesin güncelle
                // Kaydırma çubuğu belirip / kaybolup genişlik değiştiyse yeniden yerleştir.
                if (ClientSize.Width != w0)
                {
                    h = Arrange(ClientSize.Width);
                    AutoScrollMinSize = new Size(0, h + Theme.S(20));
                }
            }
            finally { laying = false; }
        }

        protected abstract int Arrange(int width);

        protected void Ui(Action a)
        {
            try
            {
                if (IsDisposed) return;
                if (InvokeRequired) BeginInvoke(a); else a();
            }
            catch { }
        }

        protected void Status(string msg) { MainForm.Status(msg); }
    }

    public class MainForm : Form
    {
        static MainForm instance;
        /// <summary>Tanı (--render-app): pencere ekran dışında çizilir; tepsi, oyun izleyici, kısayollar ve zamanlayıcılar başlatılmaz.</summary>
        public static bool Preview;
        Panel sidebar, content, header, host, statusBar;
        readonly List<SidebarButton> navs = new List<SidebarButton>();
        readonly List<Control> sideItems = new List<Control>(); // sırayla: bölüm başlıkları ve sekme düğmeleri
        readonly List<Func<PageBase>> factories = new List<Func<PageBase>>();
        readonly Dictionary<int, PageBase> pages = new Dictionary<int, PageBase>();
        PageBase current;
        string statusText = "Hazır";
        DateTime statusTime = DateTime.Now;

        public MainForm()
        {
            instance = this;
            Text = "CoreTune";
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            DoubleBuffered = true;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(Theme.S(1060), Theme.S(700));
            var wa = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(Theme.S(1320), wa.Width - 40), Math.Min(Theme.S(860), wa.Height - 40));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            host = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            header = new DoubleBufferedPanel { Dock = DockStyle.Top, Height = Theme.S(84), BackColor = Theme.Bg };
            header.Paint += PaintHeader;
            statusBar = new DoubleBufferedPanel { Dock = DockStyle.Bottom, Height = Theme.S(30), BackColor = Theme.Sidebar };
            statusBar.Paint += PaintStatus;
            content.Controls.Add(host);
            content.Controls.Add(header);
            content.Controls.Add(statusBar);

            sidebar = new DoubleBufferedPanel { Dock = DockStyle.Left, Width = Theme.S(236), BackColor = Theme.Sidebar };
            sidebar.Paint += PaintSidebar;

            Controls.Add(content);
            Controls.Add(sidebar);

            AddSection("İZLEME");
            AddNav("", "Sistem Bilgisi", () => new SystemPage());
            AddNav("", "Ekran Göstergesi", () => new OsdPage());
            AddNav("", "Widget & Uyarılar", () => new WidgetPage());
            AddSection("OYUN");
            AddNav("", "Oyunlar & FPS", () => new GamesPage());
            AddNav("\uE945", "DLSS & Upscaler", () => new DlssPage());
            AddNav("\uE790", "DLSS 5 Modu", () => new DlssModPage());
            AddNav("", "Performans", () => new PerformancePage());
            AddSection("SİSTEM & AĞ");
            AddNav("", "Ağ & Ping", () => new NetworkPage());
            AddNav("", "Testler", () => new TestsPage());
            AddNav("", "Temizlik", () => new CleanPage());
            AddNav("", "Başlangıç", () => new StartupPage());
            AddNav("", "Hakkında", () => new AboutPage());
            sidebar.Resize += (s, e) => LayoutNav();
            LayoutNav();

            var t = new Timer { Interval = 1000 };
            t.Tick += (s, e) =>
            {
                statusBar.Invalidate();
                try { Alerts.Check(HwMonitor.Latest, (a, b) => Balloon(a, b)); } catch { }
            };
            if (!Preview) t.Start();
            Benchmark.Finished += (r, err) => UiAsync(() =>
            {
                if (r != null) Balloon("Benchmark tamamlandı: " + r.Game, "Ort " + r.Avg.ToString("0") + " FPS • %1 low " + r.Low1.ToString("0") + " • %0,1 low " + r.Low01.ToString("0") + " • Min " + r.Min.ToString("0"));
                else if (err != null) Balloon("Benchmark kaydedilemedi", err);
            });

            if (Preview) return;
            SetupTray();
            GameWatcher.Started += p => UiAsync(() =>
            {
                if (p.Overlay) Overlay.ShowOverlay();
                Balloon("Oyun algılandı: " + p.Name, p.Summary());
            });
            GameWatcher.Ended += (p, s) => UiAsync(() =>
            {
                if (p.Overlay) Overlay.HideOverlay();
                if (!Overlay.IsShown && !(current is GamesPage)) FpsTracker.Stop();
                Balloon(p.Name + " kapandı", s != null
                    ? "Ortalama " + s.Avg.ToString("0") + " FPS  •  %1 low " + s.Low1.ToString("0") + "  •  " + s.Duration
                    : "Ayarlar geri alındı.");
            });
            GameWatcher.Start();
        }

        // ---------------- Sistem tepsisi, kısayol tuşu, arka planda çalışma ----------------
        public static bool StartHidden;
        bool exiting;
        NotifyIcon tray;
        ToolStripMenuItem miWatcher;
        const int HotkeyId = 0xC0F;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        void UiAsync(Action a)
        {
            try { if (IsHandleCreated) BeginInvoke(a); } catch { }
        }

        void SetupTray()
        {
            tray = new NotifyIcon { Text = "CoreTune", Icon = Icon ?? SystemIcons.Application, Visible = true };
            var menu = new ContextMenuStrip();
            menu.Items.Add("CoreTune'u Aç", null, (s, e) => RestoreWindow());
            var miOsd = new ToolStripMenuItem("Ekran Göstergesi", null, (s, e) => Overlay.Toggle());
            menu.Opening += (s, e) => { miOsd.Text = "Ekran Göstergesi  (" + OsdConfig.HotkeyText(OsdConfig.HotKey, OsdConfig.HotMods) + ")"; miOsd.Checked = Overlay.IsShown; };
            menu.Items.Add(miOsd);
            miWatcher = new ToolStripMenuItem("Oyun izleme (profiller)", null, (s, e) => { Settings.Watcher = !Settings.Watcher; miWatcher.Checked = Settings.Watcher; });
            miWatcher.Checked = Settings.Watcher;
            menu.Items.Add(miWatcher);

            // CPU modu: Serin / Varsayılan / Sessiz arasında hızlı geçiş
            var miCpu = new ToolStripMenuItem("Performans Modu");
            var cpuItems = new Dictionary<CpuPower.Mode, ToolStripMenuItem>();
            var miMax = new ToolStripMenuItem("Maksimum Performans", null, (s, e) => TrayQualityPerformance(true));
            miCpu.DropDownItems.Add(miMax);
            var miQuality = new ToolStripMenuItem("Kaliteli Performans (önerilen)", null, (s, e) => TrayQualityPerformance(false));
            cpuItems[CpuPower.Mode.Quality] = miQuality;
            miCpu.DropDownItems.Add(miQuality);
            miCpu.DropDownItems.Add(new ToolStripSeparator());
            foreach (var m in new[] { CpuPower.Mode.Default, CpuPower.Mode.Cool, CpuPower.Mode.Silent })
            {
                var mode = m;
                var it = new ToolStripMenuItem(CpuPower.ModeName(m), null, (s, e) => TraySetCpuMode(mode));
                cpuItems[m] = it;
                miCpu.DropDownItems.Add(it);
            }
            miCpu.DropDownItems.Add(new ToolStripSeparator());
            var miAutoGame = new ToolStripMenuItem("Oyunda tam performans", null, (s, e) => { CpuPower.AutoGame = !CpuPower.AutoGame; });
            miCpu.DropDownItems.Add(miAutoGame);
            CpuPower.Mode trayMode = CpuPower.Mode.Default;
            menu.Opening += (s, e) =>
            {
                foreach (var kv in cpuItems) kv.Value.Checked = kv.Key == trayMode;
                miAutoGame.Checked = CpuPower.AutoGame;
                System.Threading.ThreadPool.QueueUserWorkItem(_ =>
                {
                    var cur = CpuPower.Current();
                    UiAsync(() => { trayMode = cur; foreach (var kv in cpuItems) kv.Value.Checked = kv.Key == cur; });
                });
            };
            menu.Items.Add(miCpu);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Çıkış", null, (s, e) => ExitApp());
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += (s, e) => RestoreWindow();
        }

        void TrayQualityPerformance(bool max)
        {
            if (!Native.IsAdmin()) { Balloon("Performans modu açılamadı", "Yönetici izni gerekir."); return; }
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                string res = null;
                try { res = max ? Optimizer.ApplyMaxPerformance() : Optimizer.ApplyQualityPerformance(); } catch { }
                UiAsync(() =>
                {
                    string mn = max ? "Maksimum Performans" : "Kaliteli Performans";
                    Status(res != null ? mn + " açık: " + res : mn + " uygulanamadı.");
                    Balloon(res != null ? mn + " açık" : mn + " uygulanamadı", res ?? "");
                    foreach (var p in pages.Values) { var pp = p as PerformancePage; if (pp != null) pp.Activated(); }
                });
            });
        }

        void TraySetCpuMode(CpuPower.Mode m)
        {
            if (!Native.IsAdmin()) { Balloon("CPU modu değiştirilemedi", "Yönetici izni gerekir."); return; }
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try { if (m == CpuPower.Mode.Cool || m == CpuPower.Mode.Silent) Optimizer.ApplyCoolMode(m); else CpuPower.Apply(m); } catch { }
                var cur = CpuPower.Current();
                UiAsync(() =>
                {
                    Status("CPU modu: " + CpuPower.ModeName(cur));
                    Balloon("CPU modu: " + CpuPower.ModeName(cur), m == CpuPower.Mode.Silent ? "Turbo kapalı — serin ve sessiz, oyunda performans düşer." :
                                                                      m == CpuPower.Mode.Cool ? "Boşta daha serin; tam yükte turbo çalışır." : "Orijinal Windows değerleri geri yüklendi.");
                    foreach (var p in pages.Values) { var pp = p as PerformancePage; if (pp != null) pp.CpuModeChangedExternally(); }
                });
            });
        }

        public NotifyIcon TrayIcon { get { return tray; } }

        public void Balloon(string title, string text)
        {
            try { tray.ShowBalloonTip(4000, title, string.IsNullOrEmpty(text) ? " " : text, ToolTipIcon.Info); } catch { }
        }

        public void RestoreWindow()
        {
            StartHidden = false;
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            if (current == null) ShowPage(0);
        }

        public void ExitApp()
        {
            exiting = true;
            Close();
        }

        protected override void SetVisibleCore(bool value)
        {
            if (StartHidden && !IsHandleCreated)
            {
                CreateHandle();
                value = false;
            }
            base.SetVisibleCore(value);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == HotkeyId) Overlay.Toggle();
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == BenchHotkeyId) BenchHotkey();
            base.WndProc(ref m);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            try { UnregisterHotKey(Handle, HotkeyId); UnregisterHotKey(Handle, BenchHotkeyId); } catch { }
            base.OnHandleDestroyed(e);
        }

        class DoubleBufferedPanel : Panel
        {
            public DoubleBufferedPanel()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            }
        }

        void AddSection(string title)
        {
            var h = new SidebarHeader(title) { BackColor = Theme.Sidebar };
            sideItems.Add(h);
            sidebar.Controls.Add(h);
        }

        void AddNav(string glyph, string text, Func<PageBase> f)
        {
            int idx = navs.Count;
            var b = new SidebarButton(glyph, text) { BackColor = Theme.Sidebar };
            b.Click += (s, e) => ShowPage(idx);
            navs.Add(b);
            sideItems.Add(b);
            factories.Add(f);
            sidebar.Controls.Add(b);
        }

        void LayoutNav()
        {
            // Küçük pencerede menü alttaki YÖNETİCİ / sürüm etiketinin üstüne taşmasın: aralık sıkıştırılır.
            int y = Theme.S(88);
            int heads = 0;
            foreach (var c in sideItems) if (c is SidebarHeader) heads++;
            int avail = sidebar.Height - y - Theme.S(76);
            int hh = Math.Max(Theme.S(18), Math.Min(Theme.S(28), (avail - navs.Count * Theme.S(34)) / Math.Max(1, heads)));
            int step = navs.Count == 0 ? Theme.S(42) : Math.Max(Theme.S(32), Math.Min(Theme.S(42), (avail - heads * hh) / navs.Count));
            int bh = Math.Min(Theme.S(40), step - Theme.S(2));
            foreach (var c in sideItems)
            {
                if (c is SidebarHeader) { c.SetBounds(0, y, sidebar.Width, hh); y += hh; }
                else { c.SetBounds(0, y, sidebar.Width, bh); y += step; }
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.DarkTitle(Handle, Theme.Sidebar);
            ApplyHotkey();
            RegisterHotKey(Handle, BenchHotkeyId, 0x0002 | 0x0004 | 0x4000, (uint)Keys.B); // Ctrl+Shift+B: benchmark
            BeginInvoke((Action)(() =>
            {
                if (Preview) return;
                try { TaskbarWidget.Apply(); } catch { }
                if (PingLog.Enabled) PingLog.Start();
                UpdateUi.Start(this);
            }));
        }

        const int BenchHotkeyId = 0xC10;

        void BenchHotkey()
        {
            if (Benchmark.Running) { Benchmark.Stop(); return; }
            string err = Benchmark.Begin(Settings.Int("benchDur", 60), "kısayol");
            if (err != null) Balloon("Benchmark başlatılamadı", err);
            else Balloon("Benchmark kaydı başladı: " + Benchmark.Game, (int)Benchmark.Duration + " saniye kaydedilecek. Durdurmak için tekrar Ctrl+Shift+B.");
        }

        /// <summary>Ayarlardaki gösterge kısayolunu genel (sistem çapında) kısayol olarak kaydeder.</summary>
        public static bool ApplyHotkey()
        {
            var f = instance;
            if (f == null || !f.IsHandleCreated) return false;
            UnregisterHotKey(f.Handle, HotkeyId);
            return RegisterHotKey(f.Handle, HotkeyId, (uint)OsdConfig.HotMods | 0x4000, (uint)OsdConfig.HotKey); // MOD_NOREPEAT
        }

        /// <summary>Yeni kısayol yakalanırken eskisinin araya girmemesi için geçici olarak kaldırır.</summary>
        public static void SuspendHotkey()
        {
            var f = instance;
            if (f != null && f.IsHandleCreated) UnregisterHotKey(f.Handle, HotkeyId);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (current == null) ShowPage(0);
        }

        public int PageCount { get { return factories.Count; } }

        public void ShowPage(int idx)
        {
            PageBase p;
            if (!pages.TryGetValue(idx, out p))
            {
                Cursor = Cursors.WaitCursor;
                p = factories[idx]();
                pages[idx] = p;
                Cursor = Cursors.Default;
            }
            if (current == p) return;
            if (current != null) current.Deactivated();
            host.SuspendLayout();
            host.Controls.Clear();
            host.Controls.Add(p);
            host.ResumeLayout();
            current = p;
            for (int i = 0; i < navs.Count; i++) { navs[i].Selected = i == idx; navs[i].Invalidate(); }
            header.Invalidate();
            p.Activated();
            p.PerformLayout();
        }

        public static void Status(string msg)
        {
            var f = instance;
            if (f == null || f.IsDisposed) return;
            Action a = () => { f.statusText = msg; f.statusTime = DateTime.Now; f.statusBar.Invalidate(); };
            try { if (f.InvokeRequired) f.BeginInvoke(a); else a(); } catch { }
        }

        void PaintHeader(object sender, PaintEventArgs e)
        {
            if (current == null) return;
            var g = e.Graphics;
            int x = Theme.S(24);
            TextRenderer.DrawText(g, current.PageTitle, Theme.Title, new Point(x - Theme.S(3), Theme.S(16)), Theme.Text, TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, current.PageSubtitle, Theme.Body, new Point(x, Theme.S(52)), Theme.TextDim, TextFormatFlags.NoPrefix);
            // başlığın altında ince ayırıcı (sağa doğru solan)
            var lr = new Rectangle(x, header.Height - 2, header.Width - x * 2, 1);
            if (lr.Width > 10)
                using (var br = new LinearGradientBrush(lr, Theme.Border, Theme.Bg, 0f)) g.FillRectangle(br, lr);
        }

        void PaintStatus(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            int x = Theme.S(16);
            var age = DateTime.Now - statusTime;
            Color c = age.TotalSeconds < 6 ? Theme.Accent : Theme.TextDim;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(c)) g.FillEllipse(b, x, statusBar.Height / 2 - Theme.S(4), Theme.S(8), Theme.S(8));
            g.SmoothingMode = SmoothingMode.None;
            TextRenderer.DrawText(g, statusText, Theme.Small, new Rectangle(x + Theme.S(16), 0, statusBar.Width - Theme.S(320), statusBar.Height), Theme.TextDim, Gfx.L);
            var s = HwMonitor.Latest;
            if (s != null)
            {
                string right = "CPU " + (s.CpuPct < 0 ? "—" : ((int)s.CpuPct) + "%") +
                               "   •   RAM " + ((int)s.RamPct) + "%" +
                               "   •   GPU " + (s.GpuPct < 0 ? "—" : ((int)s.GpuPct) + "%");
                TextRenderer.DrawText(g, right, Theme.Small, new Rectangle(0, 0, statusBar.Width - Theme.S(16), statusBar.Height), Theme.TextDim, Gfx.R);
            }
        }

        void PaintSidebar(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int x = Theme.S(22), y = Theme.S(26);
            var logo = new Rectangle(x, y, Theme.S(38), Theme.S(38));
            using (var br = new LinearGradientBrush(logo, Theme.Accent, Theme.Accent2, 45f))
            using (var p = Gfx.Round(logo, Theme.Sf(10)))
                g.FillPath(br, p);
            g.SmoothingMode = SmoothingMode.None;
            TextRenderer.DrawText(g, "", Theme.IconFont, logo, Color.White, Gfx.C);
            TextRenderer.DrawText(g, "CoreTune", Theme.Logo, new Point(logo.Right + Theme.S(10), y - Theme.S(1)), Theme.Text, TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, "Sistem & Oyun Aracı", Theme.Small, new Point(logo.Right + Theme.S(12), y + Theme.S(23)), Theme.TextDim, TextFormatFlags.NoPrefix);

            int by = sidebar.Height - Theme.S(64);
            bool admin = Native.IsAdmin();
            Color ac = admin ? Theme.Good : Theme.Warn;
            Gfx.Pill(g, admin ? "YÖNETİCİ" : "SINIRLI MOD", ac, x, by);
            TextRenderer.DrawText(g, "Sürüm " + Program.Version, Theme.Small, new Point(x, by + Theme.S(26)), Theme.TextFaint, TextFormatFlags.NoPrefix);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing && Settings.TrayOnClose)
            {
                e.Cancel = true;
                Hide();
                if (!Settings.TrayHintShown)
                {
                    Settings.TrayHintShown = true;
                    Balloon("CoreTune arka planda çalışıyor", "Oyun profilleri ve FPS göstergesi için sistem tepsisinde kaldı. Tamamen kapatmak için simgeye sağ tıklayıp Çıkış'ı seçin.");
                }
                return;
            }
            foreach (var p in pages.Values) { try { p.Deactivated(); } catch { } }
            try { GameWatcher.End(); } catch { }
            try { Overlay.HideOverlay(); FpsTracker.Stop(); } catch { }
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            base.OnFormClosing(e);
        }
    }
}
