using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace CoreTune
{
    public class GamesPage : PageBase
    {
        public override string PageTitle { get { return "Oyunlar & FPS"; } }
        public override string PageSubtitle { get { return "Canlı FPS ölçümü, oyun üstü gösterge ve oyun açılınca otomatik uygulanan performans profilleri"; } }

        Card liveCard, profCard, bgCard;
        InfoCard sessCard;
        StatStrip stats;
        LineGraph graph;
        LineGraph.Series sFps, sLow;
        FlatButton bOverlay, bScan, bRunning, bExe;
        ComboBox cbCorner;
        TextBlock liveInfo, profEmpty;
        readonly List<ProfileRow> rows = new List<ProfileRow>();
        readonly List<OptionRow> options = new List<OptionRow>();
        System.Windows.Forms.Timer timer;
        bool active;

        // Benchmark
        Card benchCard;
        InfoCard benchList;
        ComboBox cbBenchDur;
        TextBox tbNote;
        FlatButton bBench, bBenchClear;
        TextBlock benchInfo;
        int countdown = -1;

        void BuildBench()
        {
            benchCard = new Card { Title = "Benchmark", Subtitle = "ayar değişikliği gerçekten işe yaradı mı?" };
            cbBenchDur = DarkInput.Combo(false);
            cbBenchDur.Items.AddRange(new object[] { "30 saniye", "60 saniye", "120 saniye" });
            int d = Settings.Int("benchDur", 60);
            cbBenchDur.SelectedIndex = d <= 30 ? 0 : d >= 120 ? 2 : 1;
            cbBenchDur.SelectedIndexChanged += (s, e) => Settings.Set("benchDur", new[] { 30, 60, 120 }[cbBenchDur.SelectedIndex]);
            tbNote = new TextBox { BackColor = Theme.Elevated, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Body, Text = "önce" };
            bBench = new FlatButton("Kaydı Başlat (5 sn sonra)", true, "");
            bBench.Click += (s, e) => BenchClick();
            bBenchClear = new FlatButton("Geçmişi Temizle", false, "");
            bBenchClear.Click += (s, e) =>
            {
                if (MessageBox.Show("Tüm benchmark sonuçları silinsin mi?", "CoreTune", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                Benchmark.Clear(); LoadBench();
            };
            benchInfo = new TextBlock("Nasıl kullanılır: 1) Oyunda aynı sahneye / haritaya gidin, ‘Not’ alanına ‘önce’ yazıp kaydı başlatın. " +
                "2) Ayarı değiştirin (ör. Kaliteyi Koruyan Performans profili). 3) Aynı sahnede ‘sonra’ notuyla tekrar kaydedin. " +
                "CoreTune iki sonucu karşılaştırıp yüzde farkı gösterir. Oyun içinden Ctrl + Shift + B ile de başlatıp durdurabilirsiniz.") { Font = Theme.Small };
            var lblNote = new TextBlock("Not:") { Font = Theme.Small, Wrap = false };
            benchCard.Controls.AddRange(new Control[] { cbBenchDur, lblNote, tbNote, bBench, bBenchClear, benchInfo });
            benchCard.Arrange = () =>
            {
                int p = benchCard.Pad, y = benchCard.HeaderHeight - Theme.S(4), w = benchCard.Width - p * 2;
                cbBenchDur.SetBounds(p, y + Theme.S(5), Theme.S(120), cbBenchDur.Height);
                lblNote.SetBounds(cbBenchDur.Right + Theme.S(12), y + Theme.S(8), Theme.S(34), Theme.S(20));
                tbNote.SetBounds(lblNote.Right, y + Theme.S(5), Math.Max(Theme.S(80), w - (lblNote.Right - p)), tbNote.Height);
                y += Theme.S(42);
                bBench.Location = new Point(p, y);
                bBenchClear.Location = new Point(bBench.Right + Theme.S(10), y);
                y += bBench.Height + Theme.S(10);
                benchInfo.SetBounds(p, y, w, benchInfo.MeasureHeight(w));
            };
            Controls.Add(benchCard);
            benchList = new InfoCard { Title = "Benchmark Sonuçları", Subtitle = "son 8 kayıt", KeyRatio = 0.36f, Empty = "Henüz benchmark yok." };
            Controls.Add(benchList);
            Benchmark.Finished += (r, err) => Ui(() =>
            {
                UpdateBenchButton();
                LoadBench();
                PerformLayout();
            });
        }

        void BenchClick()
        {
            if (Benchmark.Running) { Benchmark.Stop(); return; }
            if (countdown >= 0) { countdown = -1; UpdateBenchButton(); return; }
            countdown = 5;
            UpdateBenchButton();
            Status("Benchmark 5 saniye sonra başlayacak — oyuna geçin.");
        }

        void BenchTick()
        {
            if (countdown > 0) { countdown--; UpdateBenchButton(); if (countdown > 0) return; }
            if (countdown == 0)
            {
                countdown = -1;
                string err = Benchmark.Begin(new[] { 30, 60, 120 }[Math.Max(0, cbBenchDur.SelectedIndex)], tbNote.Text.Trim());
                if (err != null) MessageBox.Show(err, "Benchmark", MessageBoxButtons.OK, MessageBoxIcon.Information);
                else Status("Benchmark kaydı: " + Benchmark.Game);
            }
            UpdateBenchButton();
        }

        void UpdateBenchButton()
        {
            string t = Benchmark.Running ? "Durdur  (" + (int)Benchmark.Elapsed + " / " + (int)Benchmark.Duration + " sn)" :
                       countdown > 0 ? "İptal  (" + countdown + " sn sonra başlıyor)" : "Kaydı Başlat (5 sn sonra)";
            if (bBench.Text != t) { bBench.Text = t; bBench.Primary = !Benchmark.Running && countdown < 0; bBench.AutoWidth(); bBench.Invalidate(); benchCard.PerformLayout(); }
        }

        void LoadBench()
        {
            benchList.Rows.Clear();
            var all = Benchmark.History();
            for (int i = 0; i < all.Count && i < 8; i++)
            {
                var r = all[i];
                var prev = all.Skip(i + 1).FirstOrDefault(x => x.Game == r.Game);
                string diff = "", lvl = "";
                if (prev != null && prev.Avg > 0)
                {
                    double da = (r.Avg - prev.Avg) / prev.Avg * 100, dl = prev.Low1 > 0 ? (r.Low1 - prev.Low1) / prev.Low1 * 100 : 0;
                    diff = "   (" + (da >= 0 ? "+" : "") + da.ToString("0") + "% ort, " + (dl >= 0 ? "+" : "") + dl.ToString("0") + "% %1 low)";
                    lvl = da >= 2 ? "good" : da <= -2 ? "bad" : "";
                }
                benchList.Rows.Add(new[] {
                    r.Start.ToString("dd.MM HH:mm") + "  " + r.Game + (r.Note != "" ? " · " + r.Note : ""),
                    "Ort " + r.Avg.ToString("0") + " • %1 " + r.Low1.ToString("0") + " • %0,1 " + r.Low01.ToString("0") + " • Min " + r.Min.ToString("0") + diff, lvl });
            }
            benchList.Invalidate();
        }

        public GamesPage()
        {
            BuildBench();
            // ---------- Canlı FPS ----------
            liveCard = new Card { Title = "Canlı FPS", Subtitle = "DirectX 9–12, Vulkan ve OpenGL oyunlar • ön plandaki oyun otomatik seçilir" };
            stats = new StatStrip { BackColor = Theme.Card };
            stats.Labels = new[] { "FPS", "Kare süresi", "%1 low", "Ortalama", "Min FPS", "İzlenen işlem" };
            stats.Values = new[] { "—", "—", "—", "—", "—", "—" };
            graph = new LineGraph { BackColor = Theme.Card, AutoMax = true, Capacity = 120 };
            sFps = graph.Add("FPS", Theme.Good); sFps.Suffix = "";
            sLow = graph.Add("%1 low", Theme.Warn); sLow.Suffix = "";
            bOverlay = new FlatButton("FPS Göstergesini Aç", true, "") { Width = Theme.S(210) };
            bOverlay.Click += (s, e) => { Overlay.Toggle(); UpdateOverlayButton(); };
            cbCorner = DarkInput.Combo(false);
            cbCorner.Items.AddRange(new object[] { "Sol üst köşe", "Sağ üst köşe", "Sol alt köşe", "Sağ alt köşe" });
            cbCorner.SelectedIndex = Math.Max(0, Math.Min(3, Settings.OverlayCorner));
            cbCorner.SelectedIndexChanged += (s, e) => { Settings.OverlayCorner = cbCorner.SelectedIndex; Overlay.RefreshNow(); };
            liveInfo = new TextBlock("") { Font = Theme.Small, Wrap = false };
            liveCard.Controls.AddRange(new Control[] { stats, graph, bOverlay, cbCorner, liveInfo });
            liveCard.Arrange = () =>
            {
                int p = liveCard.Pad, y = liveCard.HeaderHeight - Theme.S(4), w = liveCard.Width - p * 2;
                bOverlay.Location = new Point(p, y);
                cbCorner.SetBounds(p + bOverlay.Width + Theme.S(10), y + (bOverlay.Height - cbCorner.Height) / 2, Theme.S(160), cbCorner.Height);
                liveInfo.SetBounds(cbCorner.Right + Theme.S(14), y, w - (cbCorner.Right + Theme.S(14) - p), bOverlay.Height);
                y += bOverlay.Height + Theme.S(12);
                stats.SetBounds(p, y, w, Theme.S(62));
                y += Theme.S(70);
                graph.SetBounds(p - Theme.S(8), y, w + Theme.S(8), liveCard.Height - y - Theme.S(12));
            };
            Controls.Add(liveCard);

            // ---------- Profiller ----------
            profCard = new Card { Title = "Oyun Profilleri", Subtitle = "oyun açılınca uygulanır, kapanınca geri alınır" };
            bScan = new FlatButton("Oyunları Tara (Steam / Epic)", true, "");
            bRunning = new FlatButton("Çalışan Uygulamadan Ekle", false, "");
            bExe = new FlatButton("Exe Seç…", false, "");
            bScan.Click += (s, e) => ScanGames();
            bRunning.Click += (s, e) => AddFromRunning();
            bExe.Click += (s, e) => AddFromFile();
            profEmpty = new TextBlock("Henüz profil yok. ‘Oyunları Tara’ ile Steam ve Epic kütüphanenizi bulun veya oyunun .exe dosyasını seçin.\n" +
                "Profilli bir oyun açıldığında CoreTune güç planını, işlem önceliğini ayarlar, FPS göstergesini açar ve oturum istatistiklerini kaydeder.");
            profCard.Controls.AddRange(new Control[] { bScan, bRunning, bExe, profEmpty });
            profCard.Arrange = ArrangeProfiles;
            Controls.Add(profCard);

            // ---------- Oturumlar ----------
            sessCard = new InfoCard { Title = "Oturum Geçmişi", Subtitle = "son 12 oyun oturumu", KeyRatio = 0.42f, Empty = "Henüz kayıtlı oturum yok. Profilli bir oyunu en az 30 sn oynayın." };
            Controls.Add(sessCard);

            // ---------- Arka plan ----------
            bgCard = new Card { Title = "Arka Planda Çalışma", Subtitle = "profillerin otomatik uygulanması için" };
            AddOption("Oyun izleme", "Profilli bir oyun açıldığında ayarları otomatik uygula ve FPS oturumunu kaydet.",
                () => Settings.Watcher, v => Settings.Watcher = v);
            AddOption("Kapatınca sistem tepsisinde çalış", "Pencereyi kapattığınızda CoreTune tepside çalışmaya devam eder.",
                () => Settings.TrayOnClose, v => Settings.TrayOnClose = v);
            AddOption("Windows ile birlikte başlat", "Oturum açılınca CoreTune tepside, UAC sormadan başlar (Görev Zamanlayıcı).",
                () => Autostart.IsEnabled(), v => { Autostart.Set(v); });
            bgCard.Arrange = () =>
            {
                int y = bgCard.HeaderHeight - Theme.S(6);
                foreach (var r in options) { r.SetBounds(1, y, bgCard.Width - 2, r.Height); y += r.Height; }
            };
            Controls.Add(bgCard);

            timer = new System.Windows.Forms.Timer { Interval = 500 };
            timer.Tick += (s, e) => Tick();
            var bt = new System.Windows.Forms.Timer { Interval = 1000 };
            bt.Tick += (s, e) => { if (countdown >= 0 || Benchmark.Running) BenchTick(); else UpdateBenchButton(); };
            bt.Start();

            GameWatcher.Started += p => Ui(() => { RefreshRows(); });
            GameWatcher.Ended += (p, ss) => Ui(() => { RefreshRows(); LoadSessions(); PerformLayout(); });
            BuildRows();
            LoadSessions();
            LoadBench();
        }

        void AddOption(string title, string desc, Func<bool> get, Action<bool> set)
        {
            var r = new OptionRow(title, desc, get, set) { First = options.Count == 0 };
            options.Add(r);
            bgCard.Controls.Add(r);
        }

        public override void Activated()
        {
            active = true;
            if (!FpsTracker.Start()) liveCard.Subtitle = "FPS ölçümü başlatılamadı: " + FpsTracker.Error;
            timer.Start();
            foreach (var o in options) o.RefreshState();
            liveInfo.Text = "Kısayol: " + OsdConfig.HotkeyText(OsdConfig.HotKey, OsdConfig.HotMods) + "  •  Değerleri ve görünümü ‘Ekran Göstergesi’ sekmesinden ayarlayın.";
            cbCorner.SelectedIndex = Math.Max(0, Math.Min(3, Settings.OverlayCorner));
            UpdateOverlayButton();
            RefreshRows();
            LoadSessions();
            PerformLayout();
        }

        public override void Deactivated()
        {
            active = false;
            timer.Stop();
            if (!Overlay.IsShown && GameWatcher.Active == null) FpsTracker.Stop();
        }

        void UpdateOverlayButton()
        {
            bOverlay.Text = Overlay.IsShown ? "FPS Göstergesini Kapat" : "FPS Göstergesini Aç";
            bOverlay.Primary = !Overlay.IsShown;
            bOverlay.Invalidate();
        }

        void Tick()
        {
            if (!active) return;
            int pid = FpsTracker.PickTarget(GameWatcher.Active != null ? GameWatcher.ActivePid : 0);
            var s = FpsTracker.Stats(pid);
            bool live = s.Valid && s.Fps > 0;
            FpsSession.Update(pid, live ? s.Fps : 0);
            double avg = FpsSession.Avg, mn = FpsSession.Min;
            stats.Values = new[] {
                live ? s.Fps.ToString("0") : "—",
                live ? s.FrameMs.ToString("0.0") + " ms" : "—",
                live ? s.Low1.ToString("0") : "—",
                avg > 0 ? avg.ToString("0") : "—",
                mn > 0 ? mn.ToString("0") : "—",
                pid > 0 ? s.Name + (live && s.Api != "" ? " · " + s.Api : "") : (FpsTracker.Running ? "oyun bekleniyor" : "kapalı")
            };
            Color fc = !live ? Color.Empty : s.Fps >= 100 ? Theme.Good : s.Fps >= 50 ? Theme.Warn : Theme.Bad;
            stats.Colors = new[] { fc, Color.Empty, Color.Empty, Color.Empty, Color.Empty, Theme.TextDim };
            stats.Invalidate();
            graph.Push(sFps, live ? (float)s.Fps : 0);
            graph.Push(sLow, live ? (float)s.Low1 : 0);
            graph.Invalidate();
            if (bOverlay.Primary == Overlay.IsShown) UpdateOverlayButton();
        }

        protected override int Arrange(int width)
        {
            int x = M, W = width - M * 2, y = Theme.S(2);
            if (W < 200) return 0;
            Place(liveCard, x, y, W, Theme.S(380));
            y += Theme.S(380) + Gap;
            {
                int bw = (W - Gap) * 45 / 100, lw2 = W - Gap - bw;
                int bch = benchCard.HeaderHeight + Theme.S(42) + Theme.S(46) + benchInfo.MeasureHeight(bw - Theme.S(36)) + Theme.S(14);
                int h0 = Math.Max(bch, benchList.PreferredHeight);
                Place(benchCard, x, y, bw, h0);
                Place(benchList, x + bw + Gap, y, lw2, h0);
                y += h0 + Gap;
            }
            int ph = ProfilesHeight(W);
            Place(profCard, x, y, W, ph);
            y += ph + Gap;
            int cw = (W - Gap) / 2;
            int bh = bgCard.HeaderHeight - Theme.S(6) + options.Sum(o => o.Height) + Theme.S(8);
            int h = Math.Max(sessCard.PreferredHeight, bh);
            Place(sessCard, x, y, cw, h);
            Place(bgCard, x + cw + Gap, y, cw, bh);
            return y + h;
        }

        int ProfilesHeight(int w)
        {
            int h = Theme.S(50) - Theme.S(4) + bScan.Height + Theme.S(12);
            if (rows.Count == 0) h += profEmpty.MeasureHeight(w - Theme.S(36)) + Theme.S(10);
            else h += rows.Sum(r => r.Height);
            return h + Theme.S(10);
        }

        void ArrangeProfiles()
        {
            int p = profCard.Pad, y = profCard.HeaderHeight - Theme.S(4), w = profCard.Width - p * 2, x = p;
            foreach (var b in new[] { bScan, bRunning, bExe }) { b.Location = new Point(x, y); x += b.Width + Theme.S(10); }
            y += bScan.Height + Theme.S(12);
            profEmpty.Visible = rows.Count == 0;
            if (rows.Count == 0) profEmpty.SetBounds(p, y, w, profEmpty.MeasureHeight(w));
            foreach (var r in rows) { r.SetBounds(1, y, profCard.Width - 2, r.Height); y += r.Height; }
        }

        // ---------- profiller ----------
        void BuildRows()
        {
            foreach (var r in rows) { profCard.Controls.Remove(r); r.Dispose(); }
            rows.Clear();
            foreach (var g in Games.Profiles)
            {
                var prof = g;
                var r = new ProfileRow(prof) { First = rows.Count == 0 };
                r.EditClicked += () => EditProfile(prof, false);
                r.DeleteClicked += () =>
                {
                    if (MessageBox.Show(prof.Name + " profili silinsin mi?", "CoreTune", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    if (GameWatcher.Active == prof) GameWatcher.End();
                    prof.Gpu = false; Games.ApplyGpuPref(prof);
                    try { PersistentPriority.Set(prof.Exe, 0); } catch { }
                    Games.Profiles.Remove(prof);
                    Games.Save();
                    BuildRows();
                };
                r.EnabledChanged2 += v => { prof.Enabled = v; Games.Save(); };
                rows.Add(r);
                profCard.Controls.Add(r);
            }
            profCard.PerformLayout();
            PerformLayout();
        }

        void RefreshRows() { foreach (var r in rows) r.Invalidate(); }

        void EditProfile(GameProfile p, bool isNew)
        {
            using (var d = new ProfileDialog(p, isNew))
            {
                if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
                if (isNew && !Games.Has(p.Exe)) Games.Profiles.Add(p);
                Games.Save();
                BuildRows();
                Status("Profil kaydedildi: " + p.Name);
            }
        }

        void AddExe(string exe, string name)
        {
            if (Games.Has(exe)) { MessageBox.Show("Bu oyunun zaten bir profili var.", "CoreTune"); return; }
            var p = new GameProfile { Name = name, Exe = exe };
            EditProfile(p, true);
        }

        void AddFromFile()
        {
            using (var d = new OpenFileDialog { Filter = "Oyun (*.exe)|*.exe", Title = "Oyunun .exe dosyasını seçin" })
            {
                if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
                string name = FileVersionInfo.GetVersionInfo(d.FileName).ProductName;
                if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileNameWithoutExtension(d.FileName);
                AddExe(d.FileName, name.Trim());
            }
        }

        void AddFromRunning()
        {
            var items = new List<Games.Found>();
            var me = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id == me || p.MainWindowHandle == IntPtr.Zero) continue;
                    string path = p.MainModule.FileName;
                    if (path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)) continue;
                    if (items.Any(i => string.Equals(i.Exe, path, StringComparison.OrdinalIgnoreCase))) continue;
                    string title = string.IsNullOrWhiteSpace(p.MainWindowTitle) ? p.ProcessName : p.MainWindowTitle;
                    items.Add(new Games.Found { Name = title.Length > 60 ? title.Substring(0, 60) : title, Exe = path, Source = p.ProcessName + ".exe" });
                }
                catch { }
            }
            if (items.Count == 0) { MessageBox.Show("Pencereli bir uygulama bulunamadı. Önce oyunu başlatın.", "CoreTune"); return; }
            using (var d = new PickerDialog("Çalışan Uygulamadan Ekle", "Profil oluşturmak istediğiniz oyunu seçin (oyun açıkken).", items.OrderBy(i => i.Name).ToList(), false))
            {
                if (d.ShowDialog(FindForm()) != DialogResult.OK || d.Selected.Count == 0) return;
                var f = d.Selected[0];
                AddExe(f.Exe, f.Name);
            }
        }

        void ScanGames()
        {
            bScan.Enabled = false;
            bScan.Text = "Taranıyor…";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var found = Games.Scan();
                Ui(() =>
                {
                    bScan.Enabled = true;
                    bScan.Text = "Oyunları Tara (Steam / Epic)";
                    var fresh = found.Where(f => !Games.Has(f.Exe)).ToList();
                    if (fresh.Count == 0)
                    {
                        MessageBox.Show(found.Count == 0 ? "Steam veya Epic kütüphanesinde oyun bulunamadı. ‘Exe Seç’ ile ekleyebilirsiniz." : "Bulunan tüm oyunların zaten profili var.", "CoreTune");
                        return;
                    }
                    using (var d = new PickerDialog("Bulunan Oyunlar", fresh.Count + " oyun bulundu. Profil eklenecekleri seçin (varsayılan ayarlarla eklenir, sonra düzenleyebilirsiniz).", fresh, true))
                    {
                        if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
                        foreach (var f in d.Selected) Games.Profiles.Add(new GameProfile { Name = f.Name, Exe = f.Exe });
                        Games.Save();
                        BuildRows();
                        Status(d.Selected.Count + " oyun profili eklendi.");
                    }
                });
            });
        }

        void LoadSessions()
        {
            sessCard.Rows.Clear();
            foreach (var s in Games.Sessions().Take(12))
                sessCard.Rows.Add(new[] { s.Start.ToString("dd.MM HH:mm") + "  " + s.Game,
                    s.Avg.ToString("0") + " FPS  •  %1 low " + s.Low1.ToString("0") + "  •  " + s.Duration,
                    s.Avg >= 100 ? "good" : s.Avg >= 50 ? "warn" : "bad" });
            sessCard.Invalidate();
        }
    }

    /// <summary>Profil satırı.</summary>
    public class ProfileRow : Control
    {
        public readonly GameProfile Profile;
        public bool First;
        public event Action EditClicked, DeleteClicked;
        public event Action<bool> EnabledChanged2;
        readonly ToggleSwitch toggle;
        readonly FlatButton bEdit, bDel;

        public ProfileRow(GameProfile p)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Profile = p;
            Height = Theme.S(70);
            toggle = new ToggleSwitch { Checked = p.Enabled };
            toggle.CheckedChanged += (s, e) => { if (EnabledChanged2 != null) EnabledChanged2(toggle.Checked); Invalidate(); };
            bEdit = new FlatButton("Düzenle", false, "");
            bDel = new FlatButton("", false, "") { Width = Theme.S(40), Tint = Theme.Bad };
            bEdit.Click += (s, e) => { if (EditClicked != null) EditClicked(); };
            bDel.Click += (s, e) => { if (DeleteClicked != null) DeleteClicked(); };
            Controls.AddRange(new Control[] { toggle, bEdit, bDel });
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (toggle == null || bDel == null) return;
            int pad = Theme.S(18), cy = Height / 2;
            bDel.Location = new Point(Width - pad - bDel.Width, cy - bDel.Height / 2);
            bEdit.Location = new Point(bDel.Left - Theme.S(8) - bEdit.Width, cy - bEdit.Height / 2);
            toggle.Location = new Point(bEdit.Left - Theme.S(16) - toggle.Width, cy - toggle.Height / 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            int pad = Theme.S(18);
            if (!First) using (var pen = new Pen(Theme.Line)) g.DrawLine(pen, pad, 0, Width - pad, 0);
            int tw = (toggle != null ? toggle.Left : Width) - pad - Theme.S(16);
            Color tc = Profile.Enabled ? Theme.Text : Theme.TextDim;
            var sz = TextRenderer.MeasureText(Profile.Name, Theme.BodyBold);
            TextRenderer.DrawText(g, Profile.Name, Theme.BodyBold, new Rectangle(pad, Theme.S(9), tw, Theme.S(20)), tc, Gfx.L);
            if (GameWatcher.Active == Profile) Gfx.Pill(g, "ÇALIŞIYOR", Theme.Good, pad + Math.Min(sz.Width, tw) + Theme.S(6), Theme.S(10));
            TextRenderer.DrawText(g, Profile.Summary(), Theme.Small, new Rectangle(pad, Theme.S(30), tw, Theme.S(18)), Profile.Enabled ? Theme.Accent : Theme.TextFaint, Gfx.L);
            TextRenderer.DrawText(g, Profile.Exe, Theme.Small, new Rectangle(pad, Theme.S(48), tw, Theme.S(16)), Theme.TextFaint, Gfx.L | TextFormatFlags.PathEllipsis);
        }
    }

    /// <summary>Genel amaçlı ayar satırı (başlık + açıklama + anahtar).</summary>
    public class OptionRow : Control
    {
        public bool First;
        readonly string desc;
        readonly Func<bool> get;
        readonly Action<bool> set;
        readonly ToggleSwitch toggle;

        public OptionRow(string title, string desc, Func<bool> get, Action<bool> set)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Text = title; this.desc = desc; this.get = get; this.set = set;
            Height = Theme.S(62);
            toggle = new ToggleSwitch();
            toggle.CheckedChanged += (s, e) =>
            {
                try { set(toggle.Checked); } catch (Exception ex) { MessageBox.Show(ex.Message, "CoreTune"); }
                RefreshState();
            };
            Controls.Add(toggle);
        }

        public void RefreshState() { try { toggle.Checked = get(); } catch { } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (toggle != null) toggle.Location = new Point(Width - toggle.Width - Theme.S(18), (Height - toggle.Height) / 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            int pad = Theme.S(18), tw = Width - pad * 2 - Theme.S(70);
            if (!First) using (var pen = new Pen(Theme.Line)) g.DrawLine(pen, pad, 0, Width - pad, 0);
            TextRenderer.DrawText(g, Text, Theme.BodyBold, new Rectangle(pad, Theme.S(10), tw, Theme.S(20)), Theme.Text, Gfx.L);
            TextRenderer.DrawText(g, desc, Theme.Small, new Rectangle(pad, Theme.S(31), tw, Theme.S(28)), Theme.TextDim, TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>Koyu temalı iletişim kutusu tabanı.</summary>
    public class DarkDialog : Form
    {
        public DarkDialog(string title, int w, int h)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Theme.S(w), Theme.S(h));
            BackColor = Theme.Card; ForeColor = Theme.Text; Font = Theme.Body;
            DoubleBuffered = true;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.DarkTitle(Handle, Theme.Sidebar);
        }

        protected Label Lbl(string t, int x, int y)
        {
            var l = new Label { Text = t, Location = new Point(x, y), AutoSize = true, ForeColor = Theme.TextDim, Font = Theme.Small, BackColor = Theme.Card };
            Controls.Add(l);
            return l;
        }
    }

    public class ProfileDialog : DarkDialog
    {
        readonly GameProfile p;
        readonly TextBox tbName, tbClose;
        readonly ComboBox cbPower, cbPrio;
        readonly CheckRow cOverlay, cRecord, cGpu, cPersist, cPause;

        public ProfileDialog(GameProfile prof, bool isNew) : base(isNew ? "Yeni Oyun Profili" : "Profili Düzenle", 580, 660)
        {
            p = prof;
            int x = Theme.S(22), w = ClientSize.Width - x * 2, y = Theme.S(16);
            Lbl("Oyun adı", x, y); y += Theme.S(20);
            tbName = new TextBox { Text = p.Name, BackColor = Theme.Elevated, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Body };
            tbName.SetBounds(x, y, w, tbName.Height); Controls.Add(tbName); y += tbName.Height + Theme.S(4);
            var path = Lbl(p.Exe, x, y); path.ForeColor = Theme.TextFaint; path.AutoSize = false; path.AutoEllipsis = true; path.SetBounds(x, y, w, Theme.S(18));
            y += Theme.S(28);

            int hw = (w - Theme.S(12)) / 2;
            Lbl("Oyun açılınca güç planı", x, y); Lbl("İşlem önceliği", x + hw + Theme.S(12), y); y += Theme.S(20);
            cbPower = DarkInput.Combo(false);
            cbPower.Items.AddRange(new object[] { "Değiştirme", "Yüksek Performans", "Nihai Performans" });
            cbPower.SelectedIndex = Math.Max(0, Math.Min(2, p.Power));
            cbPower.SetBounds(x, y, hw, cbPower.Height); Controls.Add(cbPower);
            cbPrio = DarkInput.Combo(false);
            cbPrio.Items.AddRange(new object[] { "Normal", "Normalin üstü (önerilen)", "Yüksek" });
            cbPrio.SelectedIndex = Math.Max(0, Math.Min(2, p.Priority));
            cbPrio.SetBounds(x + hw + Theme.S(12), y, hw, cbPrio.Height); Controls.Add(cbPrio);
            y += cbPower.Height + Theme.S(14);

            cOverlay = new CheckRow("FPS göstergesini otomatik aç", "Oyun açılınca köşede FPS / CPU / GPU göstergesi belirir", p.Overlay) { First = true, BackColor = Theme.Card };
            cRecord = new CheckRow("FPS oturumunu kaydet", "Ortalama FPS, %1 ve %0,1 low değerleri Oturum Geçmişi'ne yazılır", p.Record) { BackColor = Theme.Card };
            cGpu = new CheckRow("Yüksek performanslı GPU kullan", "Dizüstü / çift GPU'lu sistemlerde oyunu güçlü ekran kartına zorlar", p.Gpu) { BackColor = Theme.Card };
            cPersist = new CheckRow("Kalıcı işlem önceliği", "Öncelik Windows'a kaydedilir; CoreTune kapalıyken de uygulanır (silince kaldırılır)", p.PersistPriority) { BackColor = Theme.Card };
            cPause = new CheckRow("Oyun sırasında Windows Update'i durdur", "İndirme/güncelleme hizmetleri oyun boyunca durur, oyun kapanınca yeniden başlar", p.PauseUpdates) { BackColor = Theme.Card };
            foreach (var c in new[] { cOverlay, cRecord, cGpu, cPersist, cPause }) { c.SetBounds(x - Theme.S(18), y, w + Theme.S(36), c.Height); Controls.Add(c); y += c.Height; }
            y += Theme.S(10);

            Lbl("Oyun açılınca kapatılacak uygulamalar (virgülle ayırın, ör: chrome, msedge, OneDrive)", x, y); y += Theme.S(20);
            tbClose = new TextBox { Text = p.CloseApps, BackColor = Theme.Elevated, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Body };
            tbClose.SetBounds(x, y, w, tbClose.Height); Controls.Add(tbClose);
            y += tbClose.Height + Theme.S(4);
            var note = Lbl("Uygulamalar normal şekilde kapatılır (kaydedilmemiş iş varsa uygulama size sorar).", x, y); note.ForeColor = Theme.TextFaint;

            var bSave = new FlatButton("Kaydet", true, "") { Width = Theme.S(130) };
            var bCancel = new FlatButton("İptal", false, null) { Width = Theme.S(100) };
            int by = ClientSize.Height - Theme.S(20) - bSave.Height;
            bSave.Location = new Point(ClientSize.Width - x - bSave.Width, by);
            bCancel.Location = new Point(bSave.Left - Theme.S(10) - bCancel.Width, by);
            bSave.Click += (s, e) => Save();
            bCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(bSave); Controls.Add(bCancel);
        }

        void Save()
        {
            p.Name = string.IsNullOrWhiteSpace(tbName.Text) ? Path.GetFileNameWithoutExtension(p.Exe) : tbName.Text.Trim();
            p.Power = cbPower.SelectedIndex;
            p.Priority = cbPrio.SelectedIndex;
            p.Overlay = cOverlay.Checked;
            p.Record = cRecord.Checked;
            p.Gpu = cGpu.Checked;
            p.PersistPriority = cPersist.Checked;
            p.PauseUpdates = cPause.Checked;
            p.CloseApps = tbClose.Text.Trim();
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    public class PickerDialog : DarkDialog
    {
        public readonly List<Games.Found> Selected = new List<Games.Found>();
        readonly List<CheckRow> checks = new List<CheckRow>();
        readonly List<Games.Found> items;
        readonly bool multi;

        public PickerDialog(string title, string info, List<Games.Found> items, bool multi) : base(title, 620, 540)
        {
            this.items = items; this.multi = multi;
            int x = Theme.S(22), w = ClientSize.Width - x * 2;
            var tb = new TextBlock(info) { Font = Theme.Body, BackColor = Theme.Card };
            int th = tb.MeasureHeight(w);
            tb.SetBounds(x, Theme.S(16), w, th);
            Controls.Add(tb);
            var bOk = new FlatButton(multi ? "Seçilenleri Ekle" : "Seç", true, "") { Width = Theme.S(170) };
            var bCancel = new FlatButton("İptal", false, null) { Width = Theme.S(100) };
            int by = ClientSize.Height - Theme.S(20) - bOk.Height;
            var list = new Panel { AutoScroll = true, BackColor = Theme.Card };
            list.SetBounds(0, Theme.S(24) + th, ClientSize.Width, by - Theme.S(36) - th);
            list.HandleCreated += (s, e) => Native.DarkScroll(list);
            int y = 0;
            foreach (var it in items)
            {
                var c = new CheckRow(it.Name, it.Source + "  •  " + it.Exe, false) { First = checks.Count == 0, BackColor = Theme.Card };
                c.SetBounds(Theme.S(4), y, list.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - Theme.S(8), c.Height);
                if (multi) c.Checked = true;
                var me = c;
                if (!multi) c.CheckedChanged += (s, e) => { foreach (var o in checks) if (o != me && o.Checked) { o.Checked = false; o.Invalidate(); } };
                checks.Add(c);
                list.Controls.Add(c);
                y += c.Height;
            }
            Controls.Add(list);
            bOk.Location = new Point(ClientSize.Width - x - bOk.Width, by);
            bCancel.Location = new Point(bOk.Left - Theme.S(10) - bCancel.Width, by);
            bOk.Click += (s, e) =>
            {
                for (int i = 0; i < checks.Count; i++) if (checks[i].Checked) Selected.Add(items[i]);
                DialogResult = DialogResult.OK; Close();
            };
            bCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(bOk); Controls.Add(bCancel);
        }
    }
}
